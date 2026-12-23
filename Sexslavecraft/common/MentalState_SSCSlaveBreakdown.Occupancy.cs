// AI 辅助生成：求用和特批共用参与者占用判定，批准和安装中的短期占用仍由本局组件维护。
using RimWorld;
using rjw;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace SexSlaveCraft
{
    public sealed partial class MentalState_SSCSlaveBreakdown
    {
        private enum PartnerOccupancy { Available, Protected, OwnInvitation, OtherEpisode }

        // 只在特批查询时传入本场。求用须让开全部批准，特批则能识别自己的授权和正在收尾的邀约。
        // 不缓存查询结果，寻路、配对、装入等待任务等回调都可能改变对方正在执行的工作。
        private static PartnerOccupancy OccupancyOf(Pawn actor, MentalState_SSCSlaveBreakdown requester = null)
        {
            var runtime = SSCSlaveBreakdownGameComponent.Current;
            if (actor?.jobs == null || runtime == null) return PartnerOccupancy.Protected;
            // 共享冷却只限制求用，仍可接受特批调教。
            if (requester == null && runtime.RecentlyInvited(actor)) return PartnerOccupancy.Protected;
            if (runtime.ClaimedByOther(actor, requester)) return PartnerOccupancy.OtherEpisode;

            Job job = actor.CurJob;
            if (JobDriver_SSCBreakdownInvitedUse.IsInvitedJob(job))
                return requester?.InvitationFor(job)?.Partner == actor
                    ? PartnerOccupancy.OwnInvitation : PartnerOccupancy.OtherEpisode;
            if (IsBreakdownTraining(job))
                return requester != null && requester.trainingJobId == job.loadID && requester.requestTrainer == actor
                    ? PartnerOccupancy.Protected : PartnerOccupancy.OtherEpisode;

            if (actor.jobs.curDriver is JobDriver_Sex or JobDriver_SSCRomanceCommand ||
                typeof(JobDriver_Sex).IsAssignableFrom(job?.def?.driverClass) || SSCDailyTrainingOccupancy.IsBusy(actor))
                return PartnerOccupancy.Protected;
            // 集合和阶段切换期间可能还没有调教 Job，仍需保护绑定仪式的主从双方。
            if (actor.GetLord()?.LordJob is LordJob_Ritual ritual && BindingRitualStateUtility.IsBindingRitual(ritual) &&
                (ritual.PawnWithRole("master") == actor || ritual.PawnWithRole("slave") == actor))
                return PartnerOccupancy.Protected;
            return BindingRitualStateUtility.HasActiveTargetRitual(actor) ? PartnerOccupancy.Protected : PartnerOccupancy.Available;
        }

        // 求用允许接管普通玩家指令。
        private static bool CanTakeInvitation(Pawn actor)
            => OccupancyOf(actor) == PartnerOccupancy.Available;

        // 特批另行保留玩家指令、排队工作和不可随意打断的任务。
        private bool AvailableToTeach(Pawn trainer)
            => trainer?.jobs?.jobQueue.Count == 0 &&
                (trainer.CurJob == null || (!trainer.CurJob.playerForced && trainer.CurJob.def.casualInterruptible)) &&
                OccupancyOf(trainer, this) == PartnerOccupancy.Available;
    }
}
