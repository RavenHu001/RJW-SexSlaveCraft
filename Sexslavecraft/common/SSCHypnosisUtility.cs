// AI 辅助生成
using Verse;

namespace SexSlaveCraft
{
    public static class SSCHypnosisUtility
    {
        /// <summary>向目标身体施加严重度增量。返回值表示施加请求被接受。</summary>
        public static bool TryApply(Pawn target, float severityDelta)
        {
            HediffDef effect = DefDatabase<HediffDef>.GetNamedSilentFail(SSCCorruptionGelEffectUtility.EffectDefName);
            return SSCCorruptionGelEffectUtility.Apply(target, effect, severityDelta);
        }
    }
}
