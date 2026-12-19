// AI 辅助生成
using HarmonyLib;
using RimWorld;
using Verse;

namespace SexSlaveCraft
{
    /// <summary>在原版和感知催化剂算完等级之后取保底。保留更高等级、项目标签、体型和实际学习进度。</summary>
    [HarmonyPatch(typeof(TrainableUtility), nameof(TrainableUtility.GetTrainability), typeof(Pawn))]
    internal static class DesireBeastTrainability
    {
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(Pawn pawn, ref TrainabilityDef __result)
        {
            // 野化影响征召权，身体上的能力和可训练度仍存在。
            var floor = DesireBeastControlUtility.FindOn(pawn)?.TrainingFloor;
            if (floor != null && (__result == null || __result.intelligenceOrder < floor.intelligenceOrder))
                __result = floor;
        }
    }
}
