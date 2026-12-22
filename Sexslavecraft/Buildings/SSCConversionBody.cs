// AI 辅助生成
using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using rjw.Modules.Interactions;
using Verse;

namespace SexSlaveCraft
{
    /// <summary>
    /// 一处已报价的身体改造目标。record 的值比较也涵盖私有字段，供付款前整单核对和出舱逐处复核。
    /// 同一个身体部位可同时承载 RJW 器官和 SSC 开发记录，二者都可能单独被替换。
    /// </summary>
    internal sealed record SSCConversionTarget : IExposable
    {
        internal BodyPartRecord Part;
        // DefName 始终指向最终写入的 Hediff。凝胶化时它与 recordId 指向的临时过程类型不同。
        internal string DefName;
        internal float Before;
        // partDef 校验读档后部位的类型。recordId 指原开发记录或局部适应过程，organId 指原器官。
        // 只保留 ID，即使之后移除了 Hediff，读档也无需解析已不存在的跨对象引用。
        private string partDef, recordId, organId;
        internal string RecordId => recordId;

        public SSCConversionTarget() { }

        internal SSCConversionTarget(BodyPartRecord part, string name, Hediff existing, Hediff organ = null)
        {
            Part = part;
            partDef = part.def.defName;
            DefName = name;
            Before = existing?.Severity ?? 0f;
            recordId = existing?.GetUniqueLoadID();
            organId = organ?.GetUniqueLoadID();
        }

        public void ExposeData()
        {
            Scribe_BodyParts.Look(ref Part, "part");
            Scribe_Values.Look(ref partDef, "partDef");
            // 沿用第一批存档键，已付款的四肢项目也用它区分永久手臂和腿。
            Scribe_Values.Look(ref DefName, "development");
            Scribe_Values.Look(ref Before, "before");
            Scribe_Values.Look(ref recordId, "recordId");
            Scribe_Values.Look(ref organId, "organId");
        }

        internal string Label => DefName == SSCUterusDevelopmentUtility.DefName
            ? DefDatabase<HediffDef>.GetNamedSilentFail(DefName)?.label ?? DefName
            : Part?.Label.NullOrEmpty() == false ? Part.Label.CapitalizeFirst() : partDef;

        internal Hediff FindResult(Pawn pawn) => pawn.health.hediffSet.hediffs
            .Find(h => h.Part == Part && h.def.defName == DefName);
    }

    /// <summary>
    /// 报价时枚举完整清单。出舱时每次只复核一个已付款目标，避免前一处健康回调改变下一处资格。
    /// Worker 由所有舱体共享，不能在其中保存上次查询到的角色、部位或适应过程。
    /// </summary>
    internal abstract class SSCConversionBodyWorker : SSCConversionWorker
    {
        protected abstract string Requirements(Pawn pawn);
        protected abstract IEnumerable<SSCConversionTarget> Candidates(Pawn pawn, SSCConversionTarget only);
        protected abstract bool ApplyTarget(Pawn pawn, SSCConversionTarget target, Func<bool> current);
        protected virtual string EmptyReason => "SSC_Pod_NoParts";

        private string Check(Pawn pawn) =>
            SSCCultureGenderUtility.IsAdult(pawn) ? Requirements(pawn) : "SSC_Pod_BodyAdult";

        // 四类开发各按整项计费。只有四肢凝胶化按实际目标数计费。
        protected virtual int Cost(int unit, List<SSCConversionTarget> targets) => unit;

        internal sealed override string Preview(Pawn pawn, SSCConversionSelection selection, out SSCConversionPreview preview)
        {
            preview = default;
            string reason = Check(pawn);
            if (reason != null) return reason;
            var targets = Candidates(pawn, null).ToList();
            if (targets.Count == 0) return EmptyReason;
            int cost = Cost(selection.Project.pnaCost, targets);
            if (cost <= 0) return "SSC_Conversion_Invalid";
            preview = new SSCConversionPreview(selection, Measure, 0, 1, cost, targets);
            return null;
        }

