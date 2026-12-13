// AI 辅助生成
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace SexSlaveCraft
{
    // 后三种都是停止计时、等待释放的决定。正常完成写入有效项，主动中止只催眠，
    // 归属撤销则连催眠也不能施加。放置失败不改变决定，重试也不重新付费。
    internal enum SSCConversionPhase { Running, Completed, Aborted, Revoked }

    /// <summary>
    /// 一次已付款的疗程。进度只记录通电工作量，断电无需另存状态。
    /// Completed 和 Aborted 都可能因落点受阻而继续留在舱内，不能退回运行态。
    /// </summary>
    internal sealed class SSCConversionPlan : IExposable
    {
        // 存档只记录稳定的项目名、档位和原报价。项目被移除时保留这一行，供结算跳过，
        // 不依赖当前 XML 重新计算已付总价、执行顺序和工时。
        private sealed class SavedItem : IExposable
        {
            private string project;
            private int tier, cost;
            private SSCConversionMeasure measure;
            private float before, after;
            private bool invalidated;

            public SavedItem() { }

            internal SavedItem(SSCConversionPreview item)
            {
                project = item.Selection.Project.defName;
                tier = item.Selection.Tier;
                measure = item.Measure;
                before = item.Before;
                after = item.After;
                cost = item.PnaCost;
            }

            internal SSCConversionPreview Restore()
            {
                // 保留行、档位和费用。已失效的行与已移除的 Def 走同一条跳过路径，
                // 不能因为读档生成了新的访客跟踪器或需求对象就重新获得写入权限。
                var def = invalidated || project.NullOrEmpty()
                    ? null : DefDatabase<SSCConversionProjectDef>.GetNamedSilentFail(project);
                return new SSCConversionPreview(new SSCConversionSelection(def, tier), measure, before, after, cost);
            }

            internal void CheckTracker(SSCConversionSubject original, Pawn pawn)
            {
                if (!original.HasTracker(pawn, measure)) invalidated = true;
            }

            public void ExposeData()
            {
                Scribe_Values.Look(ref project, "project");
                Scribe_Values.Look(ref tier, "tier");
                Scribe_Values.Look(ref measure, "measure");
                Scribe_Values.Look(ref before, "before");
                Scribe_Values.Look(ref after, "after");
                Scribe_Values.Look(ref cost, "cost");
                Scribe_Values.Look(ref invalidated, "invalidated");
            }
        }

        private Pawn subject;
        private List<SavedItem> items;
        private int paid, workTicks, elapsedTicks;
        private SSCConversionPhase phase;
        private bool waitingForSpace;
        // 结算前舱体已解除对本计划的引用。此标记只防本次调用栈内的重复回调，不需要持久化。
        private bool settled;

        internal Pawn Subject => subject;
        internal SSCConversionQuote Quote { get; private set; }
        internal SSCConversionPhase Phase => phase;
        internal bool Running => phase == SSCConversionPhase.Running;
        internal bool WaitingForSpace => waitingForSpace;
        internal int RemainingTicks => workTicks - elapsedTicks;
        internal float Progress => workTicks > 0 ? (float)elapsedTicks / workTicks : 0f;

        public SSCConversionPlan() { }

        internal SSCConversionPlan(Pawn pawn, SSCConversionQuote quote)
        {
            subject = pawn;
            Quote = quote;
            items = quote.Items.Select(item => new SavedItem(item)).ToList();
            paid = quote.PnaCost;
            workTicks = quote.WorkTicks;
        }

        public void ExposeData()
        {
            // 人格 token 与身体、访客、需求对象的引用只能在当前进程比较。存下比较结果，
            // 不能存这些运行期引用。若加载后尚未首次绑定就再保存，直接保留原记录。
            // 保存期间不切换舱体功耗或尝试放人，当前游戏仍由 TickConversion 处理归属变化。
            var savedPhase = phase;
            if (Scribe.mode == LoadSaveMode.Saving && Quote != null)
            {
                if (!Quote.Subject.IsOwner(subject))
                    savedPhase = SSCConversionPhase.Revoked;
                else
                    foreach (var item in items) item.CheckTracker(Quote.Subject, subject);
            }
            Scribe_References.Look(ref subject, "subject");
            Scribe_Collections.Look(ref items, "items", LookMode.Deep);
            Scribe_Values.Look(ref paid, "paid");
            Scribe_Values.Look(ref workTicks, "workTicks");
            Scribe_Values.Look(ref elapsedTicks, "elapsedTicks");
            Scribe_Values.Look(ref savedPhase, "phase");
            if (Scribe.mode == LoadSaveMode.LoadingVars) phase = savedPhase;
            Scribe_Values.Look(ref waitingForSpace, "waitingForSpace");
        }

        // 只在恢复引用后首次使用时重新建立运行期凭据。正常运行期间永不刷新旧 token。
        internal bool Bind(Pawn occupant)
        {
            if (Scribe.mode != LoadSaveMode.Inactive || settled || phase == SSCConversionPhase.Revoked ||
                subject == null || subject != occupant || !SSCCorruptionGelEffectUtility.CanReceive(subject))
                return false;
            if (Quote == null)
            {
                if (items.NullOrEmpty() || items.Any(i => i == null) || workTicks <= 0 ||
                    elapsedTicks < 0 || elapsedTicks > workTicks || paid <= 0) return false;
                Quote = new SSCConversionQuote(new SSCConversionSubject(subject),
                    items.Select(item => item.Restore()).ToList(), paid);
            }
            return Quote.Subject.IsOwner(subject);
        }

        // 只有跨过终点的那一 tick 返回 true。受阻后的重试只尝试放人，不再推进工时。
        internal bool Advance(bool powered, bool finishNow = false)
        {
            if (!Running || (!powered && !finishNow)) return false;
            // 开发命令补齐有效工时，保持完成进度为 100%，与正常走到终点的存档一致。
            elapsedTicks = finishNow ? workTicks : elapsedTicks + 1;
            if (elapsedTicks < workTicks) return false;
            phase = SSCConversionPhase.Completed;
            return true;
        }

        internal void Abort()
        {
            if (Running) phase = SSCConversionPhase.Aborted;
        }

        internal void Revoke() => phase = SSCConversionPhase.Revoked;

        // 自动放人只尝试一次。舱门受阻后由玩家手动重试，即使期间存读档也不重复弹提示。
        internal void MarkBlocked() => waitingForSpace = true;

        /// <summary>
        /// 仅在原角色成功回到地图后调用。健康或恶堕满值回调可能重入，先消耗结算资格，
        /// 再执行项目。中止时即使有效工时为零也施加满催眠。
        /// </summary>
        internal void Settle(Pawn released)
        {
            if (Running || released == null || !released.Spawned || released.Suspended || !Bind(released)) return;
            settled = true;
            if (phase == SSCConversionPhase.Completed)
                SSCConversionUtility.ApplyProjects(released, Quote);
            if (Quote.Subject.IsOwner(released))
                SSCHypnosisUtility.TryApply(released, 1f);
            // 第 5 步在此按原报价和有效进度处理后遗症，第 6 步仅为完成的疗程发送详情信。
        }
    }
}
