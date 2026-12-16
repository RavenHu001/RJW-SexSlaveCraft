// AI 辅助生成：结晶设施和穿戴项圈共用角色的催眠节拍，每个 HediffDef 最多提供一份剂量。
using System.Collections.Generic;
using Verse;

namespace SexSlaveCraft
{
    /// <summary>
    /// 每类持续来源在自己的全身 HediffDef 上配置一组剂量。两项均为每批绝对增量，
    /// 1 表示 100 个百分点。某项填 0 可只提供另一项效果。
    /// </summary>
    public sealed class HediffCompProperties_SSCCrystalFacility : HediffCompProperties
    {
        public float hypnosisPerBatch;
        public float corruptionPerBatch;
        // 设施在覆盖消失时移除整个标记。项圈的标记还承载穿戴心情，故只按开关过滤剂量。
        public bool requiresActiveHypnosis;

        public HediffCompProperties_SSCCrystalFacility() => compClass = typeof(HediffComp_SSCCrystalFacility);

        internal bool ValidDose => float.IsFinite(hypnosisPerBatch) && hypnosisPerBatch >= 0f &&
            float.IsFinite(corruptionPerBatch) && corruptionPerBatch >= 0f;

        public override void ResolveReferences(HediffDef parent)
        {
            base.ResolveReferences(parent);
            // XML 交叉引用已就绪，按本 Def 的实际倍率一次生成，其他设施没有项圈阶段。
            if (parent.stages is [HediffStage_SSCCrystalCollar stage])
                stage.Prepare();
        }

        public override IEnumerable<string> ConfigErrors(HediffDef parentDef)
        {
            foreach (string error in base.ConfigErrors(parentDef)) yield return error;
            if (!ValidDose)
                yield return "Crystal facility doses must be finite and non-negative.";
            if (requiresActiveHypnosis && !parentDef.HasComp(typeof(HediffComp_RemoveIfApparelDropped)))
                yield return "Active hypnosis requires a link to the worn collar.";
        }
    }

    /// <summary>
    /// 设施由地图侧挂卸，项圈由穿戴组件挂卸。只在结算点读取当前来源，不追溯期间的状态变化。
    /// 各类设施共用角色的催眠节拍，已有催眠优先由衰减组件结算，否则由设施回调发起首次施加。
    /// </summary>
    public sealed class HediffComp_SSCCrystalFacility : HediffComp
    {
        // 记录本实例参与结算的游戏 tick，防止同一轮健康遍历中的后续回调再次发放。
        // 这里只为催眠和恶堕剂量去重。PNA 储备由物品存档，按每次健康回调的实际步长推进。
        private int lastBatchTick = -1;

        // 人格复制、还原和克隆只拿得到 Def。按组件识别可让新增设施自动沿用派生状态的排除规则。
        internal static bool IsEffectDef(HediffDef def) => def?.HasComp(typeof(HediffComp_SSCCrystalFacility)) == true;

        // 衰减、剂量、储备恢复和健康提示都跟随原版保存的 wornApparel。转交时旧记录可能仍在回调快照中，
        // 必须核对当前佩戴者，不能按 Def 从原角色身上找另一件同款项圈。佩戴关系不等于主动催眠资格。
        internal CompSSCCrystalCollar WornCollar()
        {
            var collar = parent.TryGetComp<HediffComp_RemoveIfApparelDropped>()?.wornApparel;
            return collar != null && Pawn != null && collar.Wearer == Pawn ? collar.TryGetComp<CompSSCCrystalCollar>() : null;
        }

        private bool Enabled(HediffCompProperties_SSCCrystalFacility dose) =>
            !dose.requiresActiveHypnosis || WornCollar()?.ActiveHypnosis == true;

