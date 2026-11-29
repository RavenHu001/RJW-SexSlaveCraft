// 任务侧保存凝胶生产认领和共用恶堕账本。
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using rjw;
using Verse;
using Verse.AI;

namespace SexSlaveCraft
{
    /// <summary>原任务的生产认领、配对凭据与待结算账本。</summary>
    public sealed class SSCCorruptionGelSceneSaveState : IExposable
    {
        internal const int CurrentVersion = 3;
        internal int Version = CurrentVersion, PawnId, JobId;
        internal bool Claimed;
        internal Pawn Peer;
        internal int PeerJobId;
        internal SSCCorruptionGainLedger Ledger;
        public void ExposeData()
        {
            Scribe_Values.Look(ref Version, "version", 0, forceSave: true);
            Scribe_Values.Look(ref PawnId, "pawnId", 0);
            Scribe_Values.Look(ref JobId, "jobId", 0);
            Scribe_Values.Look(ref Claimed, "claimed", false);
            Scribe_References.Look(ref Peer, "peer");
            Scribe_Values.Look(ref PeerJobId, "peerJobId");
            Scribe_Deep.Look(ref Ledger, "gainLedger");
        }
    }

    /// <summary>以原 RJW Job 归属场次账本，跨驱动重建保留额度、配对和已结算状态。</summary>
    internal static class SSCCorruptionGelSceneRuntime
    {
        internal sealed class State
        {
            internal Pawn Pawn;
            internal Job Job;
            internal int JobId;
            internal Game Game;
            internal Pawn_HealthTracker Health;
            internal object Personality;
            internal Need_Corruption Need;
            internal SSCCorruptionGelSceneSaveState Saved;
            internal Frame ActiveFrame;
            // Ended 先封闭当前运行时入口。Ledger.Settled 在实际写入前持久化认领。
            internal bool Ended, Tainted, Settling;

            internal bool Matches(JobDriver driver) => Pawn == driver.pawn && Job == driver.job && JobId == driver.job?.loadID;

            // 场中事件和场末写入可以相隔多次回调，原 Pawn 仍在也可能已经换了人格或需求。
            internal bool SamePerson => Current.Game == Game && Pawn?.health == Health &&
                SSCPersonalityRuntimeUtility.IsCurrent(Pawn, Personality) &&
                !SSCPersonalityRuntimeUtility.IsMutating(Pawn);

            internal bool SameRecipient => SamePerson && Pawn?.needs?.TryGetNeed<Need_Corruption>() == Need;
        }

        internal sealed record Ending(State Own, State Peer);

        internal sealed class Frame
        {
            internal State State;
            internal Pawn Pawn;
            internal Job Job;
            internal Pawn_HealthTracker Health;
            internal SexProps Props;
            internal CompSexSlaveTraining Training;
            internal object Personality;
            internal HediffComp_SSCCorruptionGelProduction Producer;
            internal Hediff_SSCCorruptionGelEffect Effect;
            internal SSCCorruptionGainTerms GelTerms;
            internal Need_Corruption Need;
            internal Game Game;
            internal SSCCulturePartnerCorruption.Observation Culture;
            internal State InfestationSource;
            // 嵌套调用各自捕获事件资格。由外层按进入顺序记账，计数时扣掉已由子帧观察的部分。
            internal Frame Parent, RootFrame;
            internal List<Frame> Nested;
            internal long Count, NestedCount;
            internal int Before;
            internal bool Closed, CanBoost, CanConsume, SlaveOrgasm;
        }
        private static readonly ConditionalWeakTable<JobDriver, State> states = new ConditionalWeakTable<JobDriver, State>();
        private static readonly ConditionalWeakTable<Job, State> scenes = new ConditionalWeakTable<Job, State>();

        /// <summary>同时核对当前驱动和 Job，避免旧驱动在同一 Job 替换后提交回调。</summary>
        private static bool IsAttached(JobDriver driver) => driver?.pawn?.jobs != null &&
            driver.job != null && ReferenceEquals(driver.pawn.jobs.curDriver, driver) && ReferenceEquals(driver.pawn.CurJob, driver.job);
        private static bool IsCurrent(JobDriver_Sex driver) => Scribe.mode == LoadSaveMode.Inactive && IsAttached(driver);

        /// <summary>交叉引用恢复后，在原生 SetupToils 前绑定账本，供回调中新建的同 Job 驱动接续。</summary>
        internal static void RestoreJobBinding(JobDriver driver)
        {
            if (Scribe.mode == LoadSaveMode.PostLoadInit && IsAttached(driver)) Bind(driver);
        }

