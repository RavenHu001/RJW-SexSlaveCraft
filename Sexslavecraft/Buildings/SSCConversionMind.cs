// AI 辅助生成
using Verse;

namespace SexSlaveCraft
{
    /// <summary>只接受已经选定的方向。白名单控制舱体开放范围，持续资格沿用普通培养。</summary>
    internal sealed class ConversionWorker_Specialization : SSCConversionSingleWorker
    {
        internal override SSCConversionMeasure Measure => SSCConversionMeasure.Specialization;

        internal override string Preview(Pawn pawn, SSCConversionSelection selection, out SSCConversionPreview preview)
        {
            preview = default;
            var comp = pawn.TryGetComp<CompSexSlaveTraining>();
            if (comp == null || comp.parent != pawn || !SSCIdentityUtility.IsSexSlave(pawn))
                return "SSC_Conversion_SpecializationIneligible";
            var type = comp.specializationType;
            if (type == SexSlaveSpecializationType.None) return "SSC_Conversion_NoSpecialization";
            if (!selection.Project.allowedSpecializations.Contains(type)) return "SSC_Conversion_SpecializationUnsupported";
            if (!SpecializationTrainingProgressUtility.CanReceiveTraining(pawn, type))
                return "SSC_Conversion_SpecializationIneligible";
            float before = SpecializationTrainingProgressUtility.GetEffectiveProgress(pawn, comp);
            if (!float.IsFinite(before) || before < 0f || before > 1f) return "SSC_Conversion_SpecializationIneligible";
            if (before >= CompSexSlaveTraining.SpecializationCompletionProgress)
                return "SSC_Conversion_SpecializationComplete";
            preview = new SSCConversionPreview(selection, Measure, before, 1f, selection.Project.pnaCost, Specialization: type);
            return null;
        }

        internal override SSCConversionResult Apply(Pawn pawn, SSCConversionPreview item, SSCConversionSubject subject)
        {
            var comp = pawn.TryGetComp<CompSexSlaveTraining>();
            return comp != null && comp.TryCompleteCurrentSpecialization(item.Specialization, item.Before, out float completed)
                ? item.Result(completedValue: completed) : item.Result("SSC_Pod_LetterChanged");
        }
    }
}
