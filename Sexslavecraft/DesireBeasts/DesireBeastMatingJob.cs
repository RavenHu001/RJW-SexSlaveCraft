// AI 辅助生成
using RimWorld;
using rjw;
using rjw.Modules.Interactions;
using Verse;
using Verse.AI;

namespace SexSlaveCraft
{
    /// <summary>只处理已明确指定姿势的 SSC 任务。原生驱动负责移动、接收、冷却及完成结算。</summary>
    internal static class DesireBeastMatingJob
    {
        internal static void BindChoice(Job job, Hediff_DesireBeast mark, InteractionDef choice)
        {
            // 两个字段都随原版任务存读、复制并在归池时清空。source 标识本次指定姿势的原改造，
            // 即使读档时 InteractionDef 缺失也能拒绝旧请求。自主配种与旧档未指定姿势的任务不经过此处。
            job.source = mark;
            job.interaction = choice;
        }

        /// <summary>
        /// 统一守卫在切换步骤前调用，当前步骤仍是即将离开的步骤。首次进入行走时索引为负，
        /// 抵达后下一步会强制打断目标工作，随后才会进入直接读写 Sexprops 的 Start。
        /// 失败交给统一守卫清理，不能等 Start 返回后再拒绝，届时 RJW 已开始访问接收方。
        /// </summary>
        internal static bool Prepare(JobDriver_Mating driver, Hediff_DesireBeast mark)
        {
            var actor = driver.pawn;
            var target = driver.Partner;
            var job = driver.job;
            var choice = job.interaction;
            if (choice == null || job.source != mark || actor.CurJob != job || job.targetA.Pawn != target ||
                !DesireBeastMating.CanContinue(actor, target, mark)) return false;

            if (target.jobs.curDriver is not JobDriver_Sex)
            {
                // 初次寻路只查双方状态。离开走位步骤时先完整验证指定姿势，再允许 RJW 安装
                // 接收任务。丢弃试算结果，安装接收任务时的健康回调仍可能改变可用部位。
                if (driver.CurToilIndex < 0) return true;
                return Resolve(actor, target, choice) != null;
            }

            // 不得借用其他发起者的接收任务。接收就绪后按当前身体重新评分，
            // 保留 RJW 原生反向定义及部位组合。只有完全验证通过才填入发起驱动。
            if (target.jobs.curDriver is not JobDriver_SexBaseRecieverLoved receiver ||
                receiver.Partner != actor) return false;
            if (driver.Sexprops != null)
                return driver.Sexprops.dictionaryKey == choice && driver.Sexprops.isRape &&
                    !driver.Sexprops.canBeGuilty && RJWSexPropsUtility.TryPrepareResolvedAct(driver.Sexprops, actor, target);

            var props = Resolve(actor, target, choice);
            if (props == null) return false;
            driver.Sexprops = props;
            return true;
        }

        // RJW 按指定定义择优，永不改成随机姿势。读档后同名定义可能已变更标签；
        // 兼容补丁也可能返回另一姿势或他人的部位。统一核对归属并同步接收方所需的反向标记。
        private static SexProps Resolve(Pawn actor, Pawn target, InteractionDef choice)
        {
            var pose = new SexInteraction(choice);
            if (!DesireBeastMating.IsMatingPose(pose)) return null;
            var props = DesireBeastMating.Request(actor, target);
            props.interaction = pose;
            var resolved = SexInteractionHelper.ResolveInteraction(props);
            if (resolved?.Interaction?.Def != choice || props.dictionaryKey != choice) return null;
            props.resolved = resolved;
            return RJWSexPropsUtility.TryPrepareResolvedAct(props, actor, target) ? props : null;
        }
    }
}