        /// <summary>按当前 Pawn、Job 和 loadID 绑定。缺少新版账本时以空账本开始。</summary>
        private static State Bind(JobDriver driver)
        {
            State state = states.GetOrCreateValue(driver);
            if (state.Job != null && !state.Matches(driver))
            {
                states.Remove(driver);
                state = states.GetOrCreateValue(driver);
            }
            if (scenes.TryGetValue(driver.job, out State bound) && !ReferenceEquals(bound, state))
            {
                // 引擎可回收同一个 Job 对象。只有身份和 loadID 都匹配时才能重用原账本。
                if (!bound.Matches(driver)) scenes.Remove(driver.job);
                else
                {
                    // 同一活动 Job 同时出现两份独立存档状态时，封闭两边的发放入口。
                    if (state.Saved != null) { state.Ended = bound.Ended = true; return state; }
                    states.Remove(driver);
                    states.Add(driver, bound);
                    return bound;
                }
            }
            if (state.Job != null) return state;
            state.Pawn = driver.pawn;
            state.Job = driver.job;
            state.JobId = driver.job.loadID;
            state.Game = Current.Game;
            state.Health = driver.pawn.health;
            state.Personality = SSCPersonalityRuntimeUtility.Capture(driver.pawn);
            state.Need = driver.pawn.needs?.TryGetNeed<Need_Corruption>();
            state.Saved ??= new SSCCorruptionGelSceneSaveState { PawnId = driver.pawn.thingIDNumber, JobId = state.JobId };
            if (state.Saved.Version < 1 || state.Saved.Version > SSCCorruptionGelSceneSaveState.CurrentVersion ||
                state.Saved.PawnId != driver.pawn.thingIDNumber || state.Saved.JobId != state.JobId)
                state.Ended = true;
            else
            {
                state.Saved.Ledger ??= new SSCCorruptionGainLedger();
                state.Ended |= state.Saved.Ledger.Settled;
            }
            scenes.Add(driver.job, state);
            return state;
        }

        /// <summary>由已开始的双人守卫提供原双方任务。每端都能为同一场次发出结束凭据。</summary>
        internal static void Pair(JobDriver first, JobDriver second)
        {
            if (Scribe.mode != LoadSaveMode.Inactive || !IsAttached(first) || !IsAttached(second) || first == second) return;
            State a = Bind(first), b = Bind(second);
            if (a.Ended || b.Ended) return;
            a.Saved.Peer = b.Pawn;
            a.Saved.PeerJobId = b.JobId;
            b.Saved.Peer = a.Pawn;
            b.Saved.PeerJobId = a.JobId;
        }

        /// <summary>捕获本人可能发生的高潮。凝胶生产与恶堕四来源各自检查准入。</summary>
        internal static Frame Begin(JobDriver_Sex driver)
        {
            // RJW的Orgasm每tick被询问，计时未到时原方法立即返回；不要为无事件检查创建场次帧。
            if (!IsCurrent(driver) || driver.Sexprops == null || driver.sex_ticks > driver.orgasmstick) return null;
            State state = Bind(driver);
            if (state.Ended || state.Settling) return null;
            bool root = state.ActiveFrame == null;
            if (root) state.Tainted = false;
            var frame = new Frame { State = state, Pawn = driver.pawn, Job = driver.job, Health = driver.pawn.health,
                Props = driver.Sexprops, Training = driver.pawn.TryGetComp<CompSexSlaveTraining>(),
                Personality = SSCPersonalityRuntimeUtility.Capture(driver.pawn),
                Producer = root ? SSCCorruptionGelProductionUtility.Find(driver.pawn) : null,
                Need = driver.pawn.needs?.TryGetNeed<Need_Corruption>(), Game = Current.Game,
                Before = driver.orgasms, Parent = state.ActiveFrame };
            frame.RootFrame = frame.Parent?.RootFrame ?? frame;
            if (!root) (frame.RootFrame.Nested ??= new List<Frame>()).Add(frame);
            state.ActiveFrame = frame;
            frame.CanBoost = !state.Saved.Claimed && frame.Producer?.CanReceiveSceneBoost == true;
            if (frame.Need != null && state.SamePerson)
            {
                if (state.Need == null && state.Saved.Ledger.Entries == null) state.Need = frame.Need;
                if (state.Need != frame.Need) return frame;
                // 本次事件的档位和药效在原方法前确定。
                frame.Effect = SSCCorruptionGelEffectUtility.Find(driver.pawn);
                if (SSCCorruptionGelEffectUtility.IsActive(frame.Effect))
                {
                    var source = SSCCorruptionGainDefOf.SSC_CorruptionGain_Gel;
                    frame.GelTerms = source?.TermsAt(frame.Effect.CurStageIndex) ?? default;
                    frame.CanConsume = SSCCorruptionGainUtility.HasRoom(state.Saved.Ledger, source, frame.GelTerms);
                }
                frame.Culture = SSCCulturePartnerCorruption.Capture(driver, frame.Need, state.Saved.Ledger);
                frame.SlaveOrgasm = driver is not JobDriver_SelfTraining && HasSlaveStage(frame.Pawn);
                // 恩赐从受益者的高潮入口读取原双人配对，施加者只提供有效能力和对象资格。
                var gift = SSCCorruptionGainDefOf.SSC_CorruptionGain_DesireInfestation;
                if (SSCCorruptionGainUtility.HasRoom(state.Saved.Ledger, gift, gift?.TermsAt(0) ?? default) &&
                    GetPeer(driver, state) is { SamePerson: true } giver &&
                    SSCDesireInfestationUtility.CanAffect(giver.Pawn, frame.Pawn))
                    frame.InfestationSource = giver;
            }
            return frame;
        }

