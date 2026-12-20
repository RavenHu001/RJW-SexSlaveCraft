// AI 辅助生成
using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace SexSlaveCraft
{
    // 只补原版筛掉的我方欲兽。菜单、优先级、自动执行和多选全部由原版负责。
    // 不改写 CanTakeOrder 或 IsColonistPlayerControlled，也不对动物枚举人类工作提供器。
    [HarmonyPatch(typeof(FloatMenuMakerMap), nameof(FloatMenuMakerMap.GetOptions))]
    internal static class DesireBeastOrders
    {
        /// <summary>
        /// 菜单生成时捕获原地图、征召状态和改造实例。Revision 防止状态离开后又恢复时重放旧授权。
        /// 没有改造记录的原版单位只按自身权限参与，不从混选队伍继承 SSC 控制权。
        /// </summary>
        internal readonly struct Selection
        {
            internal readonly Pawn Actor;
            internal readonly Hediff_DesireBeast Mark;
            private readonly int revision;
            private readonly Map map;
            internal readonly bool WasDrafted;

            internal Selection(Pawn actor) : this(actor, DesireBeastControlUtility.FindOn(actor)) { }

            private Selection(Pawn actor, Hediff_DesireBeast mark)
            {
                Actor = actor;
                Mark = mark;
                revision = Mark?.Revision ?? 0;
                map = actor.Map;
                WasDrafted = actor.Drafted;
            }

            // 仅用于初次收集 SSC 成员。混选中的原版成员仍可使用普通构造器，不能把无标记
            // 的原版授权当成 SSC 授权。此处只查一次健康列表，不缓存到 Pawn 或跨命令共享。
            internal static bool TryCapture(Pawn actor, out Selection selection)
            {
                var mark = DesireBeastControlUtility.OrderableMark(actor, Find.CurrentMap);
                selection = mark == null ? default : new Selection(actor, mark);
                return mark != null;
            }

            // 只用于判断能否复用同一次选择的单人组。即使是同一只动物，切换征召、
            // 换图或更换改造记录后也不能借用外层名单。实际下令仍由 Valid 复核。
            internal bool SameSelection(Selection other) => Actor == other.Actor && Mark == other.Mark &&
                revision == other.revision && map == other.map && WasDrafted == other.WasDrafted;

            // 菜单回调、拖动松开及目标确认只能复查原快照，不能调用 TryCapture 重取权限。
            internal bool Valid => Actor != null && map == Find.CurrentMap && Actor.Drafted == WasDrafted && Actor.Map == map &&
                (Mark != null ? Mark.pawn == Actor && Mark.Revision == revision && DesireBeastControlUtility.CanOrder(Mark, map)
                    : WasDrafted && Actor.CanTakeOrder && FloatMenuMakerMap.ShouldGenerateFloatMenuForPawn(Actor));
        }

        // 单选只保存一个快照。多人命令按 Pawn 查找，避免每个菜单提供器逐人反复扫描名单。
        internal sealed class Group
        {
            private Dictionary<Pawn, Selection> others;
            internal readonly Selection First;
            // 只有整张原版名单都依赖 SSC 时才保存该引用。混选不能套用纯动物名单的快速筛选。
            internal List<Pawn> ExclusiveRoster;
            internal bool Single => others == null;
            internal Group(Selection first) => First = first;
            internal void Add(Selection member)
            {
                if (member.Actor != First.Actor)
                    (others ??= new Dictionary<Pawn, Selection>())[member.Actor] = member;
            }

            internal bool TryGet(Pawn actor, out Selection s)
            {
                if (actor == First.Actor) { s = First; return true; }
                if (others != null) return others.TryGetValue(actor, out s);
                s = default;
                return false;
            }
        }

        // 原版提供器会在不同调用层查询同一份名单。仅在当前线程的菜单构造或提交期间开放，
        // 不跨帧持有全局选择。延迟执行的菜单选项自行捕获 Group，在点击时重新进入作用域。
        [ThreadStatic] private static Group active;
        internal static bool CheckingCommand => active != null;
        internal static bool OnlyBeasts(FloatMenuContext context)
            => active?.ExclusiveRoster != null && active.ExclusiveRoster == context.allSelectedPawns;

        /// <summary>确认名单没有人类及其他可独立下令的单位后，才允许跳过不适用的工作提供器。</summary>
        internal static void NoteRoster(List<Pawn> roster)
        {
            if (active == null) return;
            foreach (var pawn in roster)
                if (!Participates(pawn) || DesireBeastControlUtility.ExternalControl(pawn)) return;
            active.ExclusiveRoster = roster;
        }
        internal static bool Participates(Pawn pawn) => active != null && active.TryGet(pawn, out _);
        internal static bool InCommand(Hediff_DesireBeast mark) => active != null &&
            active.TryGet(mark.pawn, out var s) && s.Mark == mark;

        // 只在提交时复查。保留失效成员的原始快照，用于拦截原版提供器已捕获的旧名单。
        internal static bool TryCaptured(Pawn pawn, out Selection s)
        {
            s = default;
            return active != null && active.TryGet(pawn, out s);
        }

        /// <summary>支持嵌套命令。using 或 Harmony Finalizer 会在异常和提前返回时恢复外层名单。</summary>
        internal readonly struct Scope : IDisposable
        {
            private readonly Group previous;
            internal Scope(Group group) { previous = active; active = group; }
            // 原版单选菜单通常已有名单，预览和提交中的路径复查都可以复用。
            // 外部模组接管菜单或子菜单延迟点击时，只为本次捕获的受令者临时补齐名单。
            internal Scope(Selection selection)
            {
                previous = active;
                if (previous?.Single != true || !previous.First.SameSelection(selection))
                    active = new Group(selection);
            }
            public void Dispose() => active = previous;
        }

        internal static void DuringCommand(Group group, Action action)
        {
            using (new Scope(group)) action();
        }

        // 按对象确认任务已交给原版。菜单预览也用这个判断，避免回收仍在执行或排队的实例。
        internal static bool Accepted(Pawn pawn, Job job) =>
            pawn.CurJob == job || pawn.jobs.jobQueue.Contains(job);

        internal static void TrackOrder(Pawn pawn, Job job)
        {
            if (job == null || !TryCaptured(pawn, out var s) || s.Mark == null) return;
            // 原版可能把重复命令视为成功而没有接单。只记录实际进入工作栏或队列的实例。
            if (Accepted(pawn, job)) s.Mark.Orders.RememberAccepted(pawn, job);
        }

        /// <summary>
        /// 原版 GetOptions 的入口。先保存外层状态，再从本次实际选中名单收集合格动物。
        /// 对纯殖民者菜单不分配 Group，原有的提供器和优先级继续生效。
        /// </summary>
        internal static void Prefix(List<Pawn> selectedPawns, out Group __state)
        {
            __state = active;
            active = null;
            foreach (Pawn pawn in selectedPawns)
            {
                // 所有原版右键都会进入此处。普通殖民者不必取当前地图或构建选择快照。
                if (!pawn.RaceProps.Animal || !Selection.TryCapture(pawn, out var s)) continue;
                // VEF 已允许下令时，只补原版会因缺少操作能力而过滤的救援与俘虏。
                if (DesireBeastControlUtility.ExternalControl(pawn) && (selectedPawns.Count != 1 ||
                    pawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation))) continue;
                if (active == null) active = new Group(s);
                else active.Add(s);
            }
        }

        /// <summary>只包装可执行选项的回调。原版负责禁用原因、默认选项和是否自动执行。</summary>
        internal static void Postfix(List<FloatMenuOption> __result, FloatMenuContext context)
        {
            var team = active;
            if (team == null || context == null || __result == null) return;
            bool single = !context.IsMultiselect;
            bool external = team.Single && DesireBeastControlUtility.ExternalControl(team.First.Actor);
            foreach (var option in __result)
            {
                if (external && option.Priority != MenuOptionPriority.RescueOrCapture) continue;
                var execute = option.action;
                if (execute == null) continue;
                option.action = () =>
                {
                    // 单选旧菜单直接失效。多选由移动、攻击各自的逐人提交入口剔除失效成员。
                    if (!single || team.First.Valid) DuringCommand(team, execute);
                };
            }
        }

        internal static void Finalizer(Group __state) => active = __state;
    }

    // 成功接单后再记录 Job 编号，预览和被拒绝的任务不进入存档。
    [HarmonyPatch(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.TryTakeOrderedJob))]
    internal static class DesireBeastOrderedJob
    {
        private static void Postfix(Pawn ___pawn, Job job, bool __result)
        {
            if (__result) DesireBeastOrders.TrackOrder(___pawn, job);
        }
    }
}