        internal string TryApplyTarget(Pawn pawn, SSCConversionTarget target, Func<bool> current)
        {
            string reason = Check(pawn);
            if (reason != null) return reason;
            if (target?.Part == null || !current()) return "SSC_Pod_LetterChanged";
            var candidate = Candidates(pawn, target).FirstOrDefault();
            // 仅在原目标已不合格时区分整项无收益与个别部位变化，沿用原信件提示。
            if (candidate == null && current() && !Candidates(pawn, null).Any()) return EmptyReason;
            return target == candidate && current() && ApplyTarget(pawn, target, current)
                ? null : "SSC_Pod_LetterChanged";
        }

        // 保存的指标和清单足以还原明细，读档后即使项目 Def 已移除也不重新查询角色。
        internal static string Details(SSCConversionPreview item)
        {
            if (item.Targets.NullOrEmpty()) return null;
            var targets = item.Targets.Where(t => t != null);
            if (item.Measure == SSCConversionMeasure.LimbGelatinization)
                return ConversionWorker_LimbGelatinization.LimbDetails(item, targets);
            return string.Join(" · ", targets.Select(t => t.Label + " " +
                SSCConversionUtility.FormatValue(item.Measure, t.Before) + " → 100%"));
        }

        // 信件在全部回调后按真实记录显示结果，不能把报价中的预期值当作执行结果。
        internal virtual string DescribeResult(Pawn pawn, SSCConversionTarget target) =>
            "   " + SSCConversionUtility.FormatValue(Measure, target.Before) + " → " +
            SSCConversionUtility.FormatValue(Measure, target.FindResult(pawn)?.Severity);
    }

    internal abstract class ConversionWorker_Training : SSCConversionBodyWorker
    {
        protected override string Requirements(Pawn pawn) =>
            ResearchUtils.IsResearchFinished(SSCDefOf.SSC_BodyPartTraining) ? null : "SSC_Conversion_Research";

        protected abstract IEnumerable<ILewdablePart> Parts(Pawn pawn);

        protected override IEnumerable<SSCConversionTarget> Candidates(Pawn pawn, SSCConversionTarget only)
        {
            var health = pawn.health.hediffSet;
            // RJW 负责种族回退。同部位同类型取第一个有效器官，随后才比对原器官 ID。
            // 若按 ID 先过滤，会让已退居次位的器官重新取得原报价的资格。
            var seen = only == null ? new HashSet<(BodyPartRecord, string)>() : null;
            foreach (var part in Parts(pawn))
            {
                if (only != null && part?.BodyPart != only.Part) continue;
                var source = SSCOrdinarySexPartsUtility.DescribePart(part);
                if (source == null || source.Owner != pawn || !source.IsAttached() ||
                    health.PartOrAnyAncestorHasDirectlyAddedParts(source.BodyPart)) continue;
                var def = SSCOrdinarySexPartsUtility.GetExperienceDef(source.Family);
                if (def == null || !float.IsFinite(def.maxSeverity) || def.maxSeverity < 1f ||
                    (only != null && def.defName != only.DefName)) continue;
                var existing = health.hediffs.Find(h => h.Part == source.BodyPart && h.def == def);
                if (existing != null && !(existing.Severity >= 0f && existing.Severity < 1f)) continue;
                if (seen != null && !seen.Add((source.BodyPart, def.defName))) continue;
                yield return new SSCConversionTarget(source.BodyPart, def.defName, existing, source.Organ);
            }
        }

        protected override bool ApplyTarget(Pawn pawn, SSCConversionTarget target, Func<bool> current)
        {
            // MakeHediff 和初始 Severity 都可能触发回调。同一部位仍在，也可能已换器官或新增开发记录。
            // 只在写入前比对已付目标，成功后进度本就应当改变，不能再要求与付款时相等。
            bool CanWrite() => current() && Candidates(pawn, target).FirstOrDefault() == target && current();
            return TrainingExpUtility.TryApplyExperienceToPart(pawn, target.Part,
                DefDatabase<HediffDef>.GetNamedSilentFail(target.DefName), 1f - target.Before, CanWrite) &&
                current() && target.FindResult(pawn)?.Severity >= 1f;
        }
    }