        private static bool HasSlaveStage(Pawn pawn) => SSCIdentityUtility.GetSexSlaveStage(pawn) > 0 &&
            (SSCIdentityUtility.IsSexSlave(pawn) || SSCBondUtility.GetChain(pawn) != null);

        /// <summary>复查同一事件的身体和人格；不在旧请求结算时重新捕获药效、需求或生产owner。</summary>
        private static bool IsCurrent(JobDriver_Sex driver, Frame frame) => !frame.State.Ended && IsCurrent(driver) &&
            ReferenceEquals(Current.Game, frame.Game) &&
            frame.State.Matches(driver) && ReferenceEquals(driver.job, frame.Job) &&
            ReferenceEquals(driver.Sexprops, frame.Props) && ReferenceEquals(frame.Pawn.health, frame.Health) &&
            ReferenceEquals(frame.Pawn.TryGetComp<CompSexSlaveTraining>(), frame.Training) &&
            SSCPersonalityRuntimeUtility.IsCurrent(frame.Pawn, frame.Personality);

        /// <summary>Orgasm 返回后以实际计数判定本人事件。已经确认的记录等场次结束时写入。</summary>
        internal static void End(JobDriver_Sex driver, Frame frame, Exception error)
        {
            if (frame == null || frame.Closed) return;
            EndObserved(driver, frame, error);
        }

        private static void EndObserved(JobDriver_Sex driver, Frame frame, Exception error)
        {
            frame.Closed = true;
            State state = frame.State;
            if (!states.TryGetValue(driver, out State current) || !ReferenceEquals(state, current) ||
                state.ActiveFrame != frame) return;
            if (error != null) state.Tainted = true;
            state.ActiveFrame = frame.Parent;
            long change = frame.Before >= 0 ? Math.Max(0L, (long)driver.orgasms - frame.Before) : 0L;
            // 同一个计数器包含嵌套调用的增量。子帧保留自己的档位快照，父帧仅认自己的次数。
            frame.Count = Math.Max(0L, change - frame.NestedCount);
            if (frame.Parent != null)
            {
                frame.Parent.NestedCount += change;
                return;
            }
            if (state.Tainted || !IsCurrent(driver, frame) || change == 0) return;
            state.Settling = true;
            try
            {
                // 生产有独立的一次性认领。其同步回调之后，再逐帧核对恶堕受益人的实际归属。
                if (frame.CanBoost && !state.Saved.Claimed &&
                    ReferenceEquals(SSCCorruptionGelProductionUtility.Find(frame.Pawn), frame.Producer) && frame.Producer.CanReceiveSceneBoost &&
                    IsCurrent(driver, frame))
                {
                    state.Saved.Claimed = true;
                    frame.Producer.ApplySceneBoost();
                }
                RecordOrgasm(driver, frame);
                if (frame.Nested != null)
                    foreach (Frame nested in frame.Nested) RecordOrgasm(driver, nested);
            }
            finally { state.Settling = false; }
        }

        private static void RecordOrgasm(JobDriver_Sex driver, Frame frame)
        {
            if (frame.Count == 0 || !IsCurrent(driver, frame) || !frame.State.SameRecipient) return;
            // 固定同一高潮的来源顺序。各自只提交资格和事件数，具体裁剪由账本负责。
            var ledger = frame.State.Saved.Ledger;
            if (frame.CanConsume &&
                ReferenceEquals(SSCCorruptionGelEffectUtility.Find(frame.Pawn), frame.Effect) &&
                SSCCorruptionGelEffectUtility.IsActive(frame.Effect))
                SSCCorruptionGainUtility.Record(ledger, SSCCorruptionGainDefOf.SSC_CorruptionGain_Gel, frame.GelTerms, frame.Count);
            SSCCulturePartnerCorruption.Record(frame.Pawn, frame.Culture, ledger, frame.Count);
            if (frame.SlaveOrgasm && HasSlaveStage(frame.Pawn))
            {
                var source = SSCCorruptionGainDefOf.SSC_CorruptionGain_SlaveOrgasm;
                SSCCorruptionGainUtility.Record(ledger, source, source?.TermsAt(0) ?? default, frame.Count);
            }
            if (frame.InfestationSource is { SamePerson: true } giver && GetPeer(driver, frame.State) == giver &&
                SSCDesireInfestationUtility.CanAffect(giver.Pawn, frame.Pawn))
            {
                var source = SSCCorruptionGainDefOf.SSC_CorruptionGain_DesireInfestation;
                SSCCorruptionGainUtility.Record(ledger, source, source?.TermsAt(0) ?? default, frame.Count);
            }
        }

