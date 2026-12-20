// AI 辅助生成
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;

namespace SexSlaveCraft
{
    // 原版攻击提供器先尝试远射，再尝试近战。仅在合法欲兽的命令范围内处理空装备栏和控制权。
    [HarmonyPatch(typeof(FloatMenuUtility))]
    internal static class DesireBeastAttack
    {
        // 普通动物可能没有装备跟踪器。跳过远程尝试后原版仍能选择近战分支。
        [HarmonyPrefix, HarmonyPatch(nameof(FloatMenuUtility.UseRangedAttack))]
        private static bool Ranged(Pawn pawn, ref bool __result)
        {
            if (!DesireBeastOrders.TryCaptured(pawn, out var s) || (pawn.equipment != null && s.Valid)) return true;
            __result = false;
            return false;
        }

        // 不忽略武器、敌对性和路径要求。只对仍然有效的已征召成员放宽玩家控制资格。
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

    // Selector 的多选拖动绕过菜单 action，松开鼠标才提交。只作废失效成员的目的地。
    [HarmonyPatch(typeof(MultiPawnGotoController))]
    internal static class DesireBeastGroupMove
    {
        // 拖动可能持续多帧。按原版控制器弱引用保存捕获名单，取消时立即清除，不能沿用到下一次拖动。
        private static readonly ConditionalWeakTable<MultiPawnGotoController, DesireBeastOrders.Group>
            pending = new();

        [HarmonyPrefix, HarmonyPatch(nameof(MultiPawnGotoController.AddPawn))]
        internal static bool Capture(MultiPawnGotoController __instance, Pawn pawn)
        {
            // 拖动可能从 Selector 直接开始。没有菜单快照时只补需要 SSC 授权的动物。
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
            // 原版按相同下标关联成员与目标格。作废单个目标而不删列表，其他人的队形与顺序保持不变。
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
}
