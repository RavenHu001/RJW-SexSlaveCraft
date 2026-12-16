// AI 辅助生成
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace SexSlaveCraft
{
    /// <summary>
    /// 角色时间由原版 Building_Enterable 暂停。这里让清醒查询、面部渲染和头像栏
    /// 共用同一个休眠边界，不改变其他容器的行为，也不接管原版休息需求。
    /// </summary>
    internal static class SSCConversionPodSleepUtility
    {
        // 只认直接持有人员的容器。SelectedPawn 在等候和搬运时就可能有值，IsResting 又会
        // 在开工时变成 false。两者都不能覆盖断电、结算结束但暂时无法弹出等情况。
        // 读档时 ThingOwner 直接恢复 holdingOwner，不重放进出通知，首次查询即可得到正确结果。
        internal static bool IsSleeping(Pawn pawn) =>
            pawn?.ParentHolder is Building_SSCConversionPod pod && ReferenceEquals(pawn.holdingOwner, pod.innerContainer);

        internal static void NotifyContainmentChanged(Pawn pawn)
        {
            // 容器暂停了角色的 Tick，不能等待 FA 下一帧主动更新肖像。仅作废交接前的缓存，
            // 不在 ThingOwner 的回调里绘制，避免在地图生成或角色转移过程中提前建立新树。
            // 原版有树时会一并刷新地图图集和全部肖像尺寸。无树时 SetAllGraphicsDirty
            // 跳过整个刷新过程，仍须让头像栏和操作窗口丢弃它们各自缓存的旧表情。
            PawnRenderer renderer = pawn.Drawer.renderer;
            if (renderer.renderTree.Resolved) renderer.SetAllGraphicsDirty();
            else PortraitsCache.SetDirty(pawn);
        }
    }

    [HarmonyPatch(typeof(RestUtility), nameof(RestUtility.Awake), new[] { typeof(Pawn) })]
    internal static class SSCConversionPodAwakePatch
    {
        // 只压下原版的清醒结果，离舱后仍尊重昏迷、麻醉或其他睡眠任务。
        [HarmonyPostfix]
        private static void Postfix(Pawn __0, ref bool __result)
        {
            if (__result && SSCConversionPodSleepUtility.IsSleeping(__0)) __result = false;
        }
    }

    [HarmonyPatch(typeof(ColonistBarColonistDrawer), "DrawIcons")]
    internal static class SSCConversionPodSleepIconPatch
    {
        // 只在应用补丁时检查 IL。运行中直接走原版的图标分支，不用反射读取或重排图标列表。
        private static bool LeadsToSleepIcon(List<CodeInstruction> code, Label sleeping)
        {
            // 目标处依次读取待绘制列表和 Icon_Sleeping。其他补丁若重写了这个分支，
            // 不能只凭一个对 JobDriver.asleep 的读取就假定跳转仍会绘制睡眠图标。
            int target = code.FindIndex(i => i.labels.Contains(sleeping));
            var icon = AccessTools.Field(typeof(ColonistBarColonistDrawer), "Icon_Sleeping");
            return icon != null && target >= 0 && target + 1 < code.Count && code[target + 1].LoadsField(icon);
        }

        internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            var asleep = AccessTools.Field(typeof(JobDriver), nameof(JobDriver.asleep));
            // 1.7 先检查工作驱动的 asleep，再查旅队休息。没有任务的角色直接跳到
            // 旅队检查，所以必须一起移走该入口的标签。跳回原版的睡眠图标分支可以
            // 沿用其布局和翻译，避免叠加闲置图标，保留医疗和精神状态的原有优先级。
            int index = code.FindIndex(i => i.LoadsField(asleep));
            if (index < 0 || index + 2 >= code.Count || code.FindLastIndex(i => i.LoadsField(asleep)) != index
                || (code[index + 1].opcode != OpCodes.Brtrue && code[index + 1].opcode != OpCodes.Brtrue_S)
                || code[index + 1].operand is not Label sleeping || code[index + 2].opcode != OpCodes.Ldarg_2
                || !LeadsToSleepIcon(code, sleeping))
            {
                Log.Warning("[SSC] Colonist bar sleep branch not found. Keeping vanilla icons.");
                return code;
            }
            // DrawIcons(Rect, Pawn) 是实例方法，参数 2 是当前角色。新增分支自行加载并消耗
            // 这个参数，未命中时继续由原来的 ldarg.2 为 GetCaravan 准备参数。
            int start = index + 2;
            code.InsertRange(start, new[]
            {
                new CodeInstruction(OpCodes.Ldarg_2).MoveLabelsFrom(code[start]),
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(SSCConversionPodSleepUtility),
                    nameof(SSCConversionPodSleepUtility.IsSleeping))),
                new CodeInstruction(OpCodes.Brtrue, sleeping)
            });
            return code;
        }
    }
}
