// AI 辅助生成
using System;
using System.Collections.Generic;
using System.Linq;
using rjw.Modules.Interactions;
using Verse;

namespace SexSlaveCraft
{
    /// <summary>
    /// 一处已报价的开发目标。record 的值比较也涵盖私有字段，供付款前整单核对和出舱逐处复核。
    /// 同一个身体部位可同时承载 RJW 器官和 SSC 开发记录，二者都可能单独被替换。
    /// </summary>
    internal sealed record SSCConversionTarget : IExposable
    {
        internal BodyPartRecord Part;
        internal string DefName;
        internal float Before;
        // partDef 校验读档后部位的类型。两个 ID 分别指原开发记录和器官，null 表示报价时没有该记录。
        // 只保留 ID，即使之后移除了 Hediff，读档也无需解析已不存在的跨对象引用。
        private string partDef, recordId, organId;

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

    // 四项共用定价与目标列表。只有查询和出舱复核才枚举部位，不在舱内推进训练或模拟手术。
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
}
