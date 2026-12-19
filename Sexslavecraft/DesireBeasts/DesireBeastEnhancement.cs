// AI 辅助生成
using System;
using System.Collections.Generic;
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
                if (CurStage is not HediffStage_DesireBeast stage || (!stage.Scales && stage.minTrainability == null)) return text;
                if (stage.Scales && stage == combat?.Stage)
                    text += "\n" + "SSC_DesireBeast_SizeFactor".Translate(combat.Factor.ToString("0.###"));
                if (stage.minTrainability != null)
                    text += "\n" + "SSC_DesireBeast_TrainingFloor".Translate(stage.minTrainability.LabelCap);
                return text.TrimStart('\n');
            }
        }
    }
}
