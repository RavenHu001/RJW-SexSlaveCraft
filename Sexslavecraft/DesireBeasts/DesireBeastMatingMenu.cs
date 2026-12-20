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

        // Reverse 是 RJW 互动定义的标签。两个入口都由选中的欲兽接单，不能交换发起者与目标。
        private static bool Matches(SexInteraction pose, bool reverse) =>
            DesireBeastMating.IsMatingPose(pose) && pose.HasInteractionTag(SexInteractionTag.Reverse) == reverse;

        // 先按定义和方向过滤，再查部位。多种组合只占一个选项，不同定义即使同名也各自保留。
        internal static List<InteractionDef> Choices(IEnumerable<InteractionDef> definitions, bool reverse,
            Func<SexInteraction, bool> available)
        {
            var choices = new List<InteractionDef>();
            var seen = new HashSet<InteractionDef>();
            foreach (var def in definitions)
            {
                if (def == null || !seen.Add(def)) continue;
                var pose = new SexInteraction(def);
                if (Matches(pose, reverse) && available(pose)) choices.Add(def);
            }
            return choices;
        }

        // 同一子菜单共用一次 RJW 部位查询。只要存在一组有效组合即可显示，实际评分留给任务执行。
        // 这里生成的缓存仅供当次枚举使用，菜单回调只捕获定义和方向。
        private static List<InteractionDef> Available(Pawn actor, Pawn target, bool reverse)
        {
            var props = DesireBeastMating.Request(actor, target);
            var cache = new SexInteractionFinder.Internal.FinderCache(props);
            return Choices(SexUtility.SexInteractions, reverse,
                pose => SexInteractionFinder.Internal.ResolveInteraction(pose, props, cache).Any());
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
            var choices = Available(s.Actor, target, reverse);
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
                if (!StillAvailable(s.Actor, target, choice, reverse))
                {
                    Messages.Message("SSC_DesireBeast_MateChanged".Translate(), MessageTypeDefOf.RejectInput, false);
                    return;
                }
                var job = JobMaker.MakeJob(xxx.animalMate, target);
                DesireBeastMatingJob.BindChoice(job, s.Mark, choice);
                s.Actor.jobs.TryTakeOrderedJob(job, JobTag.Misc);
            });
        }

        // 使用与 RJW FindInteractions 相同的单定义枚举器。只检查第一个有效组合，
        // 无须构造其他姿势的部位排列、计算偏好分数或在菜单关闭后继续保存临时部位。
        private static bool StillAvailable(Pawn actor, Pawn target, InteractionDef choice, bool reverse)
        {
            if (choice == null || !SexUtility.SexInteractions.Contains(choice)) return false;
            var pose = new SexInteraction(choice);
            if (!Matches(pose, reverse)) return false;
            var props = DesireBeastMating.Request(actor, target);
            var cache = new SexInteractionFinder.Internal.FinderCache(props);
            return SexInteractionFinder.Internal.ResolveInteraction(pose, props, cache).Any();
        }
    }
}
