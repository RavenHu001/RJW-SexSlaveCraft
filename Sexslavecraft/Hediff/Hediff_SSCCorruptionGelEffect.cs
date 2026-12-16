// AI 辅助生成：共用催眠复用原版严重度与衰减，兼容旧凝胶倒计时。
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace SexSlaveCraft
{
    public sealed class HediffCompProperties_SSCHypnosisDecay : HediffCompProperties_SeverityPerDay
    {
        public HediffCompProperties_SSCHypnosisDecay() => compClass = typeof(HediffComp_SSCHypnosisDecay);

        public override void ResolveReferences(HediffDef parent)
        {
            base.ResolveReferences(parent);
            // 等 XML 交叉引用解析完成再筛选属性。派生阶段不插入 stages，原版索引仍只表示催眠深度。
            if (parent.stages == null) return;
            foreach (var stage in parent.stages)
                if (stage is HediffStage_SSCHypnosis template) template.Prepare();
        }
    }

    /// <summary>每个严重度阶段派生一份共享的适应效果。XML 原阶段始终留给常规角色。</summary>
    public sealed class HediffStage_SSCHypnosis : HediffStage
    {
        public float slaveWorkSpeedOffset;
        [Unsaved(false)] private HediffStage adapted;
        internal HediffStage Adapted => adapted ?? this;

        internal void Prepare()
        {
            // 修改副本的列表，不改原有条目。未启用 Ideology 时原列表中就没有动摇系数。
            var variant = (HediffStage_SSCHypnosis)MemberwiseClone();
            variant.adapted = null;
            variant.capMods = capMods?.FindAll(m => m.capacity?.defName != "Consciousness");
            variant.statFactors = statFactors?.FindAll(m => m.stat?.defName != "CertaintyLossFactor");
            // 保留压制偏移等原有条目。工作速度先按偏移合计，再由原版乘上产胶等来源的倍率。
            variant.statOffsets = statOffsets == null ? new List<StatModifier>() : new List<StatModifier>(statOffsets);
            variant.statOffsets.Add(new StatModifier
            {
                stat = DefDatabase<StatDef>.GetNamed("WorkSpeedGlobal"),
                value = slaveWorkSpeedOffset
            });
            adapted = variant;
        }
    }

    public sealed class HediffComp_SSCHypnosisDecay : HediffComp_SeverityPerDay
    {
        // 提示显示长期平均速率。每小时可以跨过非整数批，不能用整除或一次回调的 delta 换算。
        internal static float HourlyDose(float perBatch) => perBatch * GenDate.TicksPerHour / SeverityUpdateInterval;

        /// <summary>按角色的原版错峰位置计算本轮经过的完整结算点数，设施、项圈和自然衰减共用。</summary>
        /// <param name="delta">健康回调实际传入的累计步长。外部跳过更新且没有传递步长时，无法推知漏掉的时间。</param>
        internal static int BatchesElapsed(Pawn pawn, int delta)
        {
            if (delta <= 0) return 0;
            if (delta == 1) return pawn.IsHashIntervalTick(SeverityUpdateInterval) ? 1 : 0;

            // 原版的布尔判断只能表示是否到点。整周期数与相位无关，例如 2,000 tick 总是十批。
            // 余段至多再覆盖一个结算点，无需逐 tick 补跑或在短期 Hediff 上持久化余量。
            int whole = delta / SeverityUpdateInterval;
            int remainder = delta % SeverityUpdateInterval;
            if (remainder == 0) return whole;

            // HashOffsetTicks 可以是负数。取正余数得到距最近结算点的距离，
            // 即使长短回调交替，也只统计 (当前 tick - delta, 当前 tick] 内的结算点。
            int sinceLast = pawn.HashOffsetTicks() % SeverityUpdateInterval;
            if (sinceLast < 0) sinceLast += SeverityUpdateInterval;
            return whole + (sinceLast < remainder ? 1 : 0);
        }

        // 健康系统先复制待更新列表，新增的催眠从下一批才参加衰减。
        // 此时尚无催眠实例，只能从 Def 取固定日降和角色当前倍率，按首批剂量加后续净额合并。
        // 1.7 共用催眠没有随机日降或分阶段日降。若改为随阶段变化，须一并调整此处的假设。
        internal static float FirstDose(Pawn pawn, HediffDef def, float perBatch, int batches)
        {
            if (def.CompProps<HediffCompProperties_SSCHypnosisDecay>() is not { } decay)
                return perBatch * batches;
            float change = AdjustDaily(pawn, decay.severityPerDay) * (SeverityUpdateInterval / (float)GenDate.TicksPerDay);
            return perBatch + (perBatch + change) * (batches - 1);
        }

        private static float AdjustDaily(Pawn pawn, float daily) =>
            daily < 0f ? daily * SSCNaturalDecayStats.HypnosisFactorFor(pawn) : daily;

        public override float SeverityChangePerDay()
        {
            return AdjustDaily(Pawn, base.SeverityChangePerDay());
        }

        public override void CompPostTickInterval(ref float severityAdjustment, int delta)
        {
            int batches = BatchesElapsed(Pawn, delta);
            if (batches == 0) return;

            // 原版 HediffWithComps 在全部组件回调结束后才把 severityAdjustment 写回一次。
            // 先取含角色倍率的自然衰减，再加设施总剂量，避免先触底移除或先封顶再扣衰减。
            // 只放大本组件的净额。原版传入的引用还可能含有其他组件已经写入的调整。
            float perBatch = 0f;
            // 上面已确认跨过结算点，给原版完整的一个周期，取一次原版日降换算。
            base.CompPostTickInterval(ref perBatch, SeverityUpdateInterval);
            perBatch += HediffComp_SSCCrystalFacility.SettleBatch(parent, batches);
            severityAdjustment += perBatch * batches;
        }
    }

    public sealed class Hediff_SSCCorruptionGelEffect : HediffWithComps
    {
        private static readonly HediffStage NeutralStage = new HediffStage();
        // 只在身份和健康事件中重新选择进度载体，不把适应资格写入存档。
        private bool adapted;
        private HediffStage observedStage;
        public override bool ShouldRemove => base.ShouldRemove || SSCIdentityUtility.IsMaster(pawn);

        /// <summary>失去身体资格时暂停属性；严重度仍由原版组件推进。</summary>
        public override HediffStage CurStage
        {
            get
            {
                if (!SSCCorruptionGelEffectUtility.IsActive(this)) return NeutralStage;
                var stage = base.CurStage;
                return adapted && stage is HediffStage_SSCHypnosis template ? template.Adapted : stage;
            }
        }

        // 多阶段 Def 的默认信息页没有当前实例的属性，沿用健康栏显示的同一组原版条目。
        public override IEnumerable<StatDrawEntry> SpecialDisplayStats(StatRequest req) =>
            HediffStatsUtility.SpecialDisplayStats(CurStage, this);

        /// <summary>有主与无主交接时只需判断是否仍有进度，保持原严重度、心情索引和场次记账。</summary>
        internal void RefreshEffects()
        {
            if (Scribe.mode != LoadSaveMode.Inactive) return;
            // 手动指定的性奴可以没有进度。这里看载体是否存在，低于首阶阈值的记录也算。
            adapted = SSCIdentityUtility.IsSexSlave(pawn) && TrainingOutcomeUtility.GetSexSlaveProgress(pawn) != null;
            RefreshStage();
        }

        private void RefreshStage()
        {
            if (Scribe.mode != LoadSaveMode.Inactive) return;
            var stage = CurStage;
            // 同一深度的常规档和适应档索引相同，但各自复用独立的阶段对象。
            // 按引用比较也能识别免疫时的中性阶段，避免每次健康更新都清缓存。
            if (ReferenceEquals(observedStage, stage)) return;
            observedStage = stage;
            // 身份变化可以在严重度不变时改变意识。健康缓存和 StatWorker 的短期缓存分别失效。
            pawn?.health?.hediffSet?.DirtyCache();
            SSCCorruptionGelProductionUtility.ClearWorkSpeedCache(pawn);
            if (pawn != null && ModsConfig.IdeologyActive)
                StatDefOf.CertaintyLossFactor?.Worker.ClearCacheForThing(pawn);
            pawn?.needs?.mood?.thoughts?.situational?.Notify_SituationalThoughtsDirty();
        }

        public override void PostAdd(DamageInfo? dinfo)
        {
            base.PostAdd(dinfo);
            RefreshEffects();
        }
        public override void PostRemoved() { base.PostRemoved(); RefreshEffects(); }
        public override void PostTickInterval(int delta) { base.PostTickInterval(delta); RefreshStage(); }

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
