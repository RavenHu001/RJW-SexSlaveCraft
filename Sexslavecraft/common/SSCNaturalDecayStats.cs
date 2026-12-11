// AI 辅助生成：通过原版角色属性读取自然衰减倍率。
using RimWorld;
using rjw;
using Verse;

namespace SexSlaveCraft
{
    internal static class SSCNaturalDecayStats
    {
        internal const string CorruptionDefName = "SSC_CorruptionDecayFactor";
        internal const string HypnosisDefName = "SSC_HypnosisDecayFactor";

        internal static float CorruptionFactorFor(Pawn pawn) => GetFactor(pawn, CorruptionDefName);

        internal static float HypnosisFactorFor(Pawn pawn) => GetFactor(pawn, HypnosisDefName);

        // 取角色实际拥有的需求及其 Def，兼容使用派生需求类的角色。
        internal static Need_Corruption CorruptionNeed(Pawn pawn) =>
            pawn?.needs?.AllNeeds.Find(static need => need is Need_Corruption) as Need_Corruption;

        private static float GetFactor(Pawn pawn, string defName)
        {
            var stat = DefDatabase<StatDef>.GetNamedSilentFail(defName);
            if (pawn == null || stat == null) return 1f;

            // 直接按当前请求求值。产胶停启、需求跨档和好感变化都可能发生在两次扣减之间，
            // 即使角色没有增删 Hediff，下次扣减也要读到新的倍率。
            float value = stat.Worker.GetValue(StatRequest.For(pawn));
            return float.IsFinite(value) ? UnityEngine.Mathf.Max(0f, value) : 1f;
        }
    }

    /// <summary>按是否具有恶堕需求决定显示。倍率回到 100% 时仍可检查相互抵消的来源。</summary>
    public sealed class StatWorker_SSCNaturalDecay : StatWorker
    {
        public override bool ShouldShowFor(StatRequest req) =>
            req.Thing is Pawn pawn && SSCNaturalDecayStats.CorruptionNeed(pawn) != null && base.ShouldShowFor(req);
    }

    /// <summary>原版已合计各部位的阶段偏移并应用 Hediff 乘数，这里只补上两项动态倍率。</summary>
    public sealed class StatPart_SSCCorruptionDecay : StatPart
    {
        public override void TransformValue(StatRequest req, ref float val)
        {
            var factors = GetFactors(req);
            val *= factors.sexNeed * factors.opinion;
        }

        public override string ExplanationPart(StatRequest req)
        {
            var factors = GetFactors(req);
            static string Line(string key, float factor) =>
                key.Translate() + " " + CompProperties_SSCApparelStatFactors.FormatFactor(factor);

            string text = factors.sexNeed == 1f ? null : Line("SSC_CorruptionDecay_SexNeed", factors.sexNeed);
            if (factors.opinion == 1f) return text;

            string opinion = Line("SSC_CorruptionDecay_MasterOpinion", factors.opinion);
            return text == null ? opinion : text + "\n" + opinion;
        }

        private static (float sexNeed, float opinion) GetFactors(StatRequest req)
        {
            if (req.Thing is not Pawn pawn) return (1f, 1f);
            var config = SSCNaturalDecayStats.CorruptionNeed(pawn)?.def?.GetModExtension<SSCCorruptionDecayExtension>();
            if (config == null) return (1f, 1f);

            var sexNeed = pawn.needs.TryGetNeed<Need_Sex>();
            // 读取当前角色对锁链所绑定主人的好感。反向好感和指定调教员均不参与。
            Pawn master = SSCBondUtility.GetBoundMaster(pawn);
            return (sexNeed == null ? 1f : config.GetSexNeedMultiplier(sexNeed.CurLevel),
                master == null || pawn.relations == null ? 1f : config.GetMasterOpinionMultiplier(pawn.relations.OpinionOf(master)));
        }
    }
}
