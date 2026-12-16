// AI 辅助生成
using Verse;

namespace SexSlaveCraft
{
    public static class SSCHypnosisUtility
    {
        /// <summary>将有限的正数严重度增量提交给共用身体药效，由载体判断资格、叠加与封顶。</summary>
        /// <returns>施加请求被接受时返回 true。达到上限后仍可接受请求，实际增量以身体记录为准。</returns>
        public static bool TryApply(Pawn target, float severityDelta) => TryApplyBatches(target, severityDelta, 1);

        // 只有持续来源在首次建立催眠时会传入多批。书籍等即时输入只交一批，
        // 两条路径最终共用 Apply 的受药资格、人格复查和严重度上限。
        internal static bool TryApplyBatches(Pawn target, float severityDelta, int batches)
        {
            // 使用已保存于旧档的凝胶 Hediff 定义，让各来源写入同一个身体实例。
            HediffDef effect = DefDatabase<HediffDef>.GetNamedSilentFail(SSCCorruptionGelEffectUtility.EffectDefName);
            if (batches > 1 && effect != null)
                severityDelta = HediffComp_SSCHypnosisDecay.FirstDose(target, effect, severityDelta, batches);
            return SSCCorruptionGelEffectUtility.Apply(target, effect, severityDelta);
        }
    }
}
