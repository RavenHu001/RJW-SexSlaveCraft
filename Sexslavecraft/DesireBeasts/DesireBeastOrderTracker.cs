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
        // 没有指令的欲兽不分配列表。只存编号，避免保存第二份 Job 或长期持有对象池中的对象。
        private List<int> ids;
        internal void ExposeData() => Scribe_Collections.Look(ref ids, "sscExtraOrders", LookMode.Value);
        internal void Clear()
        {
            ids?.Clear();
        }
        internal bool Contains(Job job) => job != null && ids?.Contains(job.loadID) == true;

        /// <summary>同一任务可能经过嵌套命令入口。编号去重后，同一份预约只需要清理一次。</summary>
        internal void Remember(Job job)
        {
            ids ??= new List<int>(2);
            if (!ids.Contains(job.loadID)) ids.Add(job.loadID);
        }

        // 原版移动、近战可由其他征召来源独立维持。手动工作属于 SSC 的额外授权，需另行撤销。
        private static bool SharedCombat(Job job) => job.def == JobDefOf.Goto || job.def == JobDefOf.AttackMelee;

        /// <summary>原版或其他模组提交的任务没有本模块编号，即使是玩家强制下达也不能据此取消。</summary>
        internal bool Revoked(Pawn pawn, Job job) => Contains(job) &&
            !(SharedCombat(job) && DesireBeastControlUtility.ExternalControl(pawn)) &&
            !DesireBeastControlUtility.Available(pawn);

        /// <summary>周期核对正在执行和排队的原版任务，倒序剔除结束、合并或被替代的编号。</summary>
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

        /// <summary>仍在队列里的工作交给原版 RemoveAll 释放预约，保留其他来源的任务及其顺序。</summary>
        internal void CancelQueued(Pawn pawn)
        {
            if (ids == null || ids.Count == 0) return;
            bool external = DesireBeastControlUtility.ExternalControl(pawn);
            pawn.jobs.jobQueue.RemoveAll(pawn, job =>
                !(external && SharedCombat(job)) && ids.Remove(job.loadID));
        }

        // 先处理后续任务，再结束当前任务，防止 EndCurrentJob 立即选中另一条已撤权命令。
        internal void Cancel(Pawn pawn)
        {
            if (ids == null || ids.Count == 0 || pawn.jobs == null) return;
            CancelQueued(pawn);
            var current = pawn.CurJob;
            if (Contains(current) && !(SharedCombat(current) && DesireBeastControlUtility.ExternalControl(pawn)))
                pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
            Clear();
        }

        /// <summary>仅用于已经出队但未被 StartJob 接收的任务。此时由拦截者负责清预约并归还对象池。</summary>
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
            // 所有 Pawn 都会访问此节点。先排除忽略队列、空队列和非动物，避免常规 AI 查询健康列表。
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
            // 第二次校验只针对强制排队工作。出队前后可能插入牵引等事件，不能依赖较早的检查结果。
            if (!fromQueue || newJob?.playerForced != true || !___pawn.RaceProps.Animal) return true;
            var orders = DesireBeastControlUtility.FindOn(___pawn)?.Orders;
            if (orders?.Revoked(___pawn, newJob) != true) return true;
            orders.Release(___pawn, newJob);
            return false;
        }
    }
}
