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

        // 两个标志只在当前会话使用。直接添加和读档恢复默认已生效，旧档的负荷由
        // SSCPnaGameComponent 在引用恢复后统一协调，不把施放中的状态写入存档。
        private bool pendingApplication;
        private bool retryPnaRefresh;

        /// <summary>
        /// 调用者已从 body 的健康列表取得本实例。只判断身体改造是否正式生效，
        /// 不检查阵营、地图、征召权或器官。遍历健康列表时无需再次调用 FindOn。
        /// 暂停模拟的身体仍有资格，能否接受新剂量由 PNA 输入端决定。
        /// </summary>
        internal bool IsActiveOn(Pawn body) => !pendingApplication && pawn == body &&
            def == DesireBeastDefOf.SSC_Hediff_DesireBeast && body?.RaceProps is { Animal: true, IsFlesh: true };

        // AddHediff 返回前就会调用 PostAdd。即使外部健康补丁主动刷新 PNA，也不能提前清除依赖。
        internal void BeginApplication() => pendingApplication = true;

        /// <summary>
        /// 主人冷却已入账。此步只开放身体资格，不在原版按钮同步前触发可能抛异常的健康通知。
        /// 若原版激活本身被外部回调打断，下一次健康更新仍有一次协调机会。
        /// </summary>
        internal void CommitApplication()
        {
            pendingApplication = false;
            retryPnaRefresh = true;
        }

        /// <summary>只撤销本次实际挂在原目标上的临时记录。按 Def 查找会误删回调换入的正式实例。</summary>
        internal void RollbackIfPending(Pawn target)
        {
            if (pendingApplication && pawn == target && target.health?.hediffSet?.hediffs.Contains(this) == true)
                target.health.RemoveHediff(this);
        }

        /// <summary>
        /// 技能提交和直接添加只处理仍附着的实例。移除时原版已将本实例移出列表，
        /// 必须按其余资格重判负荷。公共入口原位换形，保留剂量和未结算时间，不产生新暴露。
        /// </summary>
        internal void RefreshPna() => RefreshPna(removed: false, retry: false);

        private void RefreshPna(bool removed, bool retry)
        {
            retryPnaRefresh = false;
            if (!IsActiveOn(pawn) || (!removed && !pawn.health.hediffSet.hediffs.Contains(this))) return;
            try
            {
                SSCPnaExposureUtility.RefreshBodyState(pawn, forceRefresh: true);
            }
            catch (System.Exception error) when (retry)
            {
                // 1.7 的 HealthTickInterval 会移除更新中抛异常的 Hediff。重试仍失败时记录完整堆栈，
                // 保留已提交的改造并停止自动重试，等待下次常规 PNA 协调或读档恢复。
                Log.Error($"[SSC] PNA refresh retry failed for desire beast {pawn.thingIDNumber}: {error}");
            }
            catch
            {
                // 首次刷新保留原始异常。移除依赖可能已部分完成，补做时必须重新读取实际身体；
                // 不对已移除的实例安排重试，也不重放原版能力或剂量输入。
                retryPnaRefresh = !removed;
                throw;
            }
        }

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
            // 外部直接添加没有技能提交步骤。技能创建的临时实例在最终复核前跳过协调。
            RefreshPna();
        }

        /// <summary>成长消费每段有效健康时间，控制维护只对在场动物按哈希错开执行。</summary>
        public override void TickInterval(int delta)
        {
            base.TickInterval(delta);
            // 正常路径只读取一个标志。即便没有负荷组件，也能在异常中断后清除遗留依赖。
            if (retryPnaRefresh) RefreshPna(removed: false, retry: true);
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
            RefreshPna(removed: true, retry: false);
        }
    }
}
