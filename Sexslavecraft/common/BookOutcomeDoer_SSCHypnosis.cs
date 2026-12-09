// AI 辅助生成
using System;
using RimWorld;
using Verse;

namespace SexSlaveCraft
{
    public sealed class BookOutcomeProperties_SSCHypnosis : BookOutcomeProperties
    {
        public override Type DoerClass => typeof(BookOutcomeDoer_SSCHypnosis);
    }

    public sealed class BookOutcomeDoer_SSCHypnosis : BookOutcomeDoer
    {
        private static readonly SimpleCurve SeverityPerHourByQuality = new SimpleCurve
        {
            new CurvePoint((int)QualityCategory.Awful, 0.06f),
            new CurvePoint((int)QualityCategory.Poor, 0.09f),
            new CurvePoint((int)QualityCategory.Normal, 0.12f),
            new CurvePoint((int)QualityCategory.Good, 0.15f),
            new CurvePoint((int)QualityCategory.Excellent, 0.18f),
            new CurvePoint((int)QualityCategory.Masterwork, 0.21f),
            new CurvePoint((int)QualityCategory.Legendary, 0.24f)
        };

        private float SeverityPerHour => SeverityPerHourByQuality.Evaluate((int)Quality);

        public override bool DoesProvidesOutcome(Pawn reader) => true;

        public override void OnReadingTick(Pawn reader, float factor)
        {
            SSCHypnosisUtility.TryApply(reader, SeverityPerHour / GenDate.TicksPerHour * factor);
        }

        public override string GetBenefitsString(Pawn reader = null)
        {
            string rate = SeverityPerHour.ToStringPercent("F0");
            return "SSC_HypnosisBook_ReadingBenefit".TryTranslate(out var template)
                ? " - " + template.Formatted(rate)
                : $" - Hypnosis +{rate}/h";
        }

        // 原版书籍会存下详细简介，旧书也按当前数值配置刷新收益行。
        public override bool BenefitDetailsCanChange(Pawn reader = null) => true;
    }
}
