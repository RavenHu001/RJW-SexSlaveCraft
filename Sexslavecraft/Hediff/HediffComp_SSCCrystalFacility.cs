// AI 辅助生成：结晶设施共用角色的催眠节拍，每种设施以独立的 HediffDef 提供一份剂量。
using System.Collections.Generic;
using Verse;

namespace SexSlaveCraft
{
    /// <summary>
    /// 每类设施在自己的全身 HediffDef 上配置一组剂量。两项均为每批绝对增量，
    /// 1 表示 100 个百分点。某项填 0 可只提供另一项效果。
    /// </summary>
    public sealed class HediffCompProperties_SSCCrystalFacility : HediffCompProperties
    {
        public float hypnosisPerBatch;
        public float corruptionPerBatch;

        public HediffCompProperties_SSCCrystalFacility() => compClass = typeof(HediffComp_SSCCrystalFacility);

        internal bool ValidDose => float.IsFinite(hypnosisPerBatch) && hypnosisPerBatch >= 0f &&
            float.IsFinite(corruptionPerBatch) && corruptionPerBatch >= 0f;

        public override IEnumerable<string> ConfigErrors(HediffDef parentDef)
        {
            foreach (string error in base.ConfigErrors(parentDef)) yield return error;
            if (!ValidDose)
                yield return "Crystal facility doses must be finite and non-negative.";
        }
    }

    /// <summary>
    /// 地图侧负责覆盖和挂卸。结算时只读角色身上的设施标记，不再查询建筑、任务或停留时长。
    /// 各类设施共用角色的催眠节拍，已有催眠优先由衰减组件结算，否则由设施回调发起首次施加。
    /// </summary>
    public sealed class HediffComp_SSCCrystalFacility : HediffComp
    {
        // 记录本实例参与结算的游戏 tick，防止同一轮健康遍历中的后续回调再次发放。
        // 下次结算点仍由角色的哈希间隔决定，挂卸和读档都无需恢复计时。
        private int lastBatchTick = -1;

        // 人格复制、还原和克隆只拿得到 Def。按组件识别可让新增设施自动沿用派生状态的排除规则。
        internal static bool IsEffectDef(HediffDef def) => def?.HasComp(typeof(HediffComp_SSCCrystalFacility)) == true;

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
                if (!dose.ValidDose) continue;
                hypnosis += dose.hypnosisPerBatch;
                corruption += dose.corruptionPerBatch;
            }
            return (hypnosis, corruption);
        }

        public override void CompPostTickInterval(ref float severityAdjustment, int delta)
        {
            Pawn pawn = Pawn;
            // 设施先回调时，已有催眠会接管整批。催眠先回调时，本设施已在 TakeBatch 中登记。
            // 设施自身的 severityAdjustment 保持不变，覆盖结束才由地图侧卸下标记。
            if (!pawn.IsHashIntervalTick(HediffComp_SSCHypnosisDecay.SettlementInterval, delta) ||
                lastBatchTick == Find.TickManager.TicksGame || SSCCorruptionGelEffectUtility.Find(pawn) != null)
                return;

            // HealthTickInterval 在遍历前复制列表，本轮新建的催眠不会在同一批再扣自然衰减。
            SettleBatch(parent);
        }

        /// <summary>一次处理当前角色的所有设施来源。调用方已确认跨过 200 tick 结算点。</summary>
        /// <returns>已有催眠交给原版合并的严重度增量。首次施加已在这里完成，返回 0。</returns>
        internal static float SettleBatch(Hediff caller)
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
                SSCHypnosisUtility.TryApply(pawn, batch.hypnosis);
                if (!StillCurrent()) return 0f;
            }

            // 直接恶堕独立于催眠是否到达上限。统一写入一次，让满值事件只观察到本批最终值。
            // AddCorruption 只查找已有需求，缺少需求的角色仍可获得催眠。
            if (batch.corruption > 0f && pawn.needs != null)
                CorruptionUtility.AddCorruption(pawn, batch.corruption);

            // 恶堕写入也可能触发身份或人格变化，不把尚未写入的催眠交给新载体。
            return continuing && StillCurrent() && set.hediffs.Contains(caller) ? batch.hypnosis : 0f;
        }
    }
}