        // 先在当前健康列表中合并所有剂量，遍历结束后再触发可能增删 Hediff 的通知。
        private static (float hypnosis, float corruption) TakeBatch(HediffSet set)
        {
            int tick = Find.TickManager.TicksGame;
            float hypnosis = 0f, corruption = 0f;
            foreach (Hediff hediff in set.hediffs)
            {
                if (hediff.pawn != set.pawn || hediff.TryGetComp<HediffComp_SSCCrystalFacility>() is not { } source ||
                    source.lastBatchTick == tick)
                    continue;

                // 同 Def 只取首条的剂量，但所有副本都要先记为已处理。首次施加的通知可能
                // 移除首条并更换人格，此时快照里的下一个副本即使变成首条也不能补发。
                source.lastBatchTick = tick;
                if (set.GetFirstHediffOfDef(hediff.def) != hediff) continue;

                // XML 检查报错后 Def 仍可能被加载。跳过无效来源，避免 NaN 污染其他设施的合计。
                var dose = (HediffCompProperties_SSCCrystalFacility)source.props;
                if (!dose.ValidDose || !source.Enabled(dose)) continue;
                hypnosis += dose.hypnosisPerBatch;
                corruption += dose.corruptionPerBatch;
            }
            return (hypnosis, corruption);
        }

        public override void CompPostTickInterval(ref float severityAdjustment, int delta)
        {
            Pawn pawn = Pawn;
            // requiresActiveHypnosis 标记与项圈绑定的剂量来源。地图设施没有穿戴者，跳过装备查询。
            // 储备只跟随穿戴状态的实际 delta。催眠可能关闭或由别的 Hediff 先结算，
            // 因此既不能在 TakeBatch 中恢复，也不能按跨过的催眠批次数折算时间。
            if (((HediffCompProperties_SSCCrystalFacility)props).requiresActiveHypnosis)
            {
                var collar = WornCollar();
                collar?.AdvancePnaReserve(delta);
                if (collar?.ActiveHypnosis != true) return;
            }
            // 设施先回调时，已有催眠会接管整批。催眠先回调时，本设施已在 TakeBatch 中登记。
            // 来源自身的 severityAdjustment 保持不变，覆盖结束或卸下装备时由各自的入口清理。
            int batches = HediffComp_SSCHypnosisDecay.BatchesElapsed(pawn, delta);
            if (batches == 0 || lastBatchTick == Find.TickManager.TicksGame || SSCCorruptionGelEffectUtility.Find(pawn) != null)
                return;

            // HealthTickInterval 在遍历前复制列表，本轮新建的催眠不会在同一批再扣自然衰减。
            SettleBatch(parent, batches);
        }

        /// <summary>处理当前角色的所有持续来源，调用方已确认跨过至少一个结算点。</summary>
        /// <param name="batches">当前健康回调覆盖的批数。合并期间只使用当下的来源和资格，不逐批重放挂卸事件。</param>
        /// <param name="caller">已有催眠，或在尚未建立催眠时先到达结算点的来源 Hediff。</param>
        /// <returns>已有催眠返回每批剂量，由衰减组件按批数合并净额。首次施加在这里完成，返回 0。</returns>
        internal static float SettleBatch(Hediff caller, int batches)
        {
            Pawn pawn = caller.pawn;
            Pawn_HealthTracker health = pawn.health;
            // 原版遍历的是快照，前面的回调可能已经移除了当前记录。
            if (health?.hediffSet is not { } set || !set.hediffs.Contains(caller))
                return 0f;

            var batch = TakeBatch(set);
            if ((batch.hypnosis == 0f && batch.corruption == 0f) || !SSCCorruptionGelEffectUtility.CanReceive(pawn))
                return 0f;

            bool continuing = caller is Hediff_SSCCorruptionGelEffect;
            // 同一 Pawn 可能在通知期间原地换人格。只复查当前资格无法识别已经结束的替换。
            object personality = SSCPersonalityRuntimeUtility.Capture(pawn);
            bool StillCurrent() => pawn.health == health && SSCPersonalityRuntimeUtility.IsCurrent(pawn, personality)
                && SSCCorruptionGelEffectUtility.CanReceive(pawn);

            if (!continuing && batch.hypnosis > 0f)
            {
                SSCHypnosisUtility.TryApplyBatches(pawn, batch.hypnosis, batches);
                if (!StillCurrent()) return 0f;
            }

            // 直接恶堕独立于催眠是否到达上限。多批合并只写入一次，使满值事件只观察到最终值。
            // AddCorruption 只查找已有需求，缺少需求的角色仍可获得催眠。
            if (batch.corruption > 0f && pawn.needs != null)
                CorruptionUtility.AddCorruption(pawn, batch.corruption * batches);

            // 恶堕写入也可能触发身份或人格变化，不把尚未写入的催眠交给新载体。
            return continuing && StillCurrent() && set.hediffs.Contains(caller) ? batch.hypnosis : 0f;
        }
    }
}
