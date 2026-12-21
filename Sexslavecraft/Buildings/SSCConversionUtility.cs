using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace SexSlaveCraft
{
    // 无档项目使用 0。分档项目从 1 开始，缺失档位不自动替玩家选择第一档。
    internal readonly record struct SSCConversionSelection(SSCConversionProjectDef Project, int Tier = 0);

    // 保留首批存档枚举值。执行时单独将可能触发其他系统的恶堕增量放在末尾。
    internal enum SSCConversionMeasure { Unwavering, Will, Resistance, Corruption, Extremities, Upper, Lower, Organs, LimbGelatinization }
    // 正数同时对应后遗症 XML 的三个阶段，0 表示不创建 Hediff。
    internal enum SSCConversionAftereffect { None = 0, Mild = 1, Moderate = 2, Severe = 3 }

    // 死忠用 1 / 0 表示有无，恶堕率使用需求原值，意志和抵抗沿用原版单位。
    internal readonly record struct SSCConversionPreview(SSCConversionSelection Selection,
        SSCConversionMeasure Measure, float Before, float After, int PnaCost, List<SSCConversionTarget> Targets = null)
    {
        // 复核时会重新枚举身体。按部位和原记录比较，不能只比较数量或列表引用。
        internal bool Matches(SSCConversionPreview other) =>
            Selection == other.Selection && Measure == other.Measure && Before == other.Before &&
            After == other.After && PnaCost == other.PnaCost &&
            (Targets == null ? other.Targets == null : other.Targets != null && Targets.SequenceEqual(other.Targets));
    }

    // 只在本次出舱时使用。成功行保留已核对的执行前值，信件在全部效果落地后读取最终值。
    internal readonly record struct SSCConversionResult(SSCConversionMeasure Measure, float Before, string SkipReason,
        SSCConversionTarget Target = null);

    /// <summary>
    /// 在读取第一个选项前固定受术者。Pawn 可以原地更换人格，健康、访客及需求对象也可能
    /// 被其他系统替换。即使新对象的数值完全相同，也不得沿用原对象的选择。
    /// </summary>
    internal readonly struct SSCConversionSubject
    {
        private readonly Pawn subject;
        private readonly object personality;
        private readonly Pawn_HealthTracker health;
        private readonly Pawn_GuestTracker guest;
        private readonly Need_Corruption need;

        internal SSCConversionSubject(Pawn pawn)
        {
            subject = pawn;
            personality = SSCPersonalityRuntimeUtility.Capture(pawn);
            health = pawn.health;
            guest = pawn.guest;
            need = pawn.needs?.TryGetNeed<Need_Corruption>();
        }

        internal bool IsOwner(Pawn pawn) => pawn != null && ReferenceEquals(pawn, subject) &&
            ReferenceEquals(health, pawn.health) &&
            SSCPersonalityRuntimeUtility.IsCurrent(pawn, personality);

        // 提交前整份草稿必须有效。启动后某个指标的载体变了，只跳过依赖该载体的项目。
        internal bool HasTracker(Pawn pawn, SSCConversionMeasure measure) =>
            measure switch
            {
                SSCConversionMeasure.Corruption => ReferenceEquals(need, pawn.needs?.TryGetNeed<Need_Corruption>()),
                SSCConversionMeasure.Unwavering or SSCConversionMeasure.Will or SSCConversionMeasure.Resistance
                    => ReferenceEquals(guest, pawn.guest),
                _ => ReferenceEquals(health, pawn.health)
            };

        internal bool IsCurrent(Pawn pawn) => IsOwner(pawn) && ReferenceEquals(guest, pawn.guest) &&
            ReferenceEquals(need, pawn.needs?.TryGetNeed<Need_Corruption>());
    }

    /// <summary>
    /// 只读报价供窗口预览和本次效果核对。人格凭据仅在当前进程有效，不能用报价代替持久化疗程。
    /// </summary>
    internal sealed class SSCConversionQuote
    {
        internal SSCConversionSubject Subject { get; }
        internal IReadOnlyList<SSCConversionPreview> Items { get; }
        internal int PnaCost { get; }

        // 一次诱导无论档位只占一个项目。这里只预估完整疗程，断电暂停和中止进度由舱体处理。
        internal int WorkTicks => (2 + 4 * Items.Count) * GenDate.TicksPerHour;
        internal int RecoveryTicks => (6 + 6 * Items.Count) * GenDate.TicksPerHour;
        internal SSCConversionAftereffect Aftereffect => SSCConversionUtility.GetAftereffect(RecoveryTicks);
        internal float Hypnosis => 1f;

        internal SSCConversionQuote(SSCConversionSubject subject, List<SSCConversionPreview> items, int pnaCost)
        {
            Subject = subject;
            // 拷贝已核价的选项，避免后续编辑草稿改变报价内容或项目数。
            Items = Array.AsReadOnly(items.ToArray());
            PnaCost = pnaCost;
        }
    }

    internal static class SSCConversionUtility
    {
        // 即使读档时项目 Def 已移除，仍能按原指标识别身体项目。后续新增心智指标不依赖枚举顺序。
        internal static bool IsBody(SSCConversionMeasure measure) => measure is SSCConversionMeasure.Extremities
            or SSCConversionMeasure.Upper or SSCConversionMeasure.Lower or SSCConversionMeasure.Organs
            or SSCConversionMeasure.LimbGelatinization;

        // 项目查询、整单报价和逐项生效共用资格。休眠角色未在地图上生成，因此这里不要求 Spawned。
        // 后遗症在全部项目写入后才挂载，否则同一疗程的后续项目也会被当作再次改造而跳过。
        internal static bool CanReceiveConversion(Pawn pawn) =>
            Scribe.mode == LoadSaveMode.Inactive && SSCCorruptionGelEffectUtility.CanReceive(pawn) &&
            (pawn.IsColonist || pawn.IsPrisonerOfColony || pawn.IsSlaveOfColony) &&
            HediffComp_SSCConversionRecovery.Find(pawn) == null;

        // 出舱、中止预估和恢复都按剩余 tick 判级。边界属于较轻的一档，
        // 例如剩余 60001 tick 为重度，原版倒计时扣至 60000 的同一 tick 降为中度。
        internal const int MildLimit = 12 * GenDate.TicksPerHour;
        internal const int ModerateLimit = 24 * GenDate.TicksPerHour;

        internal static SSCConversionAftereffect GetAftereffect(int recoveryTicks) =>
            recoveryTicks <= 0 ? SSCConversionAftereffect.None :
            recoveryTicks <= MildLimit ? SSCConversionAftereffect.Mild :
            recoveryTicks <= ModerateLimit ? SSCConversionAftereffect.Moderate :
            SSCConversionAftereffect.Severe;

        /// <summary>
        /// 无档项目只返回档位 0，分档项目返回所有配置档位，包括已经被低档覆盖的选项。
        /// ReasonKey 非空时只显示禁用原因，Preview 为默认值，不能将其当成零成本报价。
        /// </summary>
        internal static IEnumerable<(SSCConversionSelection Selection, SSCConversionPreview Preview, string ReasonKey)>
            GetOptions(Pawn pawn, SSCConversionProjectDef project)
        {
            int count = project?.tiers?.Count ?? 0;
            for (int tier = count == 0 ? 0 : 1; tier <= count; tier++)
            {
                var selection = new SSCConversionSelection(project, tier);
                string reason = ValidateSelection(pawn, selection, out var preview);
                yield return (selection, preview, reason);
            }
        }

        // 空原因表示可用。不能仅依赖窗口禁用选项，直接传入未知定义、越界档位或未解锁项目也必须拒绝。
        private static string ValidateSelection(Pawn pawn, SSCConversionSelection selection,
            out SSCConversionPreview preview, bool paid = false)
        {
            preview = default;
            var project = selection.Project;
            if (project == null || string.IsNullOrEmpty(project.defName) ||
                !ReferenceEquals(DefDatabase<SSCConversionProjectDef>.GetNamedSilentFail(project.defName), project) ||
                project.ConfigurationError() != null) return "SSC_Conversion_Invalid";
            if (!project.researchPrerequisite.IsFinished) return "SSC_Conversion_Research";
            if (!CanReceiveConversion(pawn)) return "SSC_Conversion_Ineligible";
            int tier = selection.Tier;
            if (project.Worker.UsesTiers ? tier < 1 || tier > project.tiers.Count : tier != 0)
                return "SSC_Conversion_Invalid";

            string reason = project.Worker.Preview(pawn, selection, out preview);
            // 扣料前缺少任一永久结果就拒绝整项。付款后由 Apply 逐条复核，缺臂定义不影响腿。
            if (!paid && reason == null && preview.Measure == SSCConversionMeasure.LimbGelatinization &&
                preview.Targets.Exists(t => ConversionWorker_LimbGelatinization.Result(t.DefName) == null))
            {
                preview = default;
                return "SSC_Conversion_Invalid";
            }
            return reason;
        }

        /// <summary>
        /// 校验整份草稿，返回第一项错误的语言键。失败时不交付部分报价，不扣料或改变角色状态。
        /// 窗口还需保留打开时的舱位与受术者，在提交前核对，不能用新报价授权旧窗口。
        /// </summary>
        internal static bool TryQuote(Pawn pawn, IEnumerable<SSCConversionSelection> selections,
            out SSCConversionQuote quote, out string reasonKey)
        {
            quote = null;
            reasonKey = "SSC_Conversion_Empty";
            if (selections == null) return false;
            if (!CanReceiveConversion(pawn))
            {
                reasonKey = "SSC_Conversion_Ineligible";
                return false;
            }
            // 枚举草稿可能执行调用方代码。先取原凭据，遍历结束后仍核对同一份，禁止跨人格拼接。
            var subject = new SSCConversionSubject(pawn);
            var items = new List<SSCConversionPreview>();
            int total = 0;
            foreach (var selection in selections)
            {
                reasonKey = ValidateSelection(pawn, selection, out var preview);
                if (reasonKey != null) return false;
                // 不允许重复选档，也不允许以两个不同 Def 对同一项数值重复计费。
                if (items.Exists(item => item.Measure == preview.Measure))
                {
                    reasonKey = "SSC_Conversion_Duplicate";
                    return false;
                }
                if (preview.PnaCost > int.MaxValue - total)
                {
                    reasonKey = "SSC_Conversion_Invalid";
                    return false;
                }
                items.Add(preview);
                total += preview.PnaCost;
            }
            if (items.Count == 0) return false;
            if (!subject.IsCurrent(pawn) || !CanReceiveConversion(pawn))
            {
                reasonKey = "SSC_Conversion_Ineligible";
                return false;
            }
            // 显示顺序可调，写入顺序固定。恶堕满值会同步特质、印记并触发其他系统的回调，留到最后。
            static int Order(SSCConversionMeasure m) => m == SSCConversionMeasure.Corruption ? int.MaxValue : (int)m;
            items.Sort((left, right) => Order(left.Measure).CompareTo(Order(right.Measure)));
            quote = new SSCConversionQuote(subject, items, total);
            return true;
        }

        /// <summary>
        /// 仅供正常完成且成功出舱后调用。按提交时的顺序逐项核对，跳过失效项。
        /// 返回是否执行过项目，并在跳过的当下记录原因。写入以后再询问资格会把刚清除的指标误报为无效。
        /// </summary>
        internal static bool ApplyProjects(Pawn pawn, SSCConversionQuote quote, List<SSCConversionResult> results = null)
        {
            if (quote == null || pawn == null) return false;
            bool Current() => pawn.Spawned && !pawn.Suspended && quote.Subject.IsOwner(pawn);
            bool applied = false;
            foreach (var item in quote.Items)
            {
                if (!Current()) break;
                if (IsBody(item.Measure))
                {
                    // 只对已付款的部位逐个复核。缺少清单的旧档或损坏行不能重新选择目标。
                    if (item.Targets.NullOrEmpty())
                    {
                        results?.Add(new SSCConversionResult(item.Measure, 0, "SSC_Pod_LetterChanged"));
                        continue;
                    }
                    // 前一处写入可能通过健康回调改变下一处资格。逐处重新查询，只取原清单与当前候选的交集。
                    foreach (var target in item.Targets)
                    {
                        if (!Current()) return applied;
                        string skip = ValidateSelection(pawn, item.Selection, out var current, paid: true);
                        if (skip == null)
                        {
                            if (!Current()) return applied;
                            if (target != null && current.Measure == item.Measure && current.Targets.Contains(target) &&
                                target.Apply(pawn, Current)) applied = true;
                            else skip = "SSC_Pod_LetterChanged";
                        }
                        results?.Add(new SSCConversionResult(item.Measure, target?.Before ?? 0, skip, target));
                    }
                    continue;
                }
                // 保留已付价格。配置调价不会补扣，也不把变动后的数值或新档位套到旧选择上。
                // 载体已被替换时不能在新对象上查询旧项目。载体仍有效时才取具体失效原因，
                // 并在 Preview 返回后复核输入和写入目标，连数值相同的新跟踪器也不接受。
                string reason = "SSC_Pod_LetterChanged";
                if (quote.Subject.HasTracker(pawn, item.Measure))
                {
                    reason = ValidateSelection(pawn, item.Selection, out var current);
                    if (reason == null && (current.Measure != item.Measure || current.Before != item.Before ||
                        current.After != item.After || !quote.Subject.HasTracker(pawn, item.Measure)))
                        reason = "SSC_Pod_LetterChanged";
                }
                // 单项失效只跳过该行。原身体或人格失效则终止整批，Settle 也会拦住后续通知。
                if (!quote.Subject.IsOwner(pawn)) break;
                if (reason == null)
                {
                    ((SSCConversionScalarWorker)item.Selection.Project.Worker).Apply(pawn, item.Selection);
                    applied = true;
                }
                results?.Add(new SSCConversionResult(item.Measure, item.Before, reason));
            }
            return applied;
        }

        // 窗口与结果信共用指标名称。即使存档中某项的 Def 已移除，也能从原指标说明跳过了哪一项。
        internal static string MeasureLabel(SSCConversionMeasure measure) => (measure switch
        {
            SSCConversionMeasure.Corruption => "SSC_Pod_Corruption",
            SSCConversionMeasure.Unwavering => "SSC_Pod_Loyalty",
            SSCConversionMeasure.Will => "SSC_Pod_Will",
            SSCConversionMeasure.Resistance => "SSC_Pod_Resistance",
            SSCConversionMeasure.Extremities => "SSC_Pod_Extremities",
            SSCConversionMeasure.Upper => "SSC_Pod_Upper",
            SSCConversionMeasure.Lower => "SSC_Pod_Lower",
            SSCConversionMeasure.Organs => "SSC_Pod_Organs",
            SSCConversionMeasure.LimbGelatinization => "SSC_Pod_LimbGelatinization",
            _ => "SSC_Conversion_Invalid"
        }).Translate();

        internal static float? ReadValue(Pawn pawn, SSCConversionMeasure measure) => measure switch
        {
            SSCConversionMeasure.Corruption => pawn.needs?.TryGetNeed<Need_Corruption>()?.CurLevel,
            SSCConversionMeasure.Unwavering =>
                pawn.guest == null || !(pawn.IsSlaveOfColony || pawn.IsPrisonerOfColony) || pawn.IsSubhuman
                    ? null : pawn.guest.Recruitable ? 0f : 1f,
            SSCConversionMeasure.Will => pawn.guest?.will,
            SSCConversionMeasure.Resistance => pawn.guest?.resistance,
            _ => null
        };

        internal static string FormatValue(SSCConversionMeasure measure, float? value)
        {
            if (value is not float v || !float.IsFinite(v) || v < 0) return "—";
            return measure switch
            {
                SSCConversionMeasure.Unwavering => (v > 0 ? "Yes" : "No").Translate(),
                SSCConversionMeasure.Corruption => v.ToStringPercent(),
                // 临近满值时整数百分比会舍入到 100%，预览和信件都应区分仍可开发的部位。
                _ when IsBody(measure) => v >= .995f && v < 1f ? "<" + 1f.ToStringPercent() : v.ToStringPercent(),
                _ => v.ToString("0.0")
            };
        }
    }
}
