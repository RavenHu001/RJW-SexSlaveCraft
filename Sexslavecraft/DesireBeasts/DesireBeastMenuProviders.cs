// AI 辅助生成
using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace SexSlaveCraft
{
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
            // 构造器刚过滤掉不能下令的单位。原选择快照只保留原版通过者和本次补入者，
            // 逆序删除可保持选择顺序，避免改变原版 FirstSelectedPawn 所代表的角色。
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
        // 移动、攻击由原版自行区分征召与多选。SSC 搬运提供器也有独立的 SelectedPawnValid。
        private static bool NativeFilter(FloatMenuOptionProvider provider) =>
            provider is FloatMenuOptionProvider_DraftedMove or FloatMenuOptionProvider_DraftedAttack
                or FloatMenuOptionProvider_SSCDesireBeast;

        // 原版普通救援排除了我方奴隶。送回奴隶床有独立入口，按 IsSlaveOfColony
        // 判定目标，与 SSC 人格身份无关。预览和点击都由原版按 GuestStatus.Slave
        // 查床，最终仍派发 Rescue。这里只补入受令者，保留原版无床提示和送床流程。
        // 三个入口都允许单选下的征召与未征召操作。不要按菜单优先级放行整类命令，
        // 同优先级的 OfferHelp 等还涉及入队等额外行为。
        private static bool BedOrder(FloatMenuOptionProvider provider) =>
            provider is FloatMenuOptionProvider_RescuePawn or FloatMenuOptionProvider_ReturnSlaveToBed
                or FloatMenuOptionProvider_CapturePawn;

        // 救援和俘虏只绕过因动物缺乏操作能力产生的成员过滤；目标、床位和实际任务仍由原版决定。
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

        // 一些原版提供器只取第一个合格成员。这里与 ValidSelectedPawns 保持相同的规则和顺序。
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
}
