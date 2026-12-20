// AI 辅助生成
using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using rjw;
using rjw.Modules.Interactions;
using rjw.RMB;
using Verse;
using MenuState = SexSlaveCraft.DesireBeastMating.MenuState;

namespace SexSlaveCraft
{
    /// <summary>
    /// SSC 提供选中欲兽的指挥权限。动物沿用 RJW 完整子菜单，人形适配互动分类。
    /// 两条路径均由 RJW 解析部位、派发任务并消费右键缓存。人形命令额外回收未使用的选择。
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
                string label = target.RaceProps.Humanlike
                    ? "RJW_RMB_Sex".Translate(target) : "SSC_DesireBeast_Mate".Translate(target.LabelShort);
                yield return new FloatMenuOption(label + " (" + reason.Translate() + ")", null);
                yield break;
            }
            yield return Category(s, target, false);
            yield return Category(s, target, true);
        }

        private static FloatMenuOption Category(DesireBeastOrders.Selection s, Pawn target, bool reverse)
        {
            string label = target.RaceProps.Humanlike
                ? (reverse ? "RJW_RMB_Sex_Reverse" : "RJW_RMB_Sex").Translate(target)
                : (reverse ? "SSC_DesireBeast_MateReverse" : "SSC_DesireBeast_MateForward").Translate(target.LabelShort);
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
            var options = (target.RaceProps.Humanlike
                ? HumanOptions(s, target, reverse)
                : RMB_Menu.GenerateNonSoloSexRoleOptions(s.Actor, target, xxx.animalMate,
                    rape: false, reverse: reverse)).ToList();
            foreach (var option in options)
            {
                var dispatch = option.action;
                if (dispatch == null) continue;
                option.action = () => Submit(s, target, dispatch);
            }
            return options;
        }

        // GenerateNonSoloSexRoleOptions 仅按目标是否动物选主标签。人形目标会落入人类之间
        // 的 Consensual 列表，而交换参与者又会给小人派单。这里按 RJW 混合互动分类筛定义，
        // 每个定义只让其原生解析器选一次可用组合。部分扩展会同时标记多种用途，普通菜单
        // 不能把兼有 Rape 或 Necrophilia 的定义传给按标签确定行为性质的 HaveSex。
        private static IEnumerable<FloatMenuOption> HumanOptions(DesireBeastOrders.Selection s, Pawn target, bool reverse)
        {
            // 使用与 FindInteractions 相同的双向物种分类。只在展开时分类一次，再按所选
            // 方向逐定义交给 ResolveInteraction 评分，避免先展开全部部位组合再去重。
            var actor = s.Actor;
            if (SexInteractionFinder.Internal.FindInteractionType(new SexProps(actor, target)) !=
                SexInteractionType.Bestiality) yield break;
            foreach (var def in SexUtility.SexInteractions)
            {
                var interaction = new SexInteraction(def);
                if (interaction.Extension?.tags == null || !interaction.HasInteractionTag(SexInteractionTag.Bestiality) ||
                    interaction.HasInteractionTag(SexInteractionTag.Rape) ||
                    interaction.HasInteractionTag(SexInteractionTag.Necrophilia) ||
                    interaction.HasInteractionTag(SexInteractionTag.Reverse) != reverse ||
                    interaction.Sextype is xxx.rjwSextype.None or xxx.rjwSextype.Masturbation ||
                    interaction.Extension.RMBLabel.NullOrEmpty()) continue;

                var resolved = SexInteractionHelper.ResolveInteraction(new SexProps(actor, target) { interaction = interaction });
                if (resolved == null) continue;
                string label = interaction.Extension.RMBLabel.CapitalizeFirst();
                if (RJWSettings.DevMode) label += $" ( defName: {def.defName} )";
                // 与动物目标一样，点击后直接交给 RJW。原生 HaveSex 管理角色右键缓存和派单，
                // Start 负责消费或重新选择。SSC 只追踪已接单编号，不为姿势创建第二份状态。
                var option = new FloatMenuOption(label,
                    () => RMB_Menu.HaveSex(actor, xxx.animalMate, target, def, resolved), MenuOptionPriority.High);
                yield return FloatMenuUtility.DecoratePrioritizedTask(option, actor, target);
            }
        }

        // 最终点击时作用域还要覆盖 RJW 原生回调，保证实际接单能进入通用追踪。
        // 路径复查复用这份名单。拒绝、正常返回及原生回调抛错时
        // 都由 Dispose 恢复先前的名单。SSC 不重试派单，也不改变队列顺序。
        private static void Submit(DesireBeastOrders.Selection s, Pawn target, Action dispatch)
        {
            using var scope = new DesireBeastOrders.Scope(s);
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
