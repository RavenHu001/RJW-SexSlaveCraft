// AI 辅助生成：通过原版角色属性读取自然衰减倍率。
using RimWorld;
using Verse;

namespace SexSlaveCraft
{
    internal static class SSCNaturalDecayStats
    {
        internal const string CorruptionDefName = "SSC_CorruptionDecayFactor";
        internal const string HypnosisDefName = "SSC_HypnosisDecayFactor";

        internal static float CorruptionFactorFor(Pawn pawn) => GetFactor(pawn, CorruptionDefName);

        internal static float HypnosisFactorFor(Pawn pawn) => GetFactor(pawn, HypnosisDefName);

        private static float GetFactor(Pawn pawn, string defName)
        {
            var stat = DefDatabase<StatDef>.GetNamedSilentFail(defName);
            if (pawn == null || stat == null) return 1f;

            // 按当前装备和健康状态计算，沿用原版偏移、乘数和最终限幅。
            float value = stat.Worker.GetValue(StatRequest.For(pawn));
            return float.IsFinite(value) ? UnityEngine.Mathf.Max(0f, value) : 1f;
        }
    }
}
