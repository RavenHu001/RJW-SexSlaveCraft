using System.Text;
using RimWorld;
using Verse;

namespace SexSlaveCraft
{
    /// <summary>Applies a Hediff offset when a vanilla stat worker uses its own base calculation.</summary>
    public sealed class StatPart_SSCHediffStatOffset : StatPart
    {
        public StatDef offsetStat;
        public bool subtract;

        public override void TransformValue(StatRequest req, ref float val)
        {
            if (offsetStat == null || req.Thing is not Pawn pawn || pawn.health?.hediffSet == null) return;

            foreach (Hediff hediff in pawn.health.hediffSet.hediffs)
                val += GetOffset(pawn, hediff);
        }

        public override string ExplanationPart(StatRequest req)
        {
            if (offsetStat == null || req.Thing is not Pawn pawn || pawn.health?.hediffSet == null) return null;

            StringBuilder explanation = null;
            foreach (Hediff hediff in pawn.health.hediffSet.hediffs)
            {
                float offset = GetOffset(pawn, hediff);
                if (offset == 0f) continue;
                if (explanation == null) explanation = new StringBuilder();
                else explanation.AppendLine().Append("   ");
                explanation.Append(hediff.def.LabelCap).Append(": ")
                    .Append(offsetStat.ValueToString(offset, ToStringNumberSense.Offset, finalized: false));
            }
            return explanation?.ToString();
        }

        private float GetOffset(Pawn pawn, Hediff hediff)
        {
            var stage = hediff.CurStage;
            if (stage == null) return 0f;
            float value = HediffStatsUtility.GetStatOffsetForSeverity(offsetStat, stage, pawn, hediff.Severity);
            return subtract ? -value : value;
        }
    }
}
