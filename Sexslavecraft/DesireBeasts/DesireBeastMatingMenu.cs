// AI 辅助生成
using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using rjw;
using rjw.Modules.Interactions;
using Verse;
using Verse.AI;

namespace SexSlaveCraft
{
    /// <summary>
    /// 单选未征召欲兽的右键工作。完整枚举只发生在展开子菜单时，点击时只检查选中的定义。
    /// 不使用 RJW 角色级的右键缓存，以免后续命令抢走排队任务的姿势。
    /// </summary>
    internal static class DesireBeastMatingMenu
    {
        // 沿用 RJW 的 RMB_Sex.GetOptions 顺序。两种方向共享同一次准入和路径检查，
        // 无法下令时仅显示一次原因。是否有可用姿势留到玩家展开某个方向后判断。
        internal static IEnumerable<FloatMenuOption> Options(DesireBeastOrders.Selection s, Pawn target)
        {
            if (!DesireBeastMating.CanPair(s, target)) yield break;
            string reason = DesireBeastMating.Blocked(s.Actor, target);
            if (reason != null)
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

        // Reverse 是 RJW 定义的标签，不交换接单者与目标。展开和点击共用判断，
        // 避免菜单打开后定义被移除、换方向或失去 Animal 标签仍能下单。
        private static SexInteraction MatchingPose(InteractionDef def, bool reverse)
        {
            if (def == null) return null;
            var pose = new SexInteraction(def);
            return DesireBeastMating.IsMatingPose(pose) &&
                pose.HasInteractionTag(SexInteractionTag.Reverse) == reverse ? pose : null;
        }

        // 只复核玩家点选的原定义。不能按显示名寻找替代项，也不应再遍历并解析其他姿势。
        internal static SexInteraction CurrentChoice(List<InteractionDef> definitions, InteractionDef choice, bool reverse)
            => choice != null && definitions.Contains(choice) ? MatchingPose(choice, reverse) : null;

        /// <summary>
        /// 一次同步查询只构造一对 RJW 部位列表。FinderCache 会立即收集双方全部部位，
        /// 因此等首个方向相符的定义出现后再创建。菜单按钮不捕获这个查询对象。
        /// 用户点选时用新的查询重读双方身体，任务实际开始时仍由驱动按指定定义评分。
        /// </summary>
        private sealed class PoseQuery
        {
            private readonly SexProps props;
            private SexInteractionFinder.Internal.FinderCache cache;

            internal PoseQuery(Pawn actor, Pawn target) => props = DesireBeastMating.Request(actor, target);

            internal bool HasCombination(SexInteraction pose)
            {
                cache ??= new SexInteractionFinder.Internal.FinderCache(props);
                // 只需知道是否有一组可用部位，不能在 UI 中枚举所有排列或提前锁定某一组。
                return SexInteractionFinder.Internal.ResolveInteraction(pose, props, cache).Any();
            }
        }

        // 先按定义和方向过滤，再查部位。多种组合只占一个选项，不同定义即使同名也各自保留。
        internal static List<InteractionDef> Choices(IEnumerable<InteractionDef> definitions, bool reverse,
            Func<SexInteraction, bool> available)
        {
            var choices = new List<InteractionDef>();
            var seen = new HashSet<InteractionDef>();
            foreach (var def in definitions)
            {
                if (def == null || !seen.Add(def)) continue;
                var pose = MatchingPose(def, reverse);
                if (pose != null && available(pose)) choices.Add(def);
            }
            return choices;
        }

        private static string Label(InteractionDef def)
        {
            var interaction = new SexInteraction(def);
            string text = interaction.Extension.RMBLabel;
            if (text.NullOrEmpty()) text = def.label.NullOrEmpty() ? def.defName : def.label;
            text = text.CapitalizeFirst();
            return RJWSettings.DevMode ? text + " (" + def.defName + ")" : text;
        }

        private static bool Recheck(DesireBeastOrders.Selection s, Pawn target)
        {
            if (!DesireBeastMating.CanPair(s, target)) return false;
            string blocked = DesireBeastMating.Blocked(s.Actor, target);
            if (blocked == null) return true;
            Messages.Message(blocked.Translate(), MessageTypeDefOf.RejectInput, false);
            return false;
        }

        private static void Open(DesireBeastOrders.Selection s, Pawn target, string label, bool reverse)
        {
            if (!Recheck(s, target)) return;
            var choices = Choices(SexUtility.SexInteractions, reverse, new PoseQuery(s.Actor, target).HasCombination);
            if (choices.Count == 0)
            {
                Messages.Message("RJW_RMB_NoValidInteractions".Translate(label), MessageTypeDefOf.RejectInput, false);
                return;
            }
            // 即使只有一种姿势，也等玩家明确点选。关闭菜单不会创建任务或写入 RJW 缓存。
            FloatMenuUtility.MakeMenu(choices, Label, def => () => Submit(s, target, def, reverse));
        }

        private static void Submit(DesireBeastOrders.Selection s, Pawn target, InteractionDef choice, bool reverse)
        {
            // 子菜单点击发生在原右键回调返回之后。沿用最初的改造实例、地图和权限版本，
            // 在自己的命令作用域内重查可达性并让原有 TrackOrder 记录实际接单的任务。
            DesireBeastOrders.DuringCommand(new DesireBeastOrders.Group(s), () =>
            {
                if (!Recheck(s, target)) return;
                var pose = CurrentChoice(SexUtility.SexInteractions, choice, reverse);
                if (pose == null || !new PoseQuery(s.Actor, target).HasCombination(pose))
                {
                    Messages.Message("SSC_DesireBeast_MateChanged".Translate(), MessageTypeDefOf.RejectInput, false);
                    return;
                }
                var job = JobMaker.MakeJob(xxx.animalMate, target);
                DesireBeastMatingJob.BindChoice(job, s.Mark, choice);
                s.Actor.jobs.TryTakeOrderedJob(job, JobTag.Misc);
            });
        }
    }
}
