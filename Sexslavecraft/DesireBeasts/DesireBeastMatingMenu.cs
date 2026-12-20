// AI 辅助生成
using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using rjw;
using rjw.RMB;
using Verse;
using MenuState = SexSlaveCraft.DesireBeastMating.MenuState;

namespace SexSlaveCraft
{
    /// <summary>
    /// SSC 提供欲兽的两个入口和选中个体的指挥权限。子菜单由 RJW 自行生成，
    /// 保留它创建的选项及回调，不按标签重建姿势、不向驱动注入行为参数。
    /// </summary>
    internal static class DesireBeastMatingMenu
    {
        // 沿用 RJW 的 RMB_Sex.GetOptions 顺序。两种方向共享同一次准入和路径检查，
        // 无法下令时仅显示一次原因。是否有可用姿势留到玩家展开某个方向后判断。
        internal static IEnumerable<FloatMenuOption> Options(DesireBeastOrders.Selection s, Pawn target)
        {
            var (state, reason) = DesireBeastMating.Query(s, target);
            if (state == MenuState.Hidden) yield break;
            if (state == MenuState.Disabled)
            {
                string label = "SSC_DesireBeast_Mate".Translate(target.LabelShort);
                yield return new FloatMenuOption(label + " (" + reason.Translate() + ")", null);
                yield break;
            }
            yield return Category(s, target, false);
            yield return Category(s, target, true);
        }

        private static FloatMenuOption Category(DesireBeastOrders.Selection s, Pawn target, bool reverse)
        {
            string key = reverse ? "SSC_DesireBeast_MateReverse" : "SSC_DesireBeast_MateForward";
            string label = key.Translate(target.LabelShort);
            return FloatMenuUtility.DecoratePrioritizedTask(new FloatMenuOption(label, () =>
                Open(s, target, label, reverse), MenuOptionPriority.High), s.Actor, target);
        }

        private static bool Recheck(DesireBeastOrders.Selection s, Pawn target)
        {
            var (state, reason) = DesireBeastMating.Query(s, target);
            if (state == MenuState.Disabled)
                Messages.Message(reason.Translate(), MessageTypeDefOf.RejectInput, false);
            return state == MenuState.Available;
        }

        // GenerateNonSoloSexRoleOptions 是延迟枚举，包含部位解析和评分。只枚举一次，
        // 直接交给 FloatMenu 展示，保留原选项的预约提示、优先级、目标及禁用状态。
        // RJW 对动物目标使用 Bestiality 标签。这里不再叠加 SSC 的 Animal 白名单。
        internal static List<FloatMenuOption> NativeOptions(DesireBeastOrders.Selection s, Pawn target, bool reverse)
        {
            var options = RMB_Menu.GenerateNonSoloSexRoleOptions(s.Actor, target, xxx.animalMate,
                rape: false, reverse: reverse).ToList();
            foreach (var option in options)
            {
                var dispatch = option.action;
                if (dispatch == null) continue;
                option.action = () => Submit(s, target, dispatch);
            }
            return options;
        }

        // 点击子菜单时外层命令作用域已经结束。只给实际点击的选项创建单人组，并在复查
        // 路径前进入通用作用域，保留围栏通行和接单追踪。拒绝、正常返回及原生回调抛错时
        // 都由 Dispose 恢复先前的名单。SSC 不重试派单，也不接管 RJW 的缓存或队列。
        private static void Submit(DesireBeastOrders.Selection s, Pawn target, Action dispatch)
        {
            using var scope = new DesireBeastOrders.Scope(new DesireBeastOrders.Group(s));
            if (Recheck(s, target)) dispatch();
        }

        private static void Open(DesireBeastOrders.Selection s, Pawn target, string label, bool reverse)
        {
            if (!Recheck(s, target)) return;
            var options = NativeOptions(s, target, reverse);
            if (options.Count == 0)
            {
                Messages.Message("RJW_RMB_NoValidInteractions".Translate(label), MessageTypeDefOf.RejectInput, false);
                return;
            }
            Find.WindowStack.Add(new FloatMenu(options));
        }
    }
}
