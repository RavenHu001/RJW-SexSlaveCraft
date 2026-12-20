// AI 辅助生成
using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace SexSlaveCraft
{
    public sealed partial class Hediff_DesireBeast
    {
        // 这些字段全部可从存档中的严重度、当前身体和 Def 重建。加载后第一次查询时按新配置求值。
        // lastSize 记录成长计时使用的成年保底体型，绝不能拿它作实际战斗体型的缓存键。
        private HediffStage_DesireBeast.Instance combat;
        private float combatSize;
        private bool readingSize;

        internal TrainabilityDef TrainingFloor => (base.CurStage as HediffStage_DesireBeast)?.minTrainability;

        // 直接读取原版按严重度选出的模板，避免年龄推进反查 BodySize 和个体战斗阶段。
        // 不保存倍率，升降档和旧档加载后的下一次年龄更新直接采用当前定义。
        internal float AdultAgingFactor => (base.CurStage as HediffStage_DesireBeast)?.agingRateFactor ?? 1f;

        /// <summary>
        /// 原版属性结算、属性明细和健康提示都读取 CurStage。满级不再推进成长，幼兽长大时仍需更新战斗值。
        /// 外部 BodySize 补丁若反查健康阶段，内层查询只返回未缩放模板，避免递归计算和读到上一档的效果。
        /// </summary>
        public override HediffStage CurStage
        {
            get
            {
                var stage = base.CurStage;
                if (stage is not HediffStage_DesireBeast template || !template.Scales ||
                    readingSize || pawn?.ageTracker == null || !DesireBeastSettings.Valid) return stage;

                float size;
                readingSize = true;
                try { size = pawn.BodySize; }
                finally { readingSize = false; }
                if (!(size > 0f)) size = 1f;
                growth ??= def.GetModExtension<DesireBeastGrowth>();
                var curve = growth.sizeCurve;
                size = Math.Min(size, curve[curve.PointsCount - 1].x);
                if (combat?.Template != template)
                    combat = new HediffStage_DesireBeast.Instance(template);
                else if (size == combatSize)
                    return combat.Stage;

                // 体型持续变化时仍复用同一阶段和五个条目。成长计时和战斗缩放各用自己的体型键。
                combat.Update(curve.Evaluate(size));
                combatSize = size;
                return combat.Stage;
            }
        }

        /// <summary>换档、附着和移除时清理原版可缓存的属性（如舒适温度）。健康系统自行刷新身体能力与流血。</summary>
        private void ClearStageStats()
        {
            if (pawn == null || def == null) return;
            growth ??= def.GetModExtension<DesireBeastGrowth>();
            growth?.ClearStageStats(def, pawn);
        }

        protected override void OnStageIndexChanged(int stageIndex)
        {
            // 降回无战斗加成的首档时也要释放旧实例。原版通知中可能再次查询 CurStage。
            combat = null;
            base.OnStageIndexChanged(stageIndex);
            ClearStageStats();
        }

        // 多阶段 Def 的默认信息页没有当前实例的修正。与悬停提示和战斗共用这一只的阶段。
        public override IEnumerable<StatDrawEntry> SpecialDisplayStats(StatRequest req) =>
            HediffStatsUtility.SpecialDisplayStats(CurStage, this);

        // 保留原版属性说明。进度、阶段已有独立显示，控制权随场景变化，不在身体提示里重复。
        public override string TipStringExtra
        {
            get
            {
                string text = base.TipStringExtra;
                if (CurStage is not HediffStage_DesireBeast stage) return text;
                // 幼兽也可预览该档成年后的倍率。这里只显示欲兽化自身的贡献。
                if (stage.agingRateFactor < 1f && DesireBeastSettings.Valid)
                    text += "\n" + "SSC_DesireBeast_AdultAgingRate".Translate(stage.agingRateFactor.ToStringPercent());
                if (stage.Scales && stage == combat?.Stage)
                    text += "\n" + "SSC_DesireBeast_SizeFactor".Translate(combat.Factor.ToString("0.###"));
                if (stage.minTrainability != null)
                    text += "\n" + "SSC_DesireBeast_TrainingFloor".Translate(stage.minTrainability.LabelCap);
                return text.TrimStart('\n');
            }
        }
    }

    /// <summary>
    /// 原版动物的 BiologicalTicksPerTick 通常为 1。地图计时和离图补算均调用
    /// TickBiologicalAge，由原版负责累积不足一 tick 的余量、存读和生日判定。
    /// 只调整未来年龄增量，不回写年龄、出生日期或同物种共享的 lifeExpectancy。
    /// </summary>
    [HarmonyPatch(typeof(Pawn_AgeTracker), nameof(Pawn_AgeTracker.BiologicalTicksPerTick), MethodType.Getter)]
    internal static class DesireBeastAging
    {
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(Pawn_AgeTracker __instance, Pawn ___pawn, ref float __result)
        {
            // 高频入口先排除非动物和未改造个体。FindOn 核对真实健康列表，避免撤销后残留。
            // 只认正式提交的身体标记，放生、转阵营及失去指挥权都不改变这一资格。
            var mark = DesireBeastControlUtility.FindOn(___pawn);
            if (mark == null || !mark.IsActiveOn(___pawn) || !DesireBeastSettings.Valid) return;

            // 动物的 Adult 按本物种成年年龄判断，与可配种、体型及欲兽化进度相互独立。
            // 乘到已有结果上，保留外部模组的倍率与暂停效果。移除时不补算已减缓的时间。
            if (__instance.Adult) __result *= mark.AdultAgingFactor;
        }
    }
}
