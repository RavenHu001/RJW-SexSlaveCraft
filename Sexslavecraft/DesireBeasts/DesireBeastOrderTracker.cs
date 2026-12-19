// AI 辅助生成
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace SexSlaveCraft
{
    // 与原型共用 sscExtraOrders，按原版 Job.loadID 识别本次提交的任务。
    internal sealed class DesireBeastOrderTracker
    {
        private List<int> ids;
        internal void ExposeData() => Scribe_Collections.Look(ref ids, "sscExtraOrders", LookMode.Value);
        internal void Clear() => ids?.Clear();
        internal bool Contains(Job job) => job != null && ids?.Contains(job.loadID) == true;

        internal void Remember(Job job)
        {
            ids ??= new List<int>(2);
            if (!ids.Contains(job.loadID)) ids.Add(job.loadID);
        }

        private static bool SharedCombat(Job job) => job.def == JobDefOf.Goto || job.def == JobDefOf.AttackMelee;

        internal bool Revoked(Pawn pawn, Job job) => Contains(job) &&
            !(SharedCombat(job) && DesireBeastControlUtility.ExternalControl(pawn)) &&
            !DesireBeastControlUtility.Available(pawn);

        internal void Maintain(Pawn pawn)
        {
            if (ids == null || ids.Count == 0) return;
            // 只在周期检查中清除已完成的编号，避免每次 Shift 下单都重新扫描整条队列。
            var queue = pawn.jobs.jobQueue;
            for (int i = ids.Count - 1; i >= 0; --i)
            {
                int id = ids[i];
                if (pawn.CurJob?.loadID == id) continue;
                int j = 0;
                while (j < queue.Count && queue[j].job.loadID != id) ++j;
                if (j == queue.Count) ids.RemoveAt(i);
            }
            if (ids.Count > 0 && !DesireBeastControlUtility.Available(pawn)) Cancel(pawn);
        }

        internal void CancelQueued(Pawn pawn)
        {
            if (ids == null || ids.Count == 0) return;
            bool external = DesireBeastControlUtility.ExternalControl(pawn);
            pawn.jobs.jobQueue.RemoveAll(pawn, job =>
                !(external && SharedCombat(job)) && ids.Remove(job.loadID));
        }

        internal void Cancel(Pawn pawn)
        {
            if (ids == null || ids.Count == 0 || pawn.jobs == null) return;
            CancelQueued(pawn);
            var current = pawn.CurJob;
            if (Contains(current) && !(SharedCombat(current) && DesireBeastControlUtility.ExternalControl(pawn)))
                pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
            Clear();
        }

        internal void Release(Pawn pawn, Job job)
        {
            ids.Remove(job.loadID);
            pawn.ClearReservationsForJob(job);
            JobMaker.ReturnToPool(job);
        }

        internal bool HasOrders => ids?.Count > 0;
    }

    // 原版动物树先出队、后处理牵引。取出前清掉已撤权的 SSC 工作，其余队列仍由原版挑选。
    [HarmonyPatch(typeof(ThinkNode_QueuedJob), nameof(ThinkNode_QueuedJob.TryIssueJobPackage))]
    internal static class DesireBeastQueuedJob
    {
        private static void Prefix(Pawn pawn, JobIssueParams jobParams)
        {
            if (jobParams.ignoreQueue || pawn.jobs.jobQueue.Count == 0 || !pawn.RaceProps.Animal) return;
            var orders = DesireBeastControlUtility.FindOn(pawn)?.Orders;
            if (orders?.HasOrders == true && !DesireBeastControlUtility.Available(pawn))
                orders.CancelQueued(pawn);
        }
    }

    // 防止出队后、正式启动前发生状态变更。此时队列已不再持有该任务。
    [HarmonyPatch(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.StartJob))]
    internal static class DesireBeastJobStart
    {
        private static bool Prefix(Pawn ___pawn, Job newJob, bool fromQueue)
        {
            if (!fromQueue || newJob?.playerForced != true || !___pawn.RaceProps.Animal) return true;
            var orders = DesireBeastControlUtility.FindOn(___pawn)?.Orders;
            if (orders?.Revoked(___pawn, newJob) != true) return true;
            orders.Release(___pawn, newJob);
            return false;
        }
    }
}
