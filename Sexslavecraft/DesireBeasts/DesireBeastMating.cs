// AI 辅助生成
using RimWorld;
using rjw;
using rjw.Modules.Interactions;
using Verse;
using Verse.AI;

namespace SexSlaveCraft
{
    /// <summary>手动配种共用的双方资格。菜单检查当前选择，执行时按原任务和原身体复查。</summary>
    internal static class DesireBeastMating
    {
        // 目标无需改造。菜单存活期间可能发生放生、征召、移图或更换改造实例。
        internal static bool CanPair(DesireBeastOrders.Selection s, Pawn target) =>
            !s.WasDrafted && s.Mark != null && s.Valid && s.Mark.IsActiveOn(s.Actor) &&
            ValidTarget(s.Actor, target);

        // 已下达的工作可以在玩家切换地图后继续。执行端核对双方同图，不再要求是当前镜头所在地图。
        private static bool ValidTarget(Pawn actor, Pawn target) =>
            target != null && target != actor && target.Spawned && target.Map == actor.Map &&
            target.RaceProps.Animal && DesireBeastControlUtility.Owned(target) && !target.Drafted &&
            !target.IsHiddenFromPlayer() && !target.HostileTo(actor);

        // 手动命令只检查当前能否参与。RJW 会给双方分别记录 canLovinTick，老年动物的
        // 动态间隔可能长达数日。这里不查询 ReadyForLovin，也不临时清零或回写任一方的时间。
        // 自主选取仍由 RJW 判断，任务完成时也保留其处理已有冷却及生成新冷却的逻辑。
        private static bool Mature(Pawn p) => p.ageTracker?.CurLifeStage?.reproductive == true &&
            p.jobs != null && p.HasComp<CompRJW>();

        private static bool ReadyNow(Pawn p) => Mature(p) && p.jobs.curDriver is not JobDriver_Sex;

        // 预览和点击都检查双方。忽略间隔不能抢占已经进行中的发起方或接收方任务。
        internal static bool ReadyForManualMating(Pawn actor, Pawn target) => ReadyNow(actor) && ReadyNow(target);

        internal static string Blocked(Pawn actor, Pawn target)
        {
            if (!Enabled(actor, target))
                return "SSC_DesireBeast_MateSettings";
            if (!DesireBeastControlUtility.Available(target) || !ReadyForManualMating(actor, target))
                return "SSC_DesireBeast_MateReady";
            return target.IsForbidden(actor) || !actor.CanReserveAndReach(target, PathEndMode.Touch, Danger.Some)
                ? "SSC_DesireBeast_MateReach" : null;
        }

        private static bool Enabled(Pawn actor, Pawn target) =>
            RJWSettings.RMB_enabled && xxx.can_do_animalsex(actor, target);

        // 任务开始后发起方本身就是 JobDriver_Sex，不能照搬菜单的空闲条件。
        // 另一端如果已在互动，只允许由本次发起者建立的接收任务，归属检查交给执行端。
        internal static bool CanContinue(Pawn actor, Pawn target, Hediff_DesireBeast mark) =>
            mark != null && DesireBeastControlUtility.FindOn(actor) == mark && mark.IsActiveOn(actor) &&
            !actor.Drafted && DesireBeastControlUtility.Available(actor) && ValidTarget(actor, target) &&
            DesireBeastControlUtility.Available(target) && Mature(actor) && Mature(target) && Enabled(actor, target);

        // 本机 RJW 的 JobDriver_Mating 继承 JobDriver_Rape。Start 只在未预置 Sexprops 时
        // 按驱动类型传入 isRape。统一菜单、定向检查和实际互动的场景参数，避免选姿势改变分类。
        // 玩家发起按 RJW 右键命令关闭责任标记。保留原生 SelectSextype 对其他字段的默认值。
        internal static SexProps Request(Pawn actor, Pawn target) =>
            new SexProps(actor, target) { isRape = true, canBeGuilty = false };

        // RJW 的动物互动可能同时带其他标签。以 Animal 判断适用范围，不依赖定义的命名或所属模组。
        internal static bool IsMatingPose(SexInteraction interaction) =>
            interaction?.Extension?.tags?.Contains(SexInteractionTag.Animal) == true &&
            interaction.Sextype is not (xxx.rjwSextype.None or xxx.rjwSextype.Masturbation);
    }
}
