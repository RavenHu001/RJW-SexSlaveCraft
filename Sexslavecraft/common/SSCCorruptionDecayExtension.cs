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

    public sealed class SSCCorruptionDecayExtension : DefModExtension
    {
        public List<SSCCorruptionDecayTier> sexNeedTiers;
        private bool valid;

        public override void ResolveReferences(Def parentDef)
        {
            valid = HasValidTiers();
        }

        public override IEnumerable<string> ConfigErrors()
        {
            if (!HasValidTiers())
                yield return "Corruption decay requires sex need thresholds in strictly increasing order in (0, 1], with multipliers in [0, 1].";
        }

        internal float GetSexNeedMultiplier(float sexNeed)
        {
            if (valid)
            {
                foreach (var tier in sexNeedTiers)
                {
                    if (sexNeed < tier.belowSexNeed) return tier.multiplier;
                }
            }
            return 1f;
        }

        private bool HasValidTiers()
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
