using System;
using RimWorld;
using Verse;

namespace SexSlaveCraft
{
    /// <summary>
    /// 同一项目的所有舱体共用此实例。不能在实例上缓存角色、已选档位或上一次的预览值。
    /// 定义、研究、角色共用资格及档位由 SSCConversionUtility 统一校验。
    /// </summary>
    internal abstract class SSCConversionWorker
    {
        internal virtual bool UsesTiers => false;
        // 单价项目只有成功枚举目标后才有总价，禁用行不能直接显示 XML 单价。
        internal virtual bool UsesUnitPrice => false;
        internal abstract SSCConversionMeasure Measure { get; }
        internal abstract string Preview(Pawn pawn, SSCConversionSelection selection, out SSCConversionPreview preview);
    }

    /// <summary>按整项执行的项目共用此入口。身体项目另按已付款的部位逐一复核和写入。</summary>
    internal abstract class SSCConversionSingleWorker : SSCConversionWorker
    {
        // 输入是已复核的付款记录。结果只记录这次执行，不能把报价的预期值当成实际完成值。
        internal abstract SSCConversionResult Apply(Pawn pawn, SSCConversionPreview item, SSCConversionSubject subject);
    }

    internal abstract class SSCConversionScalarWorker : SSCConversionSingleWorker
    {
        internal sealed override SSCConversionResult Apply(Pawn pawn, SSCConversionPreview item, SSCConversionSubject subject)
        {
            Apply(pawn, item.Selection);
            return item.Result();
        }

        internal override string Preview(Pawn pawn, SSCConversionSelection selection, out SSCConversionPreview preview)
        {
            preview = default;
            string reason = Preview(pawn, selection, out float before, out float after);
            if (reason != null) return reason;
            var project = selection.Project;
            int cost = UsesTiers ? project.tiers[selection.Tier - 1].pnaCost : project.pnaCost;
            preview = new SSCConversionPreview(selection, Measure, before, after, cost);
            return null;
        }

        /// <summary>只读计算本项的改造前后值。失败返回语言键，不得初始化需求、意志或抵抗。</summary>
        internal abstract string Preview(Pawn pawn, SSCConversionSelection selection, out float before, out float after);

        /// <summary>仅在成功出舱、整组复核通过后写入本项。工时、耗材、催眠和后遗症均按疗程处理。</summary>
        internal abstract void Apply(Pawn pawn, SSCConversionSelection selection);
    }

    internal sealed class ConversionWorker_Corruption : SSCConversionScalarWorker
    {
        internal override bool UsesTiers => true;
        internal override SSCConversionMeasure Measure => SSCConversionMeasure.Corruption;

        internal override string Preview(Pawn pawn, SSCConversionSelection selection, out float before, out float after)
        {
            var need = pawn.needs?.TryGetNeed<Need_Corruption>();
            before = after = need?.CurLevel ?? 0f;
            if (need == null || !float.IsFinite(before) || before < 0f) return "SSC_Conversion_NoNeed";
            if (before >= need.MaxLevel) return "SSC_Conversion_Full";

            var tiers = selection.Project.tiers;
            int index = selection.Tier - 1;
            after = Math.Min(need.MaxLevel, before + tiers[index].amount);
            // 档位按增量和价格严格递增。前一档已经得到同一结果时无需再收费；
            // 与 AddCorruption 一样先做 float 加法再封顶，不用取整后的界面百分比判断。
            float previous = index == 0 ? before : Math.Min(need.MaxLevel, before + tiers[index - 1].amount);
            return after > previous ? null : "SSC_Conversion_RedundantTier";
        }

        // 传入选中档位的原始增量，让需求自行封顶并维护历史最高值、特质、印记与满值爆发。
        // 若在休眠中提前写入，爆发准入会因角色尚未回到地图而拒绝本次满值事件。
        internal override void Apply(Pawn pawn, SSCConversionSelection selection)
            => CorruptionUtility.AddCorruption(pawn, selection.Project.tiers[selection.Tier - 1].amount);
    }

    internal sealed class ConversionWorker_Loyalty : SSCConversionScalarWorker
    {
        internal override SSCConversionMeasure Measure => SSCConversionMeasure.Unwavering;

        internal override string Preview(Pawn pawn, SSCConversionSelection selection, out float before, out float after)
        {
            before = 1f;
            after = 0f;
            // 使用原版当前的可招募状态，尊重难度和历史身份。奴隶可能保留俘获时的死忠，
            // 而 IsSubhuman 的特殊限制不能靠修改底层标记解除，不能为这种情况收费。
            if (pawn.guest == null || !(pawn.IsPrisonerOfColony || pawn.IsSlaveOfColony) ||
                pawn.IsSubhuman || pawn.guest.Recruitable) return "SSC_Conversion_NoLoyalty";
            return null;
        }

        // 只解除死忠，不执行招募或解放。意志和抵抗即便同时存在，也分别由对应项目处理。
        internal override void Apply(Pawn pawn, SSCConversionSelection selection)
            => pawn.guest.Recruitable = true;
    }

    internal sealed class ConversionWorker_Will : SSCConversionScalarWorker
    {
        internal override SSCConversionMeasure Measure => SSCConversionMeasure.Will;

        internal override string Preview(Pawn pawn, SSCConversionSelection selection, out float before, out float after)
        {
            // 三种身份均可使用。-1 表示未初始化，不能借用会生成意志或触发转奴的训练入口。
            before = pawn.guest?.will ?? -1f;
            after = 0f;
            return float.IsFinite(before) && before > 0f ? null : "SSC_Conversion_NoWill";
        }

        // 清除本次已有的意志，不改变以后被俘时原版重新生成意志的规则。
        internal override void Apply(Pawn pawn, SSCConversionSelection selection) => pawn.guest.will = 0f;
    }

    internal sealed class ConversionWorker_Resistance : SSCConversionScalarWorker
    {
        internal override SSCConversionMeasure Measure => SSCConversionMeasure.Resistance;

        internal override string Preview(Pawn pawn, SSCConversionSelection selection, out float before, out float after)
        {
            // 死忠只会隐藏原版界面中的抵抗，项目始终读取真实数值，也允许单独清除抵抗。
            before = pawn.guest?.resistance ?? -1f;
            after = 0f;
            return float.IsFinite(before) && before > 0f ? null : "SSC_Conversion_NoResistance";
        }

        // 不调用原版招募互动，避免附带切换囚犯管理模式或直接招募。
        internal override void Apply(Pawn pawn, SSCConversionSelection selection) => pawn.guest.resistance = 0f;
    }
}
