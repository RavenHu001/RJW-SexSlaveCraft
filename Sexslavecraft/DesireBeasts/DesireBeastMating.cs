// AI 辅助生成
using RimWorld;
using rjw;
using Verse;
using Verse.AI;

namespace SexSlaveCraft
{
    /// <summary>两种目标共用指挥权、RJW 资格与路径检查。派单后由 RJW 执行，普通人形指令另受开场许可保护。</summary>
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
            bool human = target.RaceProps.Humanlike;
            if (!RJWSettings.RMB_enabled || !xxx.can_do_animalsex(s.Actor, target))
                return (MenuState.Disabled, human ? "SSC_DesireBeast_HumanSettings" : "SSC_DesireBeast_MateSettings");
            // 预览时还没有选姿势。只有已接单后中断的情况才由统一守卫提示重新选择。
            if (!ReadyForManualMating(s.Actor, target))
                return (MenuState.Disabled, human ? "SSC_DesireBeast_HumanUnavailable" : "SSC_DesireBeast_MateReady");

            // 玩家已经选定双方，和动物菜单一样不调用自主择偶评分。RMB_Sex 的人际好感、
            // 吸引力门槛不适用于这里。HaveSex 会先写入缓存并中断受令者工作，故在调用前
            // 仍检查 SSC 许可。正逆向只换姿势，受令者和接收者的许可方向保持一致。
            if (human && !SSCRestrictionPolicy.Evaluate(new SSCRestrictionRequest(s.Actor, target,
                    SSCInteractionKind.Consensual, true)).Allowed)
                return (MenuState.Disabled, "SSC_Restrictions_CommandRejected");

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

        // 选作目标不会授予玩家指挥权。动物分支不检查目标归属、敌意、托管、牵引和商队行程，
        // 也不替目标解除状态。正在撤离仍可选择，实际离图后旧菜单须在最终点击时失效。
        // RJW 的 RMB_Menu 排除已征召目标，GettinLoved 接收驱动也会因征召中断。
        // 两个方向共用此判断，提前拦截以免发起方赶到后打断目标工作却无法继续。
        private static bool ValidTarget(Pawn actor, Pawn target) =>
            target != null && target != actor && PresentAndUndrafted(target) && target.Map == actor.Map &&
            target.RaceProps.IsFlesh && !target.IsHiddenFromPlayer() &&
            (target.RaceProps.Animal || HumanPair(actor, target));

        // 在途复查与右键预览共用目标的基本状态。可见性、当前地图和指挥快照只在
        // 菜单中查询，不能因玩家切换视角而中断一条已经出发的指令。
        private static bool PresentAndUndrafted(Pawn target) => target.Spawned && !target.Dead && !target.Drafted;

        // 非敌对访客也可被选作目标。原版个体 HostileTo 会将未参与战斗的我方放牧动物
        // 排除出威胁名单，故另查阵营关系，避免同一访客对不同欲兽的敌对判定随战斗状态变化。
        // 先确保双方 kindDef 存在，再调用原版敌意判断。倒地者留给救援、送床等工作。
        // 菜单和开场前的守卫共用此处。目标的精神状态本身不阻止选择，也不由 SSC 清除。
        // 狂暴等状态若使目标对欲兽产生敌意，仍由 HostileTo 排除。受令欲兽必须始终
        // 通过 DesireBeastControlUtility.Available 的指挥资格检查，精神失控时仍会撤权。
        private static bool HumanPair(Pawn actor, Pawn target) =>
            target.RaceProps.Humanlike && !target.Downed &&
            actor.ageTracker?.Adult == true && target.kindDef != null && actor.kindDef != null &&
            target.ageTracker?.AgeBiologicalYears >= 18 && target.DevelopmentalStage == DevelopmentalStage.Adult &&
            target.GetAgeCategory() == AgeCategory.Adult &&
            target.Faction?.HostileTo(actor.Faction) != true && !target.HostileTo(actor);

        // 只在未开场的 SSC 手动任务上复查指挥资格。维护周期之间也可能被牵引、失控或开始
        // 离图。复用 Available，不能要求玩家仍然选中欲兽、查看同一地图或保持原征召状态。
        internal static string OrderRejection(JobDriver_Mating driver)
        {
            Pawn actor = driver.pawn;
            var orders = DesireBeastControlUtility.FindOn(actor)?.Orders;
            if (orders?.Contains(driver.job) != true) return null;
            // 配种没有移动和近战的外部共享例外，编号命中后直接查当前资格。
            if (!DesireBeastControlUtility.Available(actor)) return "SSC_DesireBeast_Unavailable";

            // 这里只复查目标资格。途中读档、改派等改变原生选择时，由 RJW 自行回退，
            // 实际互动分类仍经过统一许可检查，不因缓存是否存在单独中止或放行。
            Pawn target = driver.Partner;
            if (target?.RaceProps.Humanlike != true) return null;
            if (!PresentAndUndrafted(target) ||
                !HumanPair(actor, target) || !xxx.can_do_animalsex(actor, target) ||
                !ReadyForManualMating(actor, target)) return "SSC_DesireBeast_HumanReady";
            return null;
        }

        // can_do_loving 的动物分支会直接读取 PawnData 和年龄跟踪器，缺少依赖时先拒绝。
        // 由 RJW 解释种族年龄配置和没有繁殖阶段的动物，避免额外的 reproductive 判断
        // 覆盖其结果。手动命令不查询 ReadyForLovin，也不改写双方自主行为的 canLovinTick。
        private static bool Eligible(Pawn pawn) => pawn?.jobs != null && pawn.ageTracker != null &&
            (!pawn.RaceProps.Humanlike || pawn.apparel != null) &&
            pawn.GetRJWPawnData() != null && xxx.can_do_loving(pawn);

        // RMB_Menu.CanControlPawn 还要求自由殖民者及英雄/直接控制权限，动物由 CanPair
        // 校验指挥权。这里只沿用它对受令者当前驱动的限制，逆向菜单也不会交换受令者。
        // JobDriver_Sex 同时覆盖赶路、Quickie 和普通接收，不能据此推断目标不可用。
        //
        // 原版 Awake() 还会读取当前工作驱动的 asleep。人形目标只需具备清醒能力，
        // 正常睡眠不影响菜单、最终提交或在途复查。仍由原版 CanBeAwake 判断意识能力，
        // 倒地检查留在 HumanPair。SSC 不提前唤醒或结束目标工作，抵达后的接收任务和
        // 唤醒由 RJW JobDriver_Mating 处理。此处只放宽人形目标，受令者和动物目标沿用原规则。
        internal static bool ReadyForManualMating(Pawn actor, Pawn target) =>
            Eligible(actor) && actor.jobs.curDriver is not JobDriver_SexBaseRecieverRaped && Eligible(target) &&
            (!target.RaceProps.Humanlike || (target.health.capacities.CanBeAwake &&
                target.jobs.curDriver is not JobDriver_SexBaseRecieverRaped));
    }
}
