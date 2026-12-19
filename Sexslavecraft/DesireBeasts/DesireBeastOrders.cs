// AI 辅助生成
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace SexSlaveCraft
{
    // 只补原版筛掉的我方欲兽。菜单、优先级、自动执行和多选全部由原版负责。
    // 不改写 CanTakeOrder 或 IsColonistPlayerControlled，也不对动物枚举人类工作提供器。
    [HarmonyPatch(typeof(FloatMenuMakerMap), nameof(FloatMenuMakerMap.GetOptions))]
    internal static class DesireBeastOrders
    {
        internal readonly struct Selection
        {
            internal readonly Pawn Actor;
            internal readonly Hediff_DesireBeast Mark;
            private readonly int revision;
            private readonly Map map;
            internal readonly bool WasDrafted;

            internal Selection(Pawn actor)
            {
                Actor = actor;
                Mark = DesireBeastControlUtility.FindOn(actor);
                revision = Mark?.Revision ?? 0;
                map = actor.Map;
                WasDrafted = actor.Drafted;
            }

            internal bool Valid => map == Find.CurrentMap && Actor.Drafted == WasDrafted && Actor.Map == map &&
                (Mark != null ? Mark.Revision == revision && DesireBeastControlUtility.CanOrder(Mark, map)
                    : WasDrafted && Actor.CanTakeOrder && FloatMenuMakerMap.ShouldGenerateFloatMenuForPawn(Actor));
        }

        // 单选只保存一个快照。多人命令按 Pawn 查找，避免每个菜单提供器逐人反复扫描名单。
        internal sealed class Group
        {
            private Dictionary<Pawn, Selection> others;
            internal readonly Selection First;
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

        [ThreadStatic] private static Group active;
        internal static bool CheckingCommand => active != null;
        internal static bool OnlyBeasts(FloatMenuContext context)
            => active?.ExclusiveRoster != null && active.ExclusiveRoster == context.allSelectedPawns;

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

        internal readonly struct Scope : IDisposable
        {
            private readonly Group previous;
            internal Scope(Group group) { previous = active; active = group; }
            public void Dispose() => active = previous;
        }

        internal static void DuringCommand(Group group, Action action)
        {
            using (new Scope(group)) action();
        }

        internal static void TrackOrder(Pawn pawn, Job job)
        {
            if (job == null || !TryCaptured(pawn, out var s) || s.Mark == null) return;
            // 原版可能把重复命令视为成功而没有接单。只记录实际进入工作栏或队列的实例。
            if (pawn.CurJob == job || pawn.jobs.jobQueue.Contains(job)) s.Mark.Orders.Remember(job);
        }

        internal static void Prefix(List<Pawn> selectedPawns, out Group __state)
        {
            __state = active;
            active = null;
            foreach (Pawn pawn in selectedPawns)
            {
                if (!pawn.RaceProps.Animal) continue;
                var s = new Selection(pawn);
                if (s.Mark == null) continue;
                // VEF 已允许下令时，只补原版会因缺少操作能力而过滤的救援与俘虏。
                if (DesireBeastControlUtility.ExternalControl(pawn) && (selectedPawns.Count != 1 ||
                    pawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation))) continue;
                if (!s.Valid) continue;
                if (active == null) active = new Group(s);
                else active.Add(s);
            }
        }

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

    // 只在原版菜单构造期间恢复通过校验的欲兽，保留原版对其他单位的筛选和选择顺序。
    [HarmonyPatch(typeof(FloatMenuContext), MethodType.Constructor,
        new[] { typeof(List<Pawn>), typeof(Vector3), typeof(Map) })]
    internal static class DesireBeastMenuContext
    {
        private static void Prefix(List<Pawn> selectedPawns, out List<Pawn> __state)
            => __state = DesireBeastOrders.CheckingCommand ? new List<Pawn>(selectedPawns) : null;

        [HarmonyPostfix]
        internal static void RestoreParticipants(FloatMenuContext __instance, List<Pawn> __state)
        {
            if (__state == null) return;
            for (int i = __state.Count - 1; i >= 0; --i)
                if (!DesireBeastOrders.Participates(__state[i]) && !__instance.allSelectedPawns.Contains(__state[i]))
                    __state.RemoveAt(i);
            __instance.allSelectedPawns = __state;
            DesireBeastOrders.NoteRoster(__state);
        }
    }

    // 每个提供器只能看到可执行该类命令的成员。非 SSC 成员继续使用提供器自己的资格判断。
    [HarmonyPatch(typeof(FloatMenuContext))]
    internal static class DesireBeastMenuProviders
    {
        private static bool NativeFilter(FloatMenuOptionProvider provider) =>
            provider is FloatMenuOptionProvider_DraftedMove or FloatMenuOptionProvider_DraftedAttack
                or FloatMenuOptionProvider_SSCDesireBeast;

        private static bool BedOrder(FloatMenuOptionProvider provider) =>
            provider is FloatMenuOptionProvider_RescuePawn or FloatMenuOptionProvider_CapturePawn;

        private static bool Eligible(Pawn pawn, FloatMenuContext context, FloatMenuOptionProvider provider)
        {
            if (!DesireBeastOrders.Participates(pawn)) return provider.SelectedPawnValid(pawn, context);
            if (BedOrder(provider)) return true;
            return DesireBeastControlUtility.ExternalControl(pawn) && provider.SelectedPawnValid(pawn, context);
        }

        private static IEnumerable<Pawn> FilterMixed(FloatMenuContext context, FloatMenuOptionProvider provider)
        {
            foreach (Pawn pawn in context.allSelectedPawns)
                if (Eligible(pawn, context, provider)) yield return pawn;
        }

        [HarmonyPrefix, HarmonyPatch(nameof(FloatMenuContext.ValidSelectedPawns), MethodType.Getter)]
        private static bool Valid(FloatMenuContext __instance, ref IEnumerable<Pawn> __result)
        {
            var provider = FloatMenuMakerMap.currentProvider;
            if (!DesireBeastOrders.CheckingCommand || provider == null || NativeFilter(provider)) return true;
            // 纯欲兽队伍只需筛选一次名单。原版仍负责移动、攻击、目标和单选限制。
            if (DesireBeastOrders.OnlyBeasts(__instance))
                __result = BedOrder(provider) ? __instance.allSelectedPawns : Array.Empty<Pawn>();
            else __result = FilterMixed(__instance, provider);
            return false;
        }

        [HarmonyPrefix, HarmonyPatch(nameof(FloatMenuContext.FirstSelectedPawn), MethodType.Getter)]
        private static bool First(FloatMenuContext __instance, ref Pawn __result)
        {
            var provider = FloatMenuMakerMap.currentProvider;
            if (!DesireBeastOrders.CheckingCommand || provider == null || NativeFilter(provider)) return true;
            __result = null;
            foreach (var pawn in __instance.allSelectedPawns)
                if (Eligible(pawn, __instance, provider)) { __result = pawn; break; }
            return false;
        }
    }

    // 原版攻击提供器先尝试远射，再尝试近战。仅在合法欲兽的命令范围内处理空装备栏和控制权。
    [HarmonyPatch(typeof(FloatMenuUtility))]
    internal static class DesireBeastAttack
    {
        [HarmonyPrefix, HarmonyPatch(nameof(FloatMenuUtility.UseRangedAttack))]
        private static bool Ranged(Pawn pawn, ref bool __result)
        {
            if (!DesireBeastOrders.TryCaptured(pawn, out var s) || (pawn.equipment != null && s.Valid)) return true;
            __result = false;
            return false;
        }

        [HarmonyPrefix, HarmonyPatch(nameof(FloatMenuUtility.GetMeleeAttackAction))]
        private static bool Melee(Pawn pawn, ref bool ignoreControlled, ref string failStr, ref Action __result)
        {
            if (!DesireBeastOrders.TryCaptured(pawn, out var s)) return true;
            if (!s.Valid || !s.WasDrafted)
            {
                failStr = null;
                __result = null;
                return false;
            }
            if (!DesireBeastControlUtility.ExternalControl(pawn)) ignoreControlled = true;
            return true;
        }
    }

    [HarmonyPatch(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.TryTakeOrderedJob))]
    internal static class DesireBeastOrderedJob
    {
        private static void Postfix(Pawn ___pawn, Job job, bool __result)
        {
            if (__result) DesireBeastOrders.TrackOrder(___pawn, job);
        }
    }

    // Selector 的多选拖动绕过菜单 action，松开鼠标才提交。只作废失效成员的目的地。
    [HarmonyPatch(typeof(MultiPawnGotoController))]
    internal static class DesireBeastGroupMove
    {
        private static readonly ConditionalWeakTable<MultiPawnGotoController, DesireBeastOrders.Group>
            pending = new();

        [HarmonyPrefix, HarmonyPatch(nameof(MultiPawnGotoController.AddPawn))]
        internal static bool Capture(MultiPawnGotoController __instance, Pawn pawn)
        {
            if (!DesireBeastOrders.TryCaptured(pawn, out var s))
            {
                if (!pawn.RaceProps.Animal || DesireBeastControlUtility.ExternalControl(pawn)) return true;
                s = new DesireBeastOrders.Selection(pawn);
                if (s.Mark == null) return true;
            }
            if (!s.WasDrafted || !s.Valid) return false;
            if (pending.TryGetValue(__instance, out var group)) group.Add(s);
            else pending.Add(__instance, new DesireBeastOrders.Group(s));
            return true;
        }

        [HarmonyPrefix, HarmonyPatch("IssueGotoJobs")]
        private static void Recheck(MultiPawnGotoController __instance, List<Pawn> ___pawns, List<IntVec3> ___dests,
            out DesireBeastOrders.Scope __state)
        {
            pending.TryGetValue(__instance, out var group);
            __state = new DesireBeastOrders.Scope(group);
            if (group == null) return;
            for (int i = 0; i < ___pawns.Count; i++)
                if (group.TryGet(___pawns[i], out var s) && !s.Valid) ___dests[i] = IntVec3.Invalid;
        }

        [HarmonyFinalizer, HarmonyPatch("IssueGotoJobs")]
        private static void Done(DesireBeastOrders.Scope __state) => __state.Dispose();

        [HarmonyPostfix, HarmonyPatch(nameof(MultiPawnGotoController.Deactivate))]
        private static void Clear(MultiPawnGotoController __instance) => pending.Remove(__instance);
    }

    // 动物没有殖民者的工作优先级表。只接入原版搬运扫描器，不向它们开放全部人类工作。
    public sealed class FloatMenuOptionProvider_SSCDesireBeast : FloatMenuOptionProvider
    {
        protected override bool Drafted => false;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;

        public override bool SelectedPawnValid(Pawn pawn, FloatMenuContext context)
            => base.SelectedPawnValid(pawn, context) && DesireBeastControlUtility.FindOn(pawn) is { } mark &&
                DesireBeastControlUtility.CanOrder(mark, context.map);

        protected override FloatMenuOption GetSingleOptionFor(Thing clickedThing, FloatMenuContext context)
        {
            if (clickedThing is Pawn || !clickedThing.def.EverHaulable || !clickedThing.Spawned) return null;
            var s = new DesireBeastOrders.Selection(context.FirstSelectedPawn);
            if (!s.Valid || s.WasDrafted || s.Mark == null) return null;
            var team = new DesireBeastOrders.Group(s);
            var giver = clickedThing is Corpse ? DesireBeastDefOf.HaulCorpses : DesireBeastDefOf.HaulGeneral;
            if (!giver.directOrderable || !(giver.Worker is WorkGiver_Scanner scanner)) return null;
            Job TryHaul()
            {
                if (!s.Valid || !clickedThing.Spawned || clickedThing.Map != context.map ||
                    s.Actor.carryTracker == null || s.Actor.carryTracker.MaxStackSpaceEver(clickedThing.def) <= 0 ||
                    scanner.ShouldSkip(s.Actor, forced: true) ||
                    (!scanner.PotentialWorkThingRequest.Accepts(clickedThing) &&
                     scanner.PotentialWorkThingsGlobal(s.Actor)?.Contains(clickedThing) != true)) return null;
                if (clickedThing.IsForbidden(s.Actor))
                {
                    JobFailReason.Is("CannotPrioritizeForbidden".Translate(clickedThing.Label, clickedThing));
                    return null;
                }
                return scanner.JobOnThing(s.Actor, clickedThing, forced: true);
            }

            JobFailReason.Clear();
            Job preview = null;
            DesireBeastOrders.DuringCommand(team, () => preview = TryHaul());
            if (preview == null)
            {
                if (!JobFailReason.HaveReason) return null;
                var failure = "CannotGenericWork".Translate(giver.verb, clickedThing.Label).CapitalizeFirst();
                return new FloatMenuOption(failure + ": " + JobFailReason.Reason.CapitalizeFirst(), null);
            }
            var label = "PrioritizeGeneric".Translate(scanner.PostProcessedGerund(preview), clickedThing.Label).CapitalizeFirst();
            return FloatMenuUtility.DecoratePrioritizedTask(new FloatMenuOption(label, () =>
                DesireBeastOrders.DuringCommand(team, () =>
                {
                    Job job = TryHaul();
                    if (job == null || job.count <= 0) return;
                    job.workGiverDef = giver;
                    s.Actor.jobs.TryTakeOrderedJobPrioritizedWork(job, scanner, context.ClickedCell);
                })), s.Actor, clickedThing);
        }
    }
}
