// AI 辅助生成
using Verse;
using RimWorld;

namespace SexSlaveCraft
{
    /// <summary>只登记本模块使用的 Def。搬运直接引用原版工作定义，保持物品与尸体的原有筛选。</summary>
    [DefOf]
    public static class DesireBeastDefOf
    {
        public static HediffDef SSC_Hediff_DesireBeast;
        public static AbilityDef SSC_ShapeDesireBeast;
        public static WorkGiverDef HaulGeneral;
        public static WorkGiverDef HaulCorpses;
        static DesireBeastDefOf() => DefOfHelper.EnsureInitializedInCtor(typeof(DesireBeastDefOf));
    }

    // 身体只保存一个改造记录。原版 Pawn 自己保存 drafter 和队列。
    public sealed partial class Hediff_DesireBeast : Hediff
    {
        internal readonly DesireBeastOrderTracker Orders = new();
        internal Pawn_DraftController OwnController;
        // 只供当前会话的菜单比较。即使动物很快重新征召，之前捕获的菜单也必须失效。
        internal int Revision { get; private set; }
        private bool createdDrafter;

        /// <summary>
        /// 保存控制器归属、成长舍入余量和额外任务编号。原版控制器由 Pawn 深存。
        /// 外部模组替换实例后，保存时的引用比较会防止 SSC 在下次加载后误删它。
        /// </summary>
        public override void ExposeData()
        {
            base.ExposeData();
            if (Scribe.mode == LoadSaveMode.Saving)
                createdDrafter = OwnController != null && pawn.drafter == OwnController;
            Scribe_Values.Look(ref createdDrafter, "sscCreatedDrafter");
            Scribe_Values.Look(ref remainder, "sscGrowthRemainder");
            Orders.ExposeData();
            if (Scribe.mode == LoadSaveMode.PostLoadInit && createdDrafter)
                OwnController = pawn.drafter;
        }

        /// <summary>第一阶段即开放指挥。野化时只保留身体标记，重新驯服由维护入口补控制器。</summary>
        public override void PostAdd(DamageInfo? dinfo)
        {
            base.PostAdd(dinfo);
            ClearStageStats();
            DesireBeastControlUtility.EnsureController(this);
        }

        /// <summary>成长消费每段有效健康时间，控制维护只对在场动物按哈希错开执行。</summary>
        public override void TickInterval(int delta)
        {
            base.TickInterval(delta);
            Grow(delta);
            if (pawn.Spawned && pawn.IsHashIntervalTick(60, delta))
                DesireBeastControlUtility.Maintain(this);
        }

        /// <summary>原版切换征召或阵营时会自行处理任务，此处只作废旧权限和本模块的记录。</summary>
        internal void Invalidate()
        {
            Revision++;
            Orders.Clear();
        }

        // 不能先调用 Invalidate 清空任务编号。Release 需要用这些编号识别仍须撤销的工作。
        public override void PostRemoved()
        {
            base.PostRemoved();
            ClearStageStats();
            Revision++;
            DesireBeastControlUtility.Release(this);
        }
    }
}
