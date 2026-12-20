// AI 辅助生成
using RimWorld;
using rjw;
using Verse;
using Verse.AI;

namespace SexSlaveCraft
{
    /// <summary>只供右键菜单预览、展开和最终点击使用。派单后的任务生命周期由 RJW 管理。</summary>
    internal static class DesireBeastMating
    {
        internal enum MenuState { Hidden, Disabled, Available }

        /// <summary>
        /// 预览、展开和点击共用同一判定顺序。每次只复用最初的选择快照，不缓存上次结果。
        /// 身份或目标失效时隐藏入口，避免泄露隐藏目标或给旧菜单续权。仍能选中但暂时
        /// 不可执行时返回原因键，由界面决定显示灰色选项还是拒绝消息。
        /// </summary>
        internal static (MenuState State, string ReasonKey) Query(DesireBeastOrders.Selection s, Pawn target)
        {
            if (!CanPair(s, target)) return (MenuState.Hidden, null);
            if (!RJWSettings.RMB_enabled || !xxx.can_do_animalsex(s.Actor, target))
                return (MenuState.Disabled, "SSC_DesireBeast_MateSettings");
            if (!ReadyForManualMating(s.Actor, target))
                return (MenuState.Disabled, "SSC_DesireBeast_MateReady");

            // 对齐 RMB_Menu 的路径预检。旧任务可能仍占用预约，留给 RJW 在切换任务时处理。
            // 外部可征召动物可能没有外层名单，或者显示菜单后名单已经释放。三次检查
            // 都在这里用原选择临时放行围栏，墙、禁行门等仍由原版寻路判断。作用域
            // 随 Query 返回即释放，不能跨 Options 的 yield 延伸到其他动物或菜单。
            using var scope = new DesireBeastOrders.Scope(s);
            if (!s.Actor.CanReach(target, PathEndMode.ClosestTouch, Danger.Deadly))
                return (MenuState.Disabled, "SSC_DesireBeast_MateReach");
            return (MenuState.Available, null);
        }

        // 无论正向还是逆向，只有选中的欲兽接收玩家指令。菜单打开后它可能被放生、
        // 征召、移图或更换改造实例，始终复查当时捕获的指挥权。
        internal static bool CanPair(DesireBeastOrders.Selection s, Pawn target) =>
            !s.WasDrafted && s.Mark != null && s.Valid && s.Mark.IsActiveOn(s.Actor) &&
            ValidTarget(s.Actor, target);

        // 选作目标不会授予玩家指挥权。这里不检查目标归属、敌意、托管、牵引和商队行程，
        // 也不替目标解除状态。正在撤离仍可选择，实际离图后旧菜单须在最终点击时失效。
        // RJW 的 RMB_Menu 排除已征召目标，GettinLoved 接收驱动也会因征召中断。
        // 两个方向共用此判断，提前拦截以免发起方赶到后打断目标工作却无法继续。
        private static bool ValidTarget(Pawn actor, Pawn target) =>
            target != null && target != actor && target.Spawned && !target.Dead && target.Map == actor.Map &&
            target.RaceProps.Animal && target.RaceProps.IsFlesh && !target.Drafted && !target.IsHiddenFromPlayer();

        // can_do_loving 的动物分支会直接读取 PawnData 和年龄跟踪器，缺少依赖时先拒绝。
        // 由 RJW 解释种族年龄配置和没有繁殖阶段的动物，避免额外的 reproductive 判断
        // 覆盖其结果。手动命令不查询 ReadyForLovin，也不改写双方自主行为的 canLovinTick。
        private static bool Eligible(Pawn pawn) => pawn?.jobs != null && pawn.ageTracker != null &&
            pawn.GetRJWPawnData() != null && xxx.can_do_loving(pawn);

        // RMB_Menu.CanControlPawn 还要求自由殖民者及英雄/直接控制权限，动物由 CanPair
        // 校验指挥权。这里只沿用它对受令者当前驱动的限制，逆向菜单也不会交换受令者。
        // 普通互动和赶路中允许改派。目标无需接受玩家指挥，能否接续由 RJW 任务决定。
        internal static bool ReadyForManualMating(Pawn actor, Pawn target) =>
            Eligible(actor) && actor.jobs.curDriver is not JobDriver_SexBaseRecieverRaped && Eligible(target);
    }
}
