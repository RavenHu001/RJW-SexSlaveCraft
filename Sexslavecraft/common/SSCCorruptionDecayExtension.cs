// AI 辅助生成
using System.Collections.Generic;
using Verse;

namespace SexSlaveCraft
{
    public sealed class SSCCorruptionDecayTier
    {
        public float belowSexNeed;
        public float multiplier = float.NaN;
    }

    public sealed class SSCCorruptionOpinionTier
    {
        public int minOpinion = int.MinValue;
        public float multiplier = float.NaN;
    }

    public sealed class SSCCorruptionDecayExtension : DefModExtension
    {
        public List<SSCCorruptionDecayTier> sexNeedTiers;
        public List<SSCCorruptionOpinionTier> masterOpinionTiers;
        private bool validSexNeedTiers;
        private bool validOpinionTiers;

        public override void ResolveReferences(Def parentDef)
        {
            // 在 Def 加载时分别校验两组档位。查询时只让配置出错的那一组回退到 ×1。
            validSexNeedTiers = HasValidSexNeedTiers();
            validOpinionTiers = HasValidOpinionTiers();
        }

        public override IEnumerable<string> ConfigErrors()
        {
            if (!HasValidSexNeedTiers())
                yield return "Corruption decay requires sex need thresholds in strictly increasing order in (0, 1], with multipliers in [0, 1].";
            if (!HasValidOpinionTiers())
                yield return "Corruption decay requires master opinion thresholds in strictly increasing order in [-100, 100], with multipliers in [0, 1].";
        }

        internal float GetSexNeedMultiplier(float sexNeed)
        {
            // 升序取第一个严格上限，恰好到达阈值时进入下一档。
            if (validSexNeedTiers)
            {
                foreach (var tier in sexNeedTiers)
                {
                    if (sexNeed < tier.belowSexNeed) return tier.multiplier;
                }
            }
            return 1f;
        }

        internal float GetMasterOpinionMultiplier(int opinion)
        {
            if (!validOpinionTiers) return 1f;
            // 好感用含边界的下限，倒序取已达到的最高档。
            for (int i = masterOpinionTiers.Count - 1; i >= 0; i--)
                if (opinion >= masterOpinionTiers[i].minOpinion) return masterOpinionTiers[i].multiplier;
            return 1f;
        }

        private bool HasValidOpinionTiers()
        {
            if (masterOpinionTiers == null || masterOpinionTiers.Count == 0) return false;
            int previous = -101;
            foreach (var tier in masterOpinionTiers)
            {
                if (tier == null || tier.minOpinion <= previous || tier.minOpinion > 100 ||
                    !float.IsFinite(tier.multiplier) || tier.multiplier < 0f || tier.multiplier > 1f)
                    return false;
                previous = tier.minOpinion;
            }
            return true;
        }

        private bool HasValidSexNeedTiers()
        {
            if (sexNeedTiers == null || sexNeedTiers.Count == 0) return false;

            float previousThreshold = 0f;
            foreach (var tier in sexNeedTiers)
            {
                if (tier == null || !float.IsFinite(tier.belowSexNeed) ||
                    tier.belowSexNeed <= previousThreshold || tier.belowSexNeed > 1f ||
                    !float.IsFinite(tier.multiplier) || tier.multiplier < 0f || tier.multiplier > 1f)
                    return false;

                previousThreshold = tier.belowSexNeed;
            }
            return true;
        }
    }
}
