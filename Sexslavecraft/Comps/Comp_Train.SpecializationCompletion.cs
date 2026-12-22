// AI 辅助生成
using Verse;

namespace SexSlaveCraft
{
    public partial class CompSexSlaveTraining
    {
        /// <summary>补满已核对的普通培养，保留其他方向历史。终极化仍由人格凝胶处理。</summary>
        internal bool TryCompleteCurrentSpecialization(SexSlaveSpecializationType expected, float expectedProgress,
            out float completedProgress)
        {
            completedProgress = 0f;
            if (parent is not Pawn pawn || pawn.TryGetComp<CompSexSlaveTraining>() != this ||
                expected == SexSlaveSpecializationType.None || specializationType != expected ||
                !SSCIdentityUtility.IsSexSlave(pawn) || !SpecializationTrainingProgressUtility.CanReceiveTraining(pawn, expected) ||
                !(expectedProgress >= 0f && expectedProgress < SpecializationCompletionProgress) ||
                SpecializationTrainingProgressUtility.GetEffectiveProgress(pawn, this) != expectedProgress) return false;

            // 由原增量入口封顶并清理狐系研究余量，在健康回调之前归档本方向。
            if (AddSpecializationProgress(1f) != 1f) return false;
            SetSavedProgress(expected, specializationProgress);
            ReconcileSpecialization(pawn);
            if (pawn.TryGetComp<CompSexSlaveTraining>() != this || specializationType != expected ||
                specializationProgress != 1f) return false;
            completedProgress = specializationProgress;
            return true;
        }
    }
}
