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
        // 详情和结算共用这张表，单位是每有效阅读小时增加的基础严重度。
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

        // 原版选书流程只需知道本书提供收益，身体受效资格由共用入口判断。
        public override bool DoesProvidesOutcome(Pawn reader) => true;

        public override void OnReadingTick(Pawn reader, float factor)
        {
            // 原版已将本次 tick 数乘上阅读速度与房间加成，factor 是有效阅读 tick 数。
            SSCHypnosisUtility.TryApply(reader, SeverityPerHour / GenDate.TicksPerHour * factor);
        }

        public override string GetBenefitsString(Pawn reader = null)
        {
            string rate = SeverityPerHour.ToStringPercent("F0");
            return "SSC_HypnosisBook_ReadingBenefit".TryTranslate(out var template)
                ? " - " + template.Formatted(rate)
                : $" - Hypnosis +{rate}/h";
        }

        // 允许原版用保存的简介重新拼装详情，从当前品质和语言读取催眠效果行。
        public override bool BenefitDetailsCanChange(Pawn reader = null) => true;
    }
}