    internal sealed class ConversionWorker_Extremities : ConversionWorker_Training
    {
        internal override SSCConversionMeasure Measure => SSCConversionMeasure.Extremities;
        protected override IEnumerable<ILewdablePart> Parts(Pawn pawn) => pawn.GetHands().Concat(pawn.GetFeet());
    }

    internal sealed class ConversionWorker_Upper : ConversionWorker_Training
    {
        internal override SSCConversionMeasure Measure => SSCConversionMeasure.Upper;
        protected override IEnumerable<ILewdablePart> Parts(Pawn pawn) => pawn.GetMouths().Concat(pawn.GetBeaks())
            .Cast<ILewdablePart>().Concat(pawn.GetBreasts());
    }

    internal sealed class ConversionWorker_Lower : ConversionWorker_Training
    {
        internal override SSCConversionMeasure Measure => SSCConversionMeasure.Lower;
        protected override IEnumerable<ILewdablePart> Parts(Pawn pawn) =>
            pawn.GetPenises().Concat(pawn.GetVaginas()).Concat(pawn.GetAnuses());
    }

    internal sealed class ConversionWorker_Organs : SSCConversionBodyWorker
    {
        internal override SSCConversionMeasure Measure => SSCConversionMeasure.Organs;

        protected override string Requirements(Pawn pawn)
        {
            if (!ResearchUtils.IsResearchFinished(SSCDefOf.SSC_RES_UterusDevelopment)) return "SSC_Pod_OrganResearch";
            return SSCIdentityUtility.IsSexSlave(pawn) ? null : "SSC_Pod_OrganIdentity";
        }

        protected override IEnumerable<SSCConversionTarget> Candidates(Pawn pawn, SSCConversionTarget only)
        {
            // 两处独立准入。妊娠或缺少相关器官只影响子宫，不能阻止胃部开发。
            if (only == null || only.DefName == SSCUterusDevelopmentUtility.DefName)
            {
                var uterus = SSCUterusDevelopmentUtility.Find(pawn);
                if (uterus?.IsComplete != true && SSCUterusSurgeryUtility.BodyReport(pawn, null, uterus, out var organ).Accepted)
                    yield return new SSCConversionTarget(SSCUterusDevelopmentUtility.FindTorso(pawn),
                        SSCUterusDevelopmentUtility.DefName, uterus, organ);
            }
            if (only == null || only.DefName == SSCStomachDevelopmentUtility.DefName)
            {
                var stomach = SSCStomachDevelopmentUtility.Find(pawn);
                if (stomach?.IsComplete != true && SSCStomachSurgeryUtility.BodyReport(pawn, null, stomach).Accepted)
                    yield return new SSCConversionTarget(SSCStomachDevelopmentUtility.FindStomach(pawn),
                        SSCStomachDevelopmentUtility.DefName, stomach);
            }
        }

        protected override bool ApplyTarget(Pawn pawn, SSCConversionTarget target, Func<bool> current)
        {
            // 只在缺记录时启动。已有记录原地补满，保留生育开关与后代预设。
            if (target.DefName == SSCUterusDevelopmentUtility.DefName)
            {
                var uterus = SSCUterusDevelopmentUtility.Find(pawn);
                if (uterus == null && !SSCUterusDevelopmentUtility.TryCreate(pawn, out uterus, out _)) return false;
                if (!current() || uterus.Part != target.Part || !SSCUterusDevelopmentUtility.IsCurrentRecord(uterus)) return false;
                uterus.Severity = 1f;
            }
            else
            {
                var stomach = SSCStomachDevelopmentUtility.Find(pawn);
                if (stomach == null && !SSCStomachDevelopmentUtility.TryCreate(pawn, out stomach, out _)) return false;
                if (!current() || stomach.Part != target.Part || !SSCStomachDevelopmentUtility.IsCurrentRecord(stomach)) return false;
                stomach.Severity = 1f;
            }
            return current() && target.FindResult(pawn)?.Severity >= 1f;
        }
    }

    /// <summary>全身凝胶化与局部改造独立。空壳等限制仍由转化舱统一校验。</summary>
    internal sealed class ConversionWorker_LimbGelatinization : SSCConversionBodyWorker
    {
        internal override SSCConversionMeasure Measure => SSCConversionMeasure.LimbGelatinization;
        internal override bool UsesUnitPrice => true;
        protected override string EmptyReason => "SSC_Pod_NoLimbs";
        protected override string Requirements(Pawn pawn) =>
            ResearchUtils.IsResearchFinished("SSC_RES_GelatinizationPartial") ? null : "SSC_Pod_LimbResearch";

