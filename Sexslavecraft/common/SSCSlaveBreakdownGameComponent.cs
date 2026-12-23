// AI 辅助生成：将实际满值的启动移到该 tick 的任务及印记结算之后。
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace SexSlaveCraft
{
    public sealed class SSCSlaveBreakdownGameComponent : GameComponent
    {
        /// <summary>一次实际满值跨越的短期请求，由原需求、健康载体和人格共同持有。</summary>
        internal sealed class FullRequest
        {
            internal readonly Pawn Pawn;
            internal readonly Need_Corruption Need;
            internal readonly int CancellationVersion;
            private readonly CompSexSlaveTraining comp;
            private readonly int pawnRequestVersion;
            private readonly Pawn_HealthTracker health;
            private readonly object token;
            private readonly long expiresAt;
            // 满值增长写入前捕获所属关系。印记分化可以先完成，原待办仍只属于原锁链或当时的无链角色。
            private readonly Hediff_ChainOfSexSlave chain;
            private readonly Pawn owner;

            internal FullRequest(Pawn pawn, Need_Corruption need, CompSexSlaveTraining comp, int cancellationVersion)
            {
                Pawn = pawn;
                Need = need;
                CancellationVersion = cancellationVersion;
                this.comp = comp;
                pawnRequestVersion = comp.SlaveBreakdownRequestVersion;
                health = pawn.health;
                token = SSCPersonalityRuntimeUtility.Capture(pawn);
                chain = SSCBondUtility.GetChain(pawn);
                owner = chain?.LinkedPawn;
                expiresAt = (long)SSCSlaveBreakdown.Now + GenDate.TicksPerHour;
            }

            // 入队必须达到满值。等待期间允许回落到 95%，仍须保有捕获时的身体、人格和绑定。
            // 例如同一次仪式先写入满值、再首次建链时，待办不会转给新的有链分支。
            // 项圈只递增本人的版本。需求写入期间先禁止又允许时，单看当前开关无法识别这次撤销。
            internal bool IsCurrent => pawnRequestVersion == comp.SlaveBreakdownRequestVersion &&
                SSCSlaveBreakdown.Now < expiresAt &&
                Need.CurLevel >= SSCSlaveBreakdown.TriggerLevel && SSCSlaveBreakdown.CanConsider(Pawn, Need) &&
                SSCSlaveBreakdown.MatchesBinding(Pawn, chain, owner) &&
                Pawn.health == health && Pawn.TryGetComp<CompSexSlaveTraining>() == comp &&
                !comp.SlaveBreakdownFullTriggerUsed && SSCPersonalityRuntimeUtility.IsCurrent(Pawn, token);
        }

        // 待办和启动调用栈只存在于本局运行期间。冷却与满值回落状态由 Pawn 自己保存。
        private readonly Dictionary<Pawn, FullRequest> fullRequests = new();
        private readonly List<FullRequest> refresh = new();
        // 原版可能返回 true，但 PostStart 未运行或 SSC 身份和 Hediff 没有安装完成。
        // 只有 PostStart 提交成功才把 Started 写为 true。满值来源另用于更新直发记录。
        // 调用原版启动前一并固定原绑定与本人的许可版本。确认启动后，精神状态自行保存绑定，
        // 不再跟踪许可版本，途中换装或关闭开关不会将正在进行的发作撤回。
        private readonly Dictionary<Pawn, (Hediff_ChainOfSexSlave Chain, Pawn Owner, int RequestVersion,
            bool FromFull, bool Started)> starting = new();
        private int fullRequestCancellationVersion;

        public SSCSlaveBreakdownGameComponent(Game game) { }

        internal static SSCSlaveBreakdownGameComponent Current
            => Verse.Current.Game?.GetComponent<SSCSlaveBreakdownGameComponent>();

        // 批准只随申请人的精神状态保存。此索引在批准和读档时登记，结束时只撤销自己的记录。
        private readonly Dictionary<Pawn, MentalState_SSCSlaveBreakdown> approvals = new();
        private readonly HashSet<Pawn> installingInvitations = new();

        internal bool ClaimedByOther(Pawn trainer, MentalState_SSCSlaveBreakdown requester = null)
        {
            if (installingInvitations.Contains(trainer)) return true;
            if (!approvals.TryGetValue(trainer, out var owner)) return false;
            if (owner == MentalState_SSCSlaveBreakdown.CurrentFor(owner.pawn) && owner.HasApprovedTraining)
                return owner != requester;
            approvals.Remove(trainer);
            return false;
        }

        internal bool TryClaimTrainer(Pawn trainer, MentalState_SSCSlaveBreakdown owner)
        {
            if (trainer == null || ClaimedByOther(trainer, owner)) return false;
            approvals[trainer] = owner;
            return true;
        }

        // 旧存档可能有多个批准。优先保留实际派发的原任务，否则保留先恢复的决定。
        internal void RestoreApproval(Pawn trainer, MentalState_SSCSlaveBreakdown owner, bool ownsCurrentJob)
        {
            // MentalStateHandler 可能稍后才回填状态的 pawn，恢复期间仅比较调教员和保存的任务归属。
            if (ownsCurrentJob || !approvals.ContainsKey(trainer))
                approvals[trainer] = owner;
        }

        internal bool HoldsApproval(Pawn trainer, MentalState_SSCSlaveBreakdown owner)
            => trainer != null && approvals.TryGetValue(trainer, out var current) && current == owner;

        internal void ReleaseApproval(Pawn trainer, MentalState_SSCSlaveBreakdown owner)
        {
            if (HoldsApproval(trainer, owner)) approvals.Remove(trainer);
        }

        // StartJob 会先清旧任务，清理回调可能再次询问行为树。新任务装好后由实际驱动保护。
        internal bool BeginInvitation(Pawn actor) => installingInvitations.Add(actor);
        internal void EndInvitation(Pawn actor) => installingInvitations.Remove(actor);

        // 受邀者未必有训练组件，也可能在发作者退场后仍处于冷却中。
        private Dictionary<Pawn, long> invitedUntil = new();
        private List<Pawn> invitedPawns;
        private List<long> invitedDeadlines;

        internal bool RecentlyInvited(Pawn actor)
            => invitedUntil.TryGetValue(actor, out long until) && SSCSlaveBreakdown.Now < until;

        internal void RecordInvitationEnd(Pawn actor, long until)
        {
            if (!invitedUntil.TryGetValue(actor, out long old) || old < until) invitedUntil[actor] = until;
        }

        public override void ExposeData()
        {
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                int now = SSCSlaveBreakdown.Now;
                foreach (var stale in invitedUntil.Where(p => p.Key.Destroyed || p.Value <= now).Select(p => p.Key).ToArray())
                    invitedUntil.Remove(stale);
            }
            Scribe_Collections.Look(ref invitedUntil, "sscBreakdownInvitedUntil", LookMode.Reference, LookMode.Value,
                ref invitedPawns, ref invitedDeadlines, logNullErrors: false);
            if (Scribe.mode == LoadSaveMode.PostLoadInit) invitedUntil ??= new();
        }

        /// <summary>写入满值前捕获原载体。同步回调可更换人格或健康载体，同场分化则仍可继续原请求。</summary>
        internal FullRequest CaptureFullCrossing(Pawn pawn, Need_Corruption need)
        {
            int version = fullRequestCancellationVersion;
            if (!SSCSlaveBreakdown.CanConsider(pawn, need) || SSCSlaveBreakdown.StateDef == null ||
                starting.ContainsKey(pawn) || HasFullRequest(pawn)) return null;
            var comp = pawn.TryGetComp<CompSexSlaveTraining>();
            // 恢复的人格可真实处于重启线以下，即使恢复过程本身不制造新的满值跨越。
            if (need.CurLevel < SSCSlaveBreakdown.RearmBelowLevel) comp.SlaveBreakdownFullTriggerUsed = false;
            return comp.SlaveBreakdownFullTriggerUsed ? null : new FullRequest(pawn, need, comp, version);
        }

        /// <summary>实际值落地后登记待办，印记分化及任务结算完成后再尝试启动。</summary>
        internal void QueueFullCrossing(FullRequest request)
        {
            if (request.IsCurrent && request.Need.CurLevel == request.Need.MaxLevel && !HasFullRequest(request.Pawn) &&
                request.CancellationVersion == fullRequestCancellationVersion)
                fullRequests[request.Pawn] = request;
        }

        internal bool HasFullRequest(Pawn pawn) => fullRequests.TryGetValue(pawn, out FullRequest request) && request.IsCurrent;

        internal void CancelFullRequest(Pawn pawn, Need_Corruption need = null)
        {
            if (need == null || (fullRequests.TryGetValue(pawn, out FullRequest request) && request.Need == need))
                fullRequests.Remove(pawn);
        }

        internal void CancelAllFullRequests()
        {
            // 需求写入可触发回调。关闭也要撤销已捕获、尚未交还到队列的旧请求。
            fullRequestCancellationVersion++;
            fullRequests.Clear();
        }

        public override void GameComponentTick()
        {
            if (fullRequests.Count == 0 || refresh.Count != 0) return;
            // 启动会触发 StopAll 和信件回调。用快照迭代，且只消费自己看到的那份待办。
            refresh.AddRange(fullRequests.Values);
            try
            {
                foreach (FullRequest request in refresh)
                {
                    Pawn pawn = request.Pawn;
                    if (!IsRegistered(request)) continue;
                    bool canAttempt = request.IsCurrent && !SSCSlaveBreakdown.BlockedByVanilla(pawn);
                    // 先等印记事务完成，包括后续需求刷新中的重试。仍持有原绑定（或仍无链）且合格时，
                    // 同一次满值跨越可以先发分化信，再进入发作。暂时睡眠或其他精神状态也在原期限内等候。
                    if (canAttempt && (SSCFullCorruptionImprint.IsSettling(pawn, request.Need) ||
                        SSCSlaveBreakdown.TemporarilyBlocked(pawn))) continue;
                    try
                    {
                        // 等候条件的查询可能触发同步通知，不能拿已经撤销的快照启动或代替新的待办。
                        if (canAttempt && IsRegistered(request)) TryStart(pawn, fromFull: true);
                    }
                    finally
                    {
                        if (IsRegistered(request)) fullRequests.Remove(pawn);
                    }
                }
            }
            finally { refresh.Clear(); }
        }

        private bool IsRegistered(FullRequest request)
            => fullRequests.TryGetValue(request.Pawn, out FullRequest current) && current == request;

        /// <summary>统一启动入口，供定期检查和有效满值待办调用。</summary>
        /// <param name="fromFull">只在消费满值跨越待办时为 true。定期检查即使当前数值已满也沿用默认值。</param>
        internal bool TryStart(Pawn pawn, bool fromFull = false)
            => StartState(pawn, fromFull, forced: false);

        // 显式测试跳过全局开关、恶堕阈值和冷却。仍遵守项圈许可，使用同一 PostStart，不制造满值跨越。
        internal bool TryStartForDebug(Pawn pawn)
            => Prefs.DevMode && SSCMod.settings?.enableDebugGizmos == true && Scribe.mode == LoadSaveMode.Inactive &&
               SSCSlaveBreakdown.Now >= 0 && SSCSlaveBreakdown.IsEligiblePawn(pawn) &&
               pawn.mindState?.mentalStateHandler != null && pawn.TryGetComp<CompSexSlaveTraining>() != null &&
               !SSCSlaveBreakdown.TemporarilyBlocked(pawn) && !SSCSlaveBreakdown.BlockedByVanilla(pawn) &&
                StartState(pawn, fromFull: false, forced: true);

        private bool StartState(Pawn pawn, bool fromFull, bool forced)
        {
            if (pawn?.TryGetComp<CompSexSlaveTraining>() is not { } comp) return false;
            int requestVersion = comp.SlaveBreakdownRequestVersion;
            MentalStateDef def = SSCSlaveBreakdown.StateDef;
            var chain = SSCBondUtility.GetChain(pawn);
            Pawn owner = chain?.LinkedPawn;
            if (def == null || (!forced && !def.Worker.StateCanOccur(pawn)) ||
                !starting.TryAdd(pawn, (chain, owner, requestVersion, fromFull, false))) return false;
            try
            {
                // 直接向原版状态处理器启动，沿用状态槽、任务中断和开始信。原版低心情抽选有自己的候选入口。
                return pawn.mindState.mentalStateHandler.TryStartMentalState(def, forced: forced) && starting[pawn].Started;
            }
            finally { starting.Remove(pawn); }
        }

        // 原版在安装精神状态与 PostStart 之间会发通知。即使回调结束时许可已重新打开，
        // 被撤销的旧启动仍须退出。外部直接启动没有 SSC 调用记录，仍由 PostStart 检查当前资格。
        internal bool MatchesStartingContext(Pawn pawn, int requestVersion) =>
            !starting.TryGetValue(pawn, out var attempt) ||
            (attempt.RequestVersion == requestVersion && SSCSlaveBreakdown.MatchesBinding(pawn, attempt.Chain, attempt.Owner));

        /// <summary>身份与效果就绪后确认启动，在原版任务中断和发信之前清理本场的满值待办。</summary>
        internal void NotifyStarted(Pawn pawn)
        {
            CancelFullRequest(pawn);
            if (!starting.TryGetValue(pawn, out var attempt)) return;
            attempt.Started = true;
            starting[pawn] = attempt;
            if (attempt.FromFull &&
                pawn.TryGetComp<CompSexSlaveTraining>() is CompSexSlaveTraining comp)
                comp.SlaveBreakdownFullTriggerUsed = true;
        }
    }
}
