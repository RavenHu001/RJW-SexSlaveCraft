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

        internal float? Read(Pawn pawn) => pawn.health.hediffSet.hediffs
            .Find(h => h.Part == Part && h.def.defName == DefName)?.Severity;

        /// <summary>
        /// 调用方已将本目标与当前候选逐字段比对。内脏只在缺记录时启动，原地补满以保留生育开关和预设。
        /// 创建与改写严重度都能触发健康通知，因此再次确认归属并从实际健康列表读取结果。
        /// </summary>
        internal bool Apply(Pawn pawn, Func<bool> current)
        {
            if (DefName is ConversionWorker_LimbGelatinization.Arm or ConversionWorker_LimbGelatinization.Leg)
                return ConversionWorker_LimbGelatinization.Apply(pawn, this, current);
            if (DefName == SSCUterusDevelopmentUtility.DefName)
            {
                var uterus = SSCUterusDevelopmentUtility.Find(pawn);
                if (uterus == null && !SSCUterusDevelopmentUtility.TryCreate(pawn, out uterus, out _)) return false;
                if (!current() || uterus.Part != Part || !SSCUterusDevelopmentUtility.IsCurrentRecord(uterus)) return false;
                uterus.Severity = 1f;
            }
            else if (DefName == SSCStomachDevelopmentUtility.DefName)
            {
                var stomach = SSCStomachDevelopmentUtility.Find(pawn);
                if (stomach == null && !SSCStomachDevelopmentUtility.TryCreate(pawn, out stomach, out _)) return false;
                if (!current() || stomach.Part != Part || !SSCStomachDevelopmentUtility.IsCurrentRecord(stomach)) return false;
                stomach.Severity = 1f;
            }
            else if (!TrainingExpUtility.TryApplyExperienceToPart(pawn, Part,
                DefDatabase<HediffDef>.GetNamedSilentFail(DefName), 1f - Before, current)) return false;
            return current() && Read(pawn) >= 1f;
        }
    }

    // 四类开发各按整项计费。只有查询和出舱复核才枚举部位，不在舱内推进训练或模拟手术。
    internal abstract class ConversionWorker_Body : SSCConversionWorker
    {
        internal override string Preview(Pawn pawn, SSCConversionSelection selection, out SSCConversionPreview preview)
        {
            preview = default;
            if (!SSCCultureGenderUtility.IsAdult(pawn)) return "SSC_Pod_BodyAdult";
            var targets = new List<SSCConversionTarget>();
            if (Measure == SSCConversionMeasure.Organs)
            {
                if (!ResearchUtils.IsResearchFinished(SSCDefOf.SSC_RES_UterusDevelopment)) return "SSC_Pod_OrganResearch";
                if (!SSCIdentityUtility.IsSexSlave(pawn)) return "SSC_Pod_OrganIdentity";
                // 两处独立准入。妊娠或缺少相关器官只影响子宫，不能阻止胃部开发。
                var uterus = SSCUterusDevelopmentUtility.Find(pawn);
                if (uterus?.IsComplete != true && SSCUterusSurgeryUtility.BodyReport(pawn, null, uterus, out var organ).Accepted)
                    targets.Add(new SSCConversionTarget(SSCUterusDevelopmentUtility.FindTorso(pawn),
                        SSCUterusDevelopmentUtility.DefName, uterus, organ));
                var stomach = SSCStomachDevelopmentUtility.Find(pawn);
                if (stomach?.IsComplete != true && SSCStomachSurgeryUtility.BodyReport(pawn, null, stomach).Accepted)
                    targets.Add(new SSCConversionTarget(SSCStomachDevelopmentUtility.FindStomach(pawn),
                        SSCStomachDevelopmentUtility.DefName, stomach));
            }
            else
            {
                if (!ResearchUtils.IsResearchFinished(SSCDefOf.SSC_BodyPartTraining)) return "SSC_Conversion_Research";
                var health = pawn.health.hediffSet;
                foreach (var part in Parts(pawn))
                {
                    var source = SSCOrdinarySexPartsUtility.DescribePart(part);
                    if (source == null || source.Owner != pawn || !source.IsAttached() ||
                        health.PartOrAnyAncestorHasDirectlyAddedParts(source.BodyPart)) continue;
                    // 同一部位的多个器官可能共用一条开发记录。左右手则是不同部位，须各自保留。
                    var def = SSCOrdinarySexPartsUtility.GetExperienceDef(source.Family);
                    if (def == null || !float.IsFinite(def.maxSeverity) || def.maxSeverity < 1f ||
                        targets.Exists(t => t.Part == source.BodyPart && t.DefName == def.defName)) continue;
                    var existing = health.hediffs.Find(h => h.Part == source.BodyPart && h.def == def);
                    if (existing != null && !(existing.Severity >= 0f && existing.Severity < 1f)) continue;
                    targets.Add(new SSCConversionTarget(source.BodyPart, def.defName, existing, source.Organ));
                }
            }
            if (targets.Count == 0) return "SSC_Pod_NoParts";
            // 按整项计费一次。真实起点保存在各目标的 Before，项目本身没有统一的身体进度。
            preview = new SSCConversionPreview(selection, Measure, 0, 1, selection.Project.pnaCost, targets);
            return null;
        }

        // RJW 自身的种族回退和器官类别，按真实的身体记录去重，不按衣物或当前交互过滤。
        private IEnumerable<ILewdablePart> Parts(Pawn pawn) => Measure switch
        {
            SSCConversionMeasure.Extremities => pawn.GetHands().Concat(pawn.GetFeet()),
            SSCConversionMeasure.Upper => pawn.GetMouths().Concat(pawn.GetBeaks())
                .Cast<ILewdablePart>().Concat(pawn.GetBreasts()),
            SSCConversionMeasure.Lower => pawn.GetPenises().Concat(pawn.GetVaginas()).Concat(pawn.GetAnuses()),
            _ => Enumerable.Empty<ILewdablePart>()
        };
    }

    internal sealed class ConversionWorker_Extremities : ConversionWorker_Body
    {
        internal override SSCConversionMeasure Measure => SSCConversionMeasure.Extremities;
    }
    internal sealed class ConversionWorker_Upper : ConversionWorker_Body
    {
        internal override SSCConversionMeasure Measure => SSCConversionMeasure.Upper;
    }
    internal sealed class ConversionWorker_Lower : ConversionWorker_Body
    {
        internal override SSCConversionMeasure Measure => SSCConversionMeasure.Lower;
    }
    internal sealed class ConversionWorker_Organs : ConversionWorker_Body
    {
        internal override SSCConversionMeasure Measure => SSCConversionMeasure.Organs;
    }

    /// <summary>
    /// 全身凝胶化无论进行中还是已完成，都可以单独改造肢体。空壳等限制仍由转化舱统一校验。
    /// 这里只取臂、腿的核心部位，手足开发记录可以共存，末端缺失也不会在改造时被补回。
    /// </summary>
    internal sealed class ConversionWorker_LimbGelatinization : SSCConversionWorker
    {
        internal const string Arm = "Hediff_GelatinizedArm", Leg = "Hediff_GelatinizedLeg";
        internal override SSCConversionMeasure Measure => SSCConversionMeasure.LimbGelatinization;

        internal override string Preview(Pawn pawn, SSCConversionSelection selection, out SSCConversionPreview preview)
        {
            preview = default;
            if (!SSCCultureGenderUtility.IsAdult(pawn)) return "SSC_Pod_BodyAdult";
            if (!ResearchUtils.IsResearchFinished("SSC_RES_GelatinizationPartial")) return "SSC_Pod_LimbResearch";
            var health = pawn.health.hediffSet;
            var targets = new List<SSCConversionTarget>();
            foreach (var part in health.GetNotMissingParts())
            {
                // 同时具有两种标签时沿用手术的手臂优先顺序。左右肢体各有自己的 BodyPartRecord。
                var tags = part.def.tags;
                string name = tags?.Contains(BodyPartTagDefOf.ManipulationLimbCore) == true ? Arm :
                    tags?.Contains(BodyPartTagDefOf.MovingLimbCore) == true ? Leg : null;
                if (name == null || !Eligible(health, part)) continue;
                var process = health.hediffs.Find(h => h.Part == part && h is Hediff_GelatinizationTemporary);
                // Before 也参与目标的值比较。清零后只锁定临时过程的 ID，允许同一过程的严重度自然变化。
                targets.Add(new SSCConversionTarget(part, name, process) { Before = 0f });
            }
            if (targets.Count == 0) return "SSC_Pod_NoLimbs";
            int unit = selection.Project.pnaCost;
            // 整单报价只检查加法溢出。先保证本项乘积有效，再交付一行报价，工时按这一行计算。
            if (unit > int.MaxValue / targets.Count) return "SSC_Conversion_Invalid";
            preview = new SSCConversionPreview(selection, Measure, 0, 1, unit * targets.Count, targets);
            return null;
        }

        // 永久凝胶肢体继承 HediffWithComps，原版义肢查询无法排除它们。
        private static bool Eligible(HediffSet health, BodyPartRecord part) =>
            !health.PartOrAnyAncestorHasDirectlyAddedParts(part) &&
            !health.hediffs.Exists(h => h.Part == part && h.def.defName is Arm or Leg);

        // 临时过程一经移除便无法再次结算。扣料与移除前都要确认定义能生成对应类型的永久结果。
        internal static HediffDef Result(string name)
        {
            var def = DefDatabase<HediffDef>.GetNamedSilentFail(name);
            return def?.hediffClass == (name == Arm ? typeof(Hediff_GelatinizedArm) : typeof(Hediff_GelatinizedLeg))
                ? def : null;
        }

        // 调用前已比对原部位、结果和过程 ID。先确认永久定义可用，再结束原过程，避开手术的缺肢兜底。
        internal static bool Apply(Pawn pawn, SSCConversionTarget target, Func<bool> current)
        {
            var def = Result(target.DefName);
            if (def == null || !current()) return false;
            var health = pawn.health.hediffSet;
            var part = target.Part;
            if (target.RecordId != null)
            {
                var process = health.hediffs.Find(h => h.Part == part && h is Hediff_GelatinizationTemporary &&
                    h.GetUniqueLoadID() == target.RecordId);
                if (!GelatinizationProcessUtility.TryComplete(process)) return false;
                // 移除会触发健康回调。不能向已替换的身体、缺肢或新一轮适应追加旧结果。
                if (!current() || health.PartIsMissing(part) || !Eligible(health, part) ||
                    health.hediffs.Exists(h => h.Part == part && h is Hediff_GelatinizationTemporary)) return false;
            }
            // 成功取决于原肢体上是否实际保留永久结果，不能沿用开发记录的 Severity >= 1 判据。
            pawn.health.AddHediff(def, part);
            return current() && health.hediffs.Exists(h => h.Part == part && h.def == def);
        }
    }
}