        protected override IEnumerable<SSCConversionTarget> Candidates(Pawn pawn, SSCConversionTarget only)
        {
            if (only != null)
            {
                if (TrainingExpUtility.IsPresentPart(pawn, only.Part) &&
                    Describe(pawn.health.hediffSet, only.Part) is { } candidate) yield return candidate;
                yield break;
            }
            var health = pawn.health.hediffSet;
            foreach (var part in health.GetNotMissingParts())
                if (Describe(health, part) is { } target) yield return target;
        }

        // 只改造臂、腿的核心部位。手足开发记录可以共存，末端缺失也不会被补回。
        private static SSCConversionTarget Describe(HediffSet health, BodyPartRecord part)
        {
            string name = GelatinizationProcessUtility.PermanentDefName(part);
            if (name == null || health.PartOrAnyAncestorHasDirectlyAddedParts(part) ||
                health.hediffs.Exists(h => h.Part == part && GelatinizationProcessUtility.IsPermanentLimbGel(h))) return null;
            // Before 参与值比较。只锁定临时过程的 ID，允许同一过程的严重度自然变化。
            return new SSCConversionTarget(part, name, GelatinizationProcessUtility.FindLocalProcess(health, part)) { Before = 0f };
        }

        private static HediffDef Result(string name)
        {
            var def = DefDatabase<HediffDef>.GetNamedSilentFail(name);
            return def?.hediffClass == (name == GelatinizationProcessUtility.Arm
                ? typeof(Hediff_GelatinizedArm) : typeof(Hediff_GelatinizedLeg)) ? def : null;
        }

        protected override int Cost(int unit, List<SSCConversionTarget> targets)
        {
            // 扣料前缺少任一结果则整项拒绝。已付方案只在写入前核对该条肢体，不重算价格。
            if (unit > int.MaxValue / targets.Count || targets.Exists(t => Result(t.DefName) == null)) return 0;
            return unit * targets.Count;
        }

        protected override bool ApplyTarget(Pawn pawn, SSCConversionTarget target, Func<bool> current)
        {
            var def = Result(target.DefName);
            if (def == null || !current()) return false;
            var part = target.Part;
            var health = pawn.health.hediffSet;
            // PostMake 和移除临时过程都可能触发其他模组的健康回调。先创建，确认原目标仍有效后才领取结算资格。
            var created = HediffMaker.MakeHediff(def, pawn, part);
            if (created == null || !current() || !TrainingExpUtility.IsPresentPart(pawn, part) ||
                Describe(health, part) != target) return false;
            if (target.RecordId != null)
            {
                var process = GelatinizationProcessUtility.FindLocalProcess(health, part);
                if (!GelatinizationProcessUtility.TryComplete(process)) return false;
                // 此时原过程应已移除。若同一部位出现新过程，不能继续写入旧结果。
                if (!current() || !TrainingExpUtility.IsPresentPart(pawn, part) ||
                    Describe(health, part) is not { RecordId: null } next || next.DefName != target.DefName) return false;
            }
            pawn.health.AddHediff(created, part);
            return current() && health.hediffs.Exists(h => h.Part == part && h.def == def);
        }

        internal static string LimbDetails(SSCConversionPreview item, IEnumerable<SSCConversionTarget> targets)
        {
            // 已付款的窗口显示原单价，读档后即使配置调价也不变。
            string unit = "SSC_Pod_PerLimb".Translate(item.PnaCost / item.Targets.Count);
            return unit + " · " + string.Join(" · ", targets.Select(t =>
                t.RecordId != null ? "SSC_Pod_AdaptingLimb".Translate(t.Label).ToString() : t.Label));
        }

        internal override string DescribeResult(Pawn pawn, SSCConversionTarget target)
        {
            var gel = target.FindResult(pawn);
            return gel == null ? null : " → " + gel.def.LabelCap;
        }
    }
}
