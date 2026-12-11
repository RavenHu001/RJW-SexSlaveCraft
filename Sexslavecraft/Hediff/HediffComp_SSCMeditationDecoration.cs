// AI 辅助生成：冥想装饰在现有催眠节拍上提供固定剂量。
using Verse;

namespace SexSlaveCraft
{
    public sealed class HediffCompProperties_SSCMeditationDecoration : HediffCompProperties
    {
        public float hypnosisPerBatch;
        public float corruptionPerBatch;

        public HediffCompProperties_SSCMeditationDecoration() => compClass = typeof(HediffComp_SSCMeditationDecoration);
    }

    public sealed class HediffComp_SSCMeditationDecoration : HediffComp
    {
        private const string EffectDefName = "SSC_Hediff_CorruptionCrystalMeditationDecoration";

        private HediffCompProperties_SSCMeditationDecoration Props => (HediffCompProperties_SSCMeditationDecoration)props;
        internal float HypnosisPerBatch => Props.hypnosisPerBatch;

        internal static HediffDef EffectDef => DefDatabase<HediffDef>.GetNamedSilentFail(EffectDefName);
        internal static bool IsEffectDef(HediffDef def) => def?.defName == EffectDefName;

        public override void CompPostTickInterval(ref float severityAdjustment, int delta)
        {
            Pawn pawn = Pawn;
            if (!pawn.IsHashIntervalTick(HediffComp_SSCHypnosisDecay.SettlementInterval, delta) ||
                !SSCCorruptionGelEffectUtility.CanReceive(pawn))
                return;

            // 已有共用状态时由其衰减组件接收剂量。原版健康遍历按快照执行，新建状态从下一次更新开始回调。
            if (SSCCorruptionGelEffectUtility.Find(pawn) == null)
            {
                Pawn_HealthTracker health = pawn.health;
                object personality = SSCPersonalityRuntimeUtility.Capture(pawn);
                SSCHypnosisUtility.TryApply(pawn, HypnosisPerBatch);

                // 首次挂催眠会触发健康通知。后续恶堕增量只交付给发起结算时的身体和人格。
                if (pawn.health != health || !SSCPersonalityRuntimeUtility.IsCurrent(pawn, personality) ||
                    !SSCCorruptionGelEffectUtility.CanReceive(pawn))
                    return;
            }

            CorruptionUtility.AddCorruption(pawn, Props.corruptionPerBatch);
        }
    }
}