        /// <summary>解绑前固定原参与者；已认领的结束不接受清理回调中的迟到事件。</summary>
        internal static Ending PrepareFinish(JobDriver driver)
        {
            if (Scribe.mode != LoadSaveMode.Inactive || driver is not JobDriver_Sex) return null;
            if (!IsAttached(driver))
            {
                // 被移除的是驱动，并不一定是它原来的 Job。例如原 Job 已经换用新驱动。
                if (!states.TryGetValue(driver, out _)) states.GetOrCreateValue(driver).Ended = true;
                return null;
            }
            State state = Bind(driver);
            if (state.Ended) return null;
            state.Ended = true;
            State peer = GetPeer(driver, state, ending: true);
            if (peer != null) peer.Ended = true;
            return new Ending(state, peer);
        }

        private static State GetPeer(JobDriver driver, State state, bool ending = false)
        {
            var peerDriver = state.Saved.Peer?.jobs?.curDriver;
            if (!IsAttached(peerDriver) || peerDriver.job.loadID != state.Saved.PeerJobId ||
                !PairStillCurrent(driver, peerDriver, ending)) return null;

            var candidate = Bind(peerDriver);
            return !candidate.Ended && candidate.Saved.Peer == state.Pawn && candidate.Saved.PeerJobId == state.JobId
                ? candidate : null;
        }

        private static bool PairStillCurrent(JobDriver first, JobDriver second, bool ending)
        {
            var actor = (first as JobDriver_SexBaseInitiator) ?? second as JobDriver_SexBaseInitiator;
            var receiver = (first as JobDriver_SexBaseReciever) ?? second as JobDriver_SexBaseReciever;
            if (actor == null || receiver == null || actor.Partner != receiver.pawn || receiver.Partner != actor.pawn)
                return false;

            // RJW 的 End 可在 Cleanup 前移除伴侣。空表只足以关闭原双方账本，记新恩赐需要仍在互动。
            return receiver.parteners.Count == 1 && receiver.parteners[0] == actor.pawn ||
                ending && receiver.parteners.Count == 0;
        }

        internal static void Finish(Ending ending)
        {
            if (ending == null) return;
            // 双人同场可能从任何一方结束。各人独立确认原需求和认领，双方的退出回调共用封存结果。
            try { Settle(ending.Own); }
            finally { if (ending.Peer != null) Settle(ending.Peer); }
        }

        private static void Settle(State state) =>
            SSCCorruptionGainUtility.Settle(state.Saved.Ledger, state.SameRecipient ? state.Need : null);

        /// <summary>保存原任务的账本，读档只恢复待结算记录。</summary>
        internal static void Expose(JobDriver driver)
        {
            if (Scribe.mode == LoadSaveMode.LoadingVars) states.Remove(driver);
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                SSCCorruptionGelSceneSaveState saved = null;
                // 同一 Job 的新驱动尚未触发事件时也能保存原账本。活动观察帧只在内存中存在。
                if ((states.TryGetValue(driver, out State state) && state.Matches(driver)) ||
                    (driver.job != null && scenes.TryGetValue(driver.job, out state) && state.Matches(driver)))
                {
                    saved = state.Saved;
                    // 保留已经确认的待结算量。受益人已经更换时保存一份已关闭的账本，阻止读档重新认领。
                    if (saved != null && (state.ActiveFrame != null || state.Settling || state.Ended || !state.SameRecipient))
                        saved = new SSCCorruptionGelSceneSaveState { PawnId = driver.pawn?.thingIDNumber ?? 0, JobId = driver.job?.loadID ?? 0,
                            Claimed = true, Peer = state.SameRecipient ? saved.Peer : null, PeerJobId = saved.PeerJobId,
                            Ledger = state.SameRecipient ? saved.Ledger : new SSCCorruptionGainLedger { Settled = true } };
                }
                Scribe_Deep.Look(ref saved, "sscCorruptionGelScene");
            }
            else if (Scribe.mode != LoadSaveMode.Inactive)
            {
                State state = states.GetOrCreateValue(driver);
                Scribe_Deep.Look(ref state.Saved, "sscCorruptionGelScene");
            }
        }
    }
}
