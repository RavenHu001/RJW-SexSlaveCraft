// AI 辅助生成：共用催眠复用原版严重度与衰减，兼容旧凝胶倒计时。
using RimWorld;
using Verse;

namespace SexSlaveCraft
{
    public sealed class HediffCompProperties_SSCHypnosisDecay : HediffCompProperties_SeverityPerDay
    {
        public HediffCompProperties_SSCHypnosisDecay() => compClass = typeof(HediffComp_SSCHypnosisDecay);
    }

    public sealed class HediffComp_SSCHypnosisDecay : HediffComp_SeverityPerDay
    {
        // 与原版 HediffComp_SeverityModifierBase 的结算间隔一致，供设施组件使用同一角色节拍。
        internal const int SettlementInterval = 200;

        public override float SeverityChangePerDay()
        {
            float severityChange = base.SeverityChangePerDay();
            return severityChange < 0f ? severityChange * SSCNaturalDecayStats.HypnosisFactorFor(Pawn) : severityChange;
        }

        public override void CompPostTickInterval(ref float severityAdjustment, int delta)
        {
            if (!Pawn.IsHashIntervalTick(SettlementInterval, delta))
                return;

            base.CompPostTickInterval(ref severityAdjustment, delta);
            HediffDef facilityDef = HediffComp_SSCMeditationDecoration.EffectDef;
            Hediff facilityEffect = facilityDef == null ? null : Pawn.health.hediffSet.GetFirstHediffOfDef(facilityDef);
            if (facilityEffect?.TryGetComp<HediffComp_SSCMeditationDecoration>() is { } facility &&
                SSCCorruptionGelEffectUtility.CanReceive(Pawn))
            {
                // 原版以净值写入严重度一次，统一处理档位变化和封顶。
                severityAdjustment += facility.HypnosisPerBatch;
            }
        }
    }

    public sealed class Hediff_SSCCorruptionGelEffect : HediffWithComps
    {
        private static readonly HediffStage NeutralStage = new HediffStage();
        private bool? observedActive;
        public override bool ShouldRemove => base.ShouldRemove || SSCIdentityUtility.IsMaster(pawn);

        /// <summary>失去身体资格时暂停属性；严重度仍由原版组件推进。</summary>
        public override HediffStage CurStage => SSCCorruptionGelEffectUtility.IsActive(this) ? base.CurStage : NeutralStage;

        /// <summary>身份和人格变化也会换有效阶段；严重度跨档由原版自行通知。</summary>
        internal void RefreshEffects()
        {
            if (Scribe.mode != LoadSaveMode.Inactive) return;
            bool active = SSCCorruptionGelEffectUtility.IsActive(this);
            if (observedActive == active) return;
            observedActive = active;
            pawn?.health?.hediffSet?.DirtyCache();
            pawn?.needs?.mood?.thoughts?.situational?.Notify_SituationalThoughtsDirty();
        }

        public override void PostAdd(DamageInfo? dinfo)
        {
            base.PostAdd(dinfo);
            RefreshEffects();
        }
        public override void PostRemoved() { base.PostRemoved(); RefreshEffects(); }
        public override void PostTickInterval(int delta) { base.PostTickInterval(delta); RefreshEffects(); }

        public override void ExposeData()
        {
            base.ExposeData();
            if (Scribe.mode != LoadSaveMode.LoadingVars) return;

            // 旧组件到期时会省略零值的剩余 tick，但仍保存原始期限。
            int remaining = -1;
            int legacyDuration = 0;
            Scribe_Values.Look(ref remaining, "ticksToDisappear", -1);
            Scribe_Values.Look(ref legacyDuration, "disappearsAfterTicks", 0);
            if (remaining == -1 && legacyDuration <= 0) return;

            // 原版在解析交叉引用时才回填 pawn。此处和原版读档一样恢复字段，
            // 避免在健康载体未就绪时由 Severity setter 发通知。
            var decay = this.TryGetComp<HediffComp_SeverityPerDay>();
            if (decay?.props is not HediffCompProperties_SeverityPerDay decayProperties) return;
            decay.severityPerDay = decayProperties.CalculateSeverityPerDay();
            severityInt = UnityEngine.Mathf.Clamp(
                remaining / (float)GenDate.TicksPerDay * -decay.severityPerDay, def.minSeverity, def.maxSeverity);
        }
    }

    /// <summary>延续原生状态说明，但不把主人、空壳或已到期的尚未清理记录当作有效心情。</summary>
    public sealed class ThoughtWorker_SSCCorruptionGel : ThoughtWorker_Hediff
    {
        protected override ThoughtState CurrentStateInternal(Pawn p)
            => SSCCorruptionGelEffectUtility.IsActive(SSCCorruptionGelEffectUtility.Find(p))
                ? base.CurrentStateInternal(p) : ThoughtState.Inactive;
    }
}
