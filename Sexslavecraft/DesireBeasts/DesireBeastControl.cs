// AI 辅助生成
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using LudeonTK;
using RimWorld;
using Verse;
using Verse.AI;
using static SexSlaveCraft.DesireBeastControlUtility;

namespace SexSlaveCraft
{
    // 非征召时原版转阵营不会触发 Drafted setter。SetFaction 自行清理工作，另使旧菜单失效。
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.SetFaction))]
    internal static class DesireBeastFactionChanged
    {
        private static void Prefix(Pawn __instance, Faction newFaction)
        {
            if (__instance.Faction != newFaction) FindOn(__instance)?.Invalidate();
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.DrawExtraSelectionOverlays))]
    internal static class DesireBeastPath
    {
        // 仅在地图选中时补原版跳过的动物；已被识别为玩家控制单位时沿用游戏绘制，避免双线。
        internal static bool ShouldDraw(Pawn pawn) => pawn.RaceProps.Animal && !pawn.IsPlayerControlled &&
            FindOn(pawn) != null && Available(pawn);

        private static void Postfix(Pawn __instance)
        {
            // 与原版选中小人时的两层绘制一致。原版或 VEF 已经绘制的个体直接跳过。
            if (!ShouldDraw(__instance) || __instance.pather == null) return;
            __instance.pather.curPath?.DrawPath(__instance);
            __instance.jobs?.DrawLinesBetweenTargets();
        }
    }

    /// <summary>
    /// Animal_PreMain 插入点的待命条件。XML 优先级低于 VEF 的能力与战斗分支。
    /// 征召后没有待执行命令时由原版 JobGiver_Orders 待命，解除征召即回到动物自主行为。
    /// </summary>
    public sealed class ThinkNode_ConditionalDesireBeastDrafted : ThinkNode_Conditional
    {
        protected override bool Satisfied(Pawn pawn) => pawn.Drafted &&
            FindOn(pawn) != null && Available(pawn);
    }

    // 在原版 setter 改变任务和队列之前更新代次。对同一状态重复赋值不应使已打开的菜单失效。
    [HarmonyPatch(typeof(Pawn_DraftController), nameof(Pawn_DraftController.Drafted), MethodType.Setter)]
    internal static class DesireBeastDraftChanged
    {
        private static void Prefix(Pawn_DraftController __instance, bool value)
        {
            if (__instance.Drafted != value) FindOn(__instance.pawn)?.Invalidate();
        }
    }

    // 围栏通行有三个入口，包括征召、菜单查询或下单中的临时授权、已接单的持续工作。
    // 这里只放宽符合条件的围栏限制，墙体、门和目标可达性仍由原版路径系统判断。
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.FenceBlocked), MethodType.Getter)]
    internal static class DesireBeastFence
    {
        private static void Postfix(Pawn __instance, ref bool __result)
        {
            if (!__result || __instance.roping?.IsRoped == true) return;
            // 自主活动的普通围栏动物无需在每次寻路查询中遍历健康状态。
            if (!__instance.Drafted && !DesireBeastOrders.CheckingCommand &&
                __instance.CurJob?.playerForced != true) return;
            var mark = FindOn(__instance);
            if (mark != null && (__instance.Drafted || mark.Orders.Contains(__instance.CurJob) ||
                DesireBeastOrders.InCommand(mark)) && Available(__instance)) __result = false;
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.GetGizmos))]
    internal static class DesireBeastDraftGizmo
    {
        // 等其他模组添加完按钮再检查。没有改造的 Pawn 直接返回原枚举，避免为所有单位分配迭代器。
        [HarmonyPriority(Priority.Last)]
        private static IEnumerable<Gizmo> Postfix(IEnumerable<Gizmo> __result, Pawn __instance)
        {
            var mark = FindOn(__instance);
            if (mark == null || !Owned(__instance)) return __result;
            EnsureController(mark);
            return WithDraft(__result, mark);
        }

        /// <summary>先完整转交外部按钮。通过快捷键或教程标签识别已有征召，跨语言也能避免重复切换。</summary>
        private static IEnumerable<Gizmo> WithDraft(IEnumerable<Gizmo> original, Hediff_DesireBeast mark)
        {
            Pawn pawn = mark.pawn;
            bool provided = false;
            foreach (Gizmo gizmo in original)
            {
                if (gizmo is Command c && (c.hotKey == KeyBindingDefOf.Command_ColonistDraft ||
                    c.tutorTag == "Draft" || c.tutorTag == "Undraft")) provided = true;
                yield return gizmo;
            }
            if (provided || pawn.drafter == null || !pawn.drafter.ShowDraftGizmo) yield break;
            // 原版迭代器在第一个按钮之后读取 equipment.Primary。只取征召按钮，避免访问空装备栏。
            var controller = pawn.drafter;
            if (!(DraftGizmos(controller).FirstOrDefault() is Command_Toggle command)) yield break;
            // 保留原按钮的切换行为和音效。点击时重新核对捕获的标记与控制器，但仍允许解除征召。
            var toggle = command.toggleAction;
            command.toggleAction = () =>
            {
                if (FindOn(pawn) == mark && pawn.drafter == controller &&
                    (pawn.Drafted || Available(pawn))) toggle();
            };
            if (!command.Disabled && !pawn.Drafted && !Available(pawn))
                command.Disable("SSC_DesireBeast_Unavailable".Translate());
            yield return command;
            if (!pawn.Drafted || !CanOrder(mark, Find.CurrentMap)) yield break;
            Gizmo attack;
            using (new DesireBeastOrders.Scope(new DesireBeastOrders.Group(new(pawn))))
            {
                // 原版按钮构造时也会检查近战资格。不要把临时权限延长到 yield 之后。
                attack = PawnAttackGizmoUtility.GetMeleeAttackGizmo(pawn);
            }
            if (attack != null) yield return attack;
        }

        // 缓存原版入口的委托；GetGizmos 是绘制热路径，不要逐帧解析反射方法。
        private static readonly System.Func<Pawn_DraftController, IEnumerable<Gizmo>> DraftGizmos =
            AccessTools.MethodDelegate<System.Func<Pawn_DraftController, IEnumerable<Gizmo>>>(
                AccessTools.Method(typeof(Pawn_DraftController), "GetGizmos"));
    }

    // 原版会合并相同的近战按钮且只执行代表按钮。无论代表是谁，都在同一个入口绑定已选欲兽。
    [HarmonyPatch]
    internal static class DesireBeastMeleeGizmo
    {
        // 原版复用无捕获的近战委托。按委托身份辨认入口，避免逐帧为每个按钮重建全组名单。
        private static readonly ConditionalWeakTable<System.Action<LocalTargetInfo>, object> melee = new();
        private static readonly object marker = new();

        [HarmonyPostfix, HarmonyPatch(typeof(PawnAttackGizmoUtility), nameof(PawnAttackGizmoUtility.GetMeleeAttackGizmo))]
        internal static void Register(Gizmo __result)
        {
            if (__result is Command_Target { action: { } action }) melee.GetValue(action, static _ => marker);
        }

        [HarmonyPrefix, HarmonyPatch(typeof(Command_Target), nameof(Command_Target.ProcessInput))]
        private static void OnInput(Command_Target __instance)
        {
            if (Find.UIRoot is UIRoot_Play play && play.mapUI?.selector != null)
                Bind(__instance, play.mapUI.selector.SelectedObjectsListForReading);
        }

        /// <summary>
        /// 仅在玩家点击原版近战命令时捕获本次选择。代表按钮可能来自殖民者，
        /// 所以不能用按钮的创建者推断谁能参与。外部本来可控的成员由原版处理。
        /// </summary>
        internal static void Bind(Command_Target command, List<object> selected)
        {
            if (command.action == null || !melee.TryGetValue(command.action, out _)) return;
            DesireBeastOrders.Group group = null;
            foreach (var obj in selected)
            {
                if (!(obj is Pawn p) || !p.Drafted || !p.RaceProps.Animal || ExternalControl(p)) continue;
                var s = new DesireBeastOrders.Selection(p);
                if (s.Mark == null || !s.Valid) continue;
                if (group == null) group = new DesireBeastOrders.Group(s);
                else group.Add(s);
            }
            if (group != null) Wrap(command, group);
        }

        // 目标确认晚于按钮点击。包装原回调以恢复当时的候选成员，Admit 再逐个校验当前资格。
        private static void Wrap(Command_Target command, DesireBeastOrders.Group group)
        {
            var execute = command.action;
            command.action = target =>
            {
                using (new DesireBeastOrders.Scope(group)) execute(target);
            };
        }

        // 仅影响当前近战回调实际捕获的成员，不在全局放宽 Pawn 的原版控制身份。
        [HarmonyPostfix, HarmonyPatch(typeof(PawnAttackGizmoUtility), "CanOrderPlayerPawn")]
        private static void Admit(Pawn pawn, ref bool __result)
        {
            if (DesireBeastOrders.TryCaptured(pawn, out var s))
                __result = s.WasDrafted && s.Valid;
        }
    }

    /// <summary>开发者测试入口。直接变更选中动物的身体记录，不模拟主人施放、预热或冷却。</summary>
    internal static class DebugActions_DesireBeast
    {
        [DebugAction("SSC", "Desire beast + 欲兽化", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void Add() => ChangeSelected((p, mark) =>
        {
            if (mark != null || !Owned(p)) return false;
            p.health.AddHediff(DesireBeastDefOf.SSC_Hediff_DesireBeast);
            return FindOn(p) != null;
        });

        [DebugAction("SSC", "Desire beast - 移除欲兽化", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void Remove() => ChangeSelected((p, mark) =>
        {
            if (mark == null) return false;
            p.health.RemoveHediff(mark);
            return true;
        });

        // 实机对照幼兽与成年个体时可以多选。只操作已经改造的身体，满级时保持原样。
        [DebugAction("SSC", "Desire beast > 欲兽化推进一阶段", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void NextStage() => ChangeSelected((_, mark) => mark?.DebugAdvanceStage() == true);

        private static void ChangeSelected(System.Func<Pawn, Hediff_DesireBeast, bool> change)
        {
            int count = 0;
            // 健康回调可能改变当前选择，先复制名单。移除时不要求仍属我方，便于清理放生测试。
            foreach (Pawn p in Find.Selector.SelectedPawns.ToArray())
                if (change(p, FindOn(p))) count++;
            Messages.Message("SSC_DesireBeast_Changed".Translate(count), MessageTypeDefOf.NeutralEvent, false);
        }
    }
}
