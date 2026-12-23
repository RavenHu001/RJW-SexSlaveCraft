// AI 辅助生成：一场发作持有唯一的信件决定、任务授权和结局。
using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace SexSlaveCraft
{
    public sealed partial class MentalState_SSCSlaveBreakdown
    {
        // Waiting 只持有信件。Approved 已消费决定，等游戏 tick 派发。
        // Dispatched 只授权一个已记录 loadID 的发起 Job，训练预约仍由驱动取得。
        private enum RequestPhase { None, Waiting, Approved, Dispatched }
        // 存档记录本次批准的业务结果。信件占位文字、调教员后来的任职变化均不能重选结果。
        internal enum TrainingDecision { None, FormOwnerless, FormBound, BindOwnerless, AdvanceOwnerless, AdvanceBound }
        // Success 先表示原任务已通过普通收益的完成判定，正式阶段和结果反馈由精神状态退出时提交。
        private enum EpisodeResult { None, Success, Failure }
        // 拒绝与普通失效使用完整间隔。其他发作造成的冲突只等待一轮扫描。
        private const int RequestInterval = 3750;
        private const int TrainerScanInterval = 150;
        private const float RequestRadius = 15f;
        private RequestPhase requestPhase;
        private TrainingDecision approvedDecision;
        private float completedTrainingScore; // 复用原任务的基础分，退出时仅供符合资格的原版转奴使用。
        private EpisodeResult episodeResult;
        private Pawn requestTrainer;
        // 在押状态属于这封信。身份变化后重新申请，旧决定不能改选或沿用。
        private bool requestWasPrisoner;
        private object trainerPersonality; // 仅当前进程有效，用于识别同一身体中的人格替换。
        private int requestId = -1;
        private int trainingJobId = -1;
        private long nextRequestAt;
        private long nextTrainerScanAt;
        // 只记录本场批准是否加过一小时。实际的倒计时由原版组件独立保存。
        private bool trainingExtended;
        private long legacyOriginalDeadline = -1;
        private bool trainingStarted;
        private bool outcomeIssued;

        internal const string TrainingDefName = "SSC_BreakdownTraining";
        /// <summary>JobDef 划定特批路径。实际权限还需向当前发作核对受方、调教员和任务编号。</summary>
        internal static bool IsBreakdownTraining(Job job) => job?.def?.defName == TrainingDefName;

        private int RequestRemainingTicks => RemainingTicks - (trainingExtended ? GenDate.TicksPerHour : 0);
        // 只比较发信时和当前的在押状态。获释后还能否继续发作，仍由 IsEligibleSubject 判定。
        private bool RequestStatusCurrent => pawn != null && pawn.IsPrisonerOfColony == requestWasPrisoner;
        private bool TrainerIdentityCurrent => requestTrainer != null &&
            SSCPersonalityRuntimeUtility.IsCurrent(requestTrainer, trainerPersonality) &&
            !SSCPersonalityRuntimeUtility.IsMutating(requestTrainer);

        private void ExposeTrainingRequest()
        {
            // 精神状态持有批准结果，原版信堆和任务跟踪器各自保存对象。读档按双方引用、信件 ID 和 Job loadID 恢复关联。
            // 缺请求阶段的旧档视为尚未发信。若已有批准但缺结果字段，只有原主继续调教可以从既有绑定推断。
            Scribe_Values.Look(ref requestPhase, "sscBreakdownRequestPhase", RequestPhase.None);
            Scribe_Values.Look(ref approvedDecision, "sscBreakdownTrainingDecision", TrainingDecision.None);
            Scribe_Values.Look(ref completedTrainingScore, "sscBreakdownCompletedTrainingScore", 0f);
            Scribe_Values.Look(ref episodeResult, "sscBreakdownResult", EpisodeResult.None);
            Scribe_References.Look(ref requestTrainer, "sscBreakdownTrainer");
            // 旧版本只有非囚犯能发信，读档时不能用当前在押身份补授权。
            Scribe_Values.Look(ref requestWasPrisoner, "sscBreakdownRequestWasPrisoner", false);
            Scribe_Values.Look(ref requestId, "sscBreakdownRequestId", -1);
            Scribe_Values.Look(ref trainingJobId, "sscBreakdownTrainingJobId", -1);
            Scribe_Values.Look(ref nextRequestAt, "sscBreakdownNextRequestAt", 0L);
            Scribe_Values.Look(ref trainingExtended, "sscBreakdownTrainingExtended", false);
            if (Scribe.mode == LoadSaveMode.LoadingVars)
                Scribe_Values.Look(ref legacyOriginalDeadline, "sscBreakdownOriginalDeadline", -1L);
            Scribe_Values.Look(ref trainingStarted, "sscBreakdownTrainingStarted", false);
            Scribe_Values.Look(ref outcomeIssued, "sscBreakdownOutcomeIssued", false);
            // 交叉引用解析后才能取得当前进程的人格凭据。首次使用时仍须核对原信件或原任务，
            // 有链时还要核对精神状态保存的原链和实际主人。读档本身没有新的批准或派发。
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                trainerPersonality = SSCPersonalityRuntimeUtility.Capture(requestTrainer);
                // 已有绑定的旧批准只有原主继续调教一种结果。无链旧批准交由派发守卫撤销。
                if (boundEpisode && HasApprovedTraining && approvedDecision == TrainingDecision.None)
                    approvedDecision = TrainingDecision.AdvanceBound;
                if (requestTrainer != null && HasApprovedTraining)
                    SSCSlaveBreakdownGameComponent.Current?.RestoreApproval(requestTrainer, this,
                        requestPhase == RequestPhase.Dispatched && requestTrainer.jobs?.curJob?.loadID == trainingJobId);
            }
        }

        // 延长的时间只给已经开场的任务，拒绝在原到期时间后批准或生成另一封请求。
        private bool CanRequestTraining => openingPhase == OpeningPhase.Wander &&
            episodeResult == EpisodeResult.None && CanIssueBehavior && RequestRemainingTicks > 0;

        // 从玩家决定起让出候选槽。等待选择的信件本身不占用发作小人或调教员。
        internal bool HasApprovedTraining => requestPhase is RequestPhase.Approved or RequestPhase.Dispatched;

        /// <summary>从扫描到执行都需要的基础资格。路径距离和可打断的旧工作仅在派发前检查。</summary>
        /// <remarks>绑定主人决定有链场次的调教员范围，现有行为许可与训练身份资格仍在此检查。</remarks>
        private bool TrainerEligible(Pawn trainer)
            => trainer?.Spawned == true && trainer != pawn && trainer.Map == pawn.Map && !trainer.Drafted &&
                !trainer.InMentalState && !trainer.IsFighting() && trainer.Awake() &&
                (!boundEpisode || trainer == BoundOwner) &&
                !SSCPersonalityRuntimeUtility.IsMutating(trainer) &&
                SSCRestrictionTrainingUtility.EvaluateBreakdown(trainer, pawn).Allowed;

        /// <summary>预检同图距离、可达性、预约竞争、训练失败冷却和身体准入。查询期间不占用双方。</summary>
        private bool CanApproach(Pawn trainer)
            => !pawn.Downed && !pawn.Drafted && !pawn.IsFighting() && TrainerEligible(trainer) &&
                trainer.Position.InHorDistOf(pawn.Position, RequestRadius) &&
                !pawn.IsForbidden(trainer) && trainer.CanReach(pawn, PathEndMode.Touch, Danger.Some) &&
                TrainerAssignmentUtility.CanReserveDailyTraining(trainer, pawn) &&
                !SSCDailyTrainingOccupancy.IsBusy(pawn) && !SSCDailyTrainingOccupancy.HasOtherReceiver(pawn, trainer) &&
                !BindingRitualStateUtility.HasActiveTargetRitual(pawn) &&
                !training.IsWaitingAfterFailedValidation &&
                !ProgressionEducationCompatibility.ShouldDeferAutomaticTraining(pawn, false) &&
                Trainjudge.TryCanBeFuckedWithReason(pawn, out _, skipReason: true);

        private bool TrainerInOtherEpisode => OccupancyOf(requestTrainer, this) == PartnerOccupancy.OtherEpisode;

        // 进食、睡觉和既有互动仍可完成。特批只接管本场游荡或空闲受方。
        internal bool CanReceiveBreakdownTraining => !HasBehaviorJob && !pawn.Downed && !pawn.Drafted &&
            !pawn.IsFighting() && pawn.Awake() &&
            (pawn.CurJob == null || pawn.CurJob.jobGiver is JobGiver_SSCSlaveBreakdownWander);

        private ChoiceLetter_SSCBreakdownTraining ActiveLetter
            => Find.LetterStack?.LettersListForReading.OfType<ChoiceLetter_SSCBreakdownTraining>()
                .FirstOrDefault(letter => letter.ID == requestId && letter.Subject == pawn);

        /// <summary>只接受原版信堆仍持有的那封活信。归档、旧对话回调和相同角色后来的申请均独立。</summary>
        /// <remarks>此处核对选择权，与当前能否接受分开。有效的有链请求可在主人暂时不适合接单时等待。</remarks>
        internal bool IsPendingDecision(ChoiceLetter_SSCBreakdownTraining letter)
            => requestPhase == RequestPhase.Waiting && letter != null && requestId == letter.ID &&
                requestTrainer == letter.Trainer && (!boundEpisode || requestTrainer == BoundOwner) &&
                letter.Subject == pawn && RequestStatusCurrent && CanRequestTraining && ActiveLetter == letter;

        /// <summary>界面绘制和实际提交共用一套接受准入，点击时重新查询可达性、预约和调教员占用。</summary>
        internal bool CanApprove(ChoiceLetter_SSCBreakdownTraining letter, TrainingDecision decision)
            => IsPendingDecision(letter) && TrainerIdentityCurrent && CanUseDecision(decision) &&
                (CanWaitForInvitedTrainer() || (CanApproach(requestTrainer) && AvailableToTeach(requestTrainer)));

        /// <summary>按入场阶段及该封信调教员的当前身份提供选项。按钮可用性另由批准条件决定。</summary>
        internal IEnumerable<TrainingDecision> TrainingChoices()
        {
            if (!RequestStatusCurrent) yield break;
            if (boundEpisode) { yield return TrainingDecision.AdvanceBound; yield break; }
            if (!requestWasPrisoner && SSCIdentityUtility.IsMaster(requestTrainer))
                yield return startingOwnerlessStage > 0 ? TrainingDecision.BindOwnerless : TrainingDecision.FormBound;
            yield return startingOwnerlessStage > 0 ? TrainingDecision.AdvanceOwnerless : TrainingDecision.FormOwnerless;
        }

        internal static bool IsBindingDecision(TrainingDecision decision)
            => decision is TrainingDecision.FormBound or TrainingDecision.BindOwnerless;

        // 每个阶段都重新核对当初选定的结果。零阶已成形时撤销首次选项，达到四阶时撤销发作中的绑定选项。
        // 同一记录已被外部推进的成长任务仍可完成普通收益，额外进度由最终结算核对起始阶段。
        private bool CanUseDecision(TrainingDecision decision)
        {
            // 旧对话、已批准的任务和最终结算都要复查。原主推进原链不属于新绑定。
            if (!RequestStatusCurrent || (requestWasPrisoner && IsBindingDecision(decision))) return false;
            // 再绑定冷却沿用统一建绑准入，只限制有主成形和等进度绑定。保持无主仍可照常批准及结算。
            if (boundEpisode) return decision == TrainingDecision.AdvanceBound;
            int stage = Hediff_SSCOwnerlessSlave.GetActiveStage(pawn);
            return decision switch
            {
                TrainingDecision.FormOwnerless => startingOwnerlessStage == 0 && stage == 0,
                TrainingDecision.FormBound => startingOwnerlessStage == 0 && stage == 0 &&
                    SSCBondUtility.CanBindNewWithProgress(requestTrainer, pawn),
                TrainingDecision.BindOwnerless => startingOwnerlessStage > 0 && stage is > 0 and < 4 &&
                    SSCBondUtility.CanBindNewWithProgress(requestTrainer, pawn),
                TrainingDecision.AdvanceOwnerless => startingOwnerlessStage > 0 && stage > 0,
                _ => false
            };
        }

        // 如果调教员也是本场邀约的对象，可以先批准。邀约收尾后的完整可达性和预约检查仍在派发前执行。
        private bool CanWaitForInvitedTrainer() => invitation?.Partner == requestTrainer &&
            TrainerEligible(requestTrainer) && requestTrainer.Position.InHorDistOf(pawn.Position, RequestRadius) &&
            OccupancyOf(requestTrainer, this) == PartnerOccupancy.OwnInvitation;

        internal void Decide(ChoiceLetter_SSCBreakdownTraining letter, TrainingDecision decision)
        {
            if (!IsPendingDecision(letter)) return;
            if (decision == TrainingDecision.None)
            {
                CancelTrainingRequest();
                return;
            }
            if (!CanUseDecision(decision)) return;
            if (!CanApprove(letter, decision))
            {
                // 主人暂时不可用时，已打开的旧对话也不能消费仍然有效的原请求。
                // 另一场特批或求用暂时占用时也保留无链信件，其余无链失效仍按原规则撤销。
                if (!boundEpisode && IsPendingDecision(letter) &&
                    OccupancyOf(requestTrainer, this) is not (PartnerOccupancy.OtherEpisode or PartnerOccupancy.OwnInvitation))
                    CancelTrainingRequest();
                return;
            }
            if (!IsPendingDecision(letter) || !TrainerIdentityCurrent || !CanUseDecision(decision) ||
                SSCSlaveBreakdownGameComponent.Current?.TryClaimTrainer(requestTrainer, this) != true) return;
            // 先消费这次按钮权限。关闭信件会触发原版回调，重复点击也不会启动第二个 Job。
            // 等下一个状态 tick 再派发，允许在游戏暂停时稳妥保存已批准的决定。
            approvedDecision = decision;
            requestPhase = RequestPhase.Approved;
            try { Find.LetterStack.RemoveLetter(letter); }
            finally
            {
                // 信件回调可能同步取消批准。只在该状态仍处于获批阶段时抢占准备中的邀约。
                if (requestPhase == RequestPhase.Approved) CancelUnstartedInvitation();
            }
        }

        private void TickTrainingRequest(int now, int delta)
        {
            // 极少数存档落在认领完成与恢复之间。读档后走统一结束入口，避免重派或重新发奖。
            if (episodeResult != EpisodeResult.None) { EndCurrentState(); return; }
            // 已认领的普通收益由退出流程保留，最终提交还需要原决定。这里只撤销尚未完成的请求。
            if (requestPhase != RequestPhase.None && !RequestStatusCurrent)
            {
                CancelTrainingRequest();
                return;
            }
            if (requestPhase == RequestPhase.Dispatched)
            {
                // 当前驱动不再属于批准时，撤销原任务。原期限内仍可游荡并在冷却后重提。
                if (!OwnsTrainingJob(requestTrainer, requestTrainer?.CurJob) ||
                    requestTrainer.jobs.curDriver is not JobDriver_Training)
                    CancelTrainingRequest(retrySoon: TrainerInOtherEpisode);
                else ExtendStartedTraining();
                return;
            }

            if (!CanRequestTraining) return;
            if (requestPhase == RequestPhase.Waiting)
            {
                // 有链请求随同一个主人保留到期限。征召、离图、距离或忙碌只影响 CanApprove，
                // 旧人格或旧绑定则使信件失效。批准一旦提交，下一段逻辑仍按现有规则处理派发失败。
                if (ActiveLetter == null || !TrainerIdentityCurrent ||
                    (boundEpisode ? requestTrainer != BoundOwner : !TrainerEligible(requestTrainer)))
                    CancelTrainingRequest();
                // 仅距离不再合格时区分原因。被另一场带走也撤回旧信，短暂等待后可另找调教员。
                else if (!boundEpisode && !requestTrainer.Position.InHorDistOf(pawn.Position, RequestRadius))
                    CancelTrainingRequest(retrySoon: TrainerInOtherEpisode);
                return;
            }
            if (requestPhase == RequestPhase.Approved)
            {
                // 读档时旧版本的重复批准不能在原调教员空闲后重新生效。
                if (SSCSlaveBreakdownGameComponent.Current?.HoldsApproval(requestTrainer, this) != true)
                {
                    CancelTrainingRequest(retrySoon: true);
                    return;
                }
                // 发作小人或调教员可能仍在已开场的互动中。先等精确的原互动结束，再检查预约及任务占用。
                if (!TrainerIdentityCurrent || !CanUseDecision(approvedDecision) || !TrainerEligible(requestTrainer) ||
                    !requestTrainer.Position.InHorDistOf(pawn.Position, RequestRadius))
                {
                    CancelTrainingRequest();
                    return;
                }
                if (!CanReceiveBreakdownTraining || TrainerInOtherEpisode) return;
                if (!CanApproach(requestTrainer) || !AvailableToTeach(requestTrainer))
                {
                    CancelTrainingRequest();
                    return;
                }
                DispatchApprovedTraining();
                return;
            }
            if (pawn.IsHashIntervalTick(TrainerScanInterval, delta)) TryOfferTraining(now);
        }

        // 行为树可能先于分散到各角色的状态 tick 选中求用。两个入口共享扫描节流，发信不占用调教员。
        internal void TryOfferTraining(int now)
        {
            if (requestPhase != RequestPhase.None || now < nextRequestAt || now < nextTrainerScanAt ||
                !CanRequestTraining || !CanReceiveBreakdownTraining || !SSCSceneHookAvailability.CanStartDaily(false)) return;
            nextTrainerScanAt = (long)now + TrainerScanInterval;
            var def = DefDatabase<LetterDef>.GetNamedSilentFail("SSC_BreakdownTrainingRequest");
            if (def == null || Find.LetterStack == null) return;
            // 有链只询问原主人。无链先筛半径，再从近到远做占用和寻路检查，同距离沿用地图名单顺序。
            IntVec3 origin = pawn.Position;
            Pawn trainer = boundEpisode ? BoundOwner : pawn.Map.mapPawns.FreeColonistsSpawned
                .Where(other => other != pawn && other.Position.InHorDistOf(origin, RequestRadius))
                .OrderBy(other => other.Position.DistanceToSquared(origin))
                .FirstOrDefault(other => AvailableToTeach(other) && CanApproach(other));
            if (trainer == null || (boundEpisode && (!AvailableToTeach(trainer) || !CanApproach(trainer)))) return;
            // 路径、预约和身体兼容查询可能触发回调，发信前再检查当前发作及请求槽。
            if (!CanRequestTraining || requestPhase != RequestPhase.None) return;
            var letter = (ChoiceLetter_SSCBreakdownTraining)LetterMaker.MakeLetter(
                "SSC_BreakdownRequest_Label".Translate(), "SSC_BreakdownRequest_Text".Translate(pawn.LabelShort, trainer.LabelShort),
                def, new LookTargets(pawn, trainer));
            letter.Subject = pawn;
            letter.Trainer = trainer;
            letter.disappearAtTick = now + RequestRemainingTicks;
            RegisterTrainingRequest(letter);
            Find.LetterStack.ReceiveLetter(letter);
        }

        // 先登记所属，再交信堆。收信侧的日志、UI 或兼容补丁可以同步查看当前申请。
        private void RegisterTrainingRequest(ChoiceLetter_SSCBreakdownTraining letter)
        {
            requestTrainer = letter.Trainer;
            trainerPersonality = SSCPersonalityRuntimeUtility.Capture(requestTrainer);
            requestWasPrisoner = pawn.IsPrisonerOfColony;
            requestId = letter.ID;
            requestPhase = RequestPhase.Waiting;
            // 先给玩家半游戏小时答复，不能缩短上一次实际互动留下的冷却。
            nextInvitationAt = Math.Max(nextInvitationAt, (long)SSCSlaveBreakdown.Now + GenDate.TicksPerHour / 2);
        }

        private void DispatchApprovedTraining()
        {
            Pawn trainer = requestTrainer;
            var def = DefDatabase<JobDef>.GetNamedSilentFail(TrainingDefName);
            // 上一轮路径或预约回调可能改变在押状态。TryValidateTarget 可能移除冲突基因，
            // 因此在兼容处理前先查授权，处理完成后仍按原流程复查决定及参与者。
            if (def == null || requestPhase != RequestPhase.Approved || !RequestStatusCurrent ||
                !TrainingJobUtility.TryValidateTarget(pawn, false, "SSC_BREAKDOWN") ||
                requestPhase != RequestPhase.Approved || !CanRequestTraining || !TrainerIdentityCurrent || !CanUseDecision(approvedDecision) ||
                !CanApproach(trainer) || !AvailableToTeach(trainer) || !CanReceiveBreakdownTraining)
            {
                if (requestPhase == RequestPhase.Approved) CancelTrainingRequest();
                return;
            }
            // 路径和预约查询可能调用外部补丁。仍须由原批准启动任务。
            if (requestPhase != RequestPhase.Approved || requestTrainer != trainer ||
                !CanRequestTraining || !TrainerIdentityCurrent || !CanUseDecision(approvedDecision)) return;
            Job job = JobMaker.MakeJob(def, pawn);
            // 原版 StartJob 同步预约并可能立即运行首个 Toil，必须提前登记 loadID。
            trainingJobId = job.loadID;
            requestPhase = RequestPhase.Dispatched;
            trainer.jobs.StartJob(job, JobCondition.InterruptOptional, preToilReservationsCanFail: true);
            if (requestPhase == RequestPhase.Dispatched && !OwnsTrainingJob(trainer, trainer.CurJob))
                CancelTrainingRequest();
        }

        /// <summary>核对当前发作、双方人格和实际任务归属。Job 对象可重用，因此以本次 loadID 为凭据。</summary>
        /// <remarks>受方倒地前须已完成实际开场，才能沿原任务继续并结算。</remarks>
        internal bool OwnsTrainingJob(Pawn trainer, Job job)
            => requestPhase == RequestPhase.Dispatched && IsBreakdownTraining(job) && !job.playerForced && job.loadID == trainingJobId &&
                job.targetA.Pawn == pawn && trainer == requestTrainer && TrainerIdentityCurrent && CanIssueBehavior &&
                CanUseDecision(approvedDecision) &&
                (!pawn.Downed || trainingStarted) && !pawn.Drafted && TrainerEligible(trainer) &&
                !BindingRitualStateUtility.HasActiveTargetRitual(pawn);

        /// <summary>游荡行为树保留由本场训练驱动实际安装的当前接收 Job。</summary>
        internal bool HoldsTrainingReceiver(Job job)
            => job != null && job == pawn.CurJob && requestTrainer?.jobs?.curDriver is JobDriver_Training driver &&
                OwnsTrainingJob(requestTrainer, driver.job) && driver.HasDailyReceiver(pawn);

        /// <summary>训练驱动确认 RJW Start 已执行后登记。信件批准、行走和接收准备均不消耗额外时限。</summary>
        internal void MarkApprovedTrainingStarted(JobDriver_Training driver)
        {
            if (!OwnsTrainingJob(driver.pawn, driver.job)) return;
            trainingStarted = true;
            ExtendStartedTraining();
        }

        private void ExtendStartedTraining()
        {
            if (!trainingStarted || trainingExtended || !HasEffect() ||
                RemainingTicks is <= 0 or > GenDate.TicksPerHour) return;
            // 总时长和剩余时间同时增加，已经过的整小时保持不变。
            trainingExtended = true;
            var timer = effect.Timer;
            timer.disappearsAfterTicks += GenDate.TicksPerHour;
            timer.ticksToDisappear += GenDate.TicksPerHour;
        }

        /// <summary>真实开场且当前仍是原获批任务，才可进入完成 Toil。</summary>
        internal bool CanSettleApprovedTraining(JobDriver_Training driver)
            => episodeResult == EpisodeResult.None && trainingStarted && OwnsTrainingJob(driver.pawn, driver.job);

        internal bool ClaimTrainingSuccess(JobDriver_Training driver, float score)
        {
            if (!CanSettleApprovedTraining(driver)) return false;
            // 普通收益、日期、日常冷却和经验已入账。记录原任务的完成事实和基础分，留待退出时提交正式结果。
            episodeResult = EpisodeResult.Success;
            completedTrainingScore = score;
            return true;
        }

        internal void FinishSuccessfulTraining()
        {
            if (episodeResult == EpisodeResult.Success && !ending) EndCurrentState();
        }

        private void CancelTrainingRequest(bool retrySoon = false)
        {
            ChoiceLetter_SSCBreakdownTraining letter = requestPhase == RequestPhase.Waiting ? ActiveLetter : null;
            Pawn trainer = requestTrainer;
            int jobId = trainingJobId;
            // 先撤销自己的引用，原版删信和清理 Job 的同步回调只能看到失效的授权。
            requestPhase = RequestPhase.None;
            SSCSlaveBreakdownGameComponent.Current?.ReleaseApproval(trainer, this);
            approvedDecision = TrainingDecision.None;
            requestId = trainingJobId = -1;
            if (!ending)
            {
                nextRequestAt = (long)SSCSlaveBreakdown.Now + (retrySoon ? TrainerScanInterval : RequestInterval);
                if (trainingExtended)
                {
                    // 先收回额外时长再清理任务，允许本轮按原时长立即结束。
                    if (HasEffect() && effect.Timer is { } timer)
                    {
                        timer.disappearsAfterTicks -= GenDate.TicksPerHour;
                        timer.ticksToDisappear -= GenDate.TicksPerHour;
                    }
                    trainingExtended = false;
                }
            }
            trainingStarted = false;
            requestTrainer = null;
            requestWasPrisoner = false;
            trainerPersonality = null;
            if (letter != null) Find.LetterStack.RemoveLetter(letter);
            // 成功 Job 自己完成最后一个 Toil。失败只删除精确的原任务，保护已接手的新任务和其他队列条目。
            if (jobId < 0 || trainer?.jobs == null || episodeResult == EpisodeResult.Success) return;
            trainer.jobs.jobQueue.RemoveAll(trainer, job => IsBreakdownTraining(job) &&
                job.loadID == jobId && job != trainer.CurJob);
            if (IsBreakdownTraining(trainer.CurJob) && trainer.CurJob.loadID == jobId &&
                trainer.jobs.curDriver is { ended: false })
                trainer.jobs.EndCurrentJob(JobCondition.InterruptForced, startNewJob: false);
        }

        private const float InitialTrainingProgress = .2f;

        // 共享于写入前后，允许本场按批准结果交接原归属。来源 Hediff 与新链的核对由各个写入入口负责。
        private bool SettlementParticipantsCurrent(Need_Corruption need)
            => SameCarrier() && SSCSlaveBreakdown.IsEligibleSubject(pawn) && SSCIdentityUtility.IsSexSlave(pawn) &&
                TrainerIdentityCurrent && TrainerEligible(requestTrainer) && SSCSlaveBreakdown.GetNeed(pawn) == need &&
                RequestStatusCurrent;

        /// <summary>只提交玩家批准的结果。此时普通收益已经入账，退出流程仍持有原任务的凭据。</summary>
        private Hediff ApplyTrainingDecision(Need_Corruption need, out int beforeStage, out float before)
        {
            beforeStage = 0;
            before = 0f;
            // 待派发的批准无法直接结算。先校验原进度载体，再核对参与者，最后复查可能被同步通知改动的归属。
            if (need == null || requestPhase != RequestPhase.Dispatched || trainingJobId < 0 || !trainingStarted || !HasCurrentBinding() ||
                !CanUseDecision(approvedDecision) || !SettlementParticipantsCurrent(need) || !HasCurrentBinding())
                return null;

            Hediff original = boundEpisode ? boundChain : startingOwnerless;
            var stage = TrainingOutcomeUtility.GetSexSlaveProgressStage(original);
            beforeStage = stage.Stage;
            before = original?.Severity ?? 0f;
            if (IsBindingDecision(approvedDecision))
            {
                float severity = approvedDecision == TrainingDecision.BindOwnerless ? before : InitialTrainingProgress;
                // canPrepare 在挂链前排除囚犯，isCurrent 在暂挂期间继续核对发信身份。
                // 此时新链已经可见，不能再用要求无链的 CanUseDecision 判断，否则会撤回合法交接。
                return SSCBondUtility.BindNewWithProgress(requestTrainer, pawn, startingOwnerless, severity,
                    () => SettlementParticipantsCurrent(need), out var linked,
                    canPrepare: () => RequestStatusCurrent && !requestWasPrisoner) ? linked : null;
            }
            if (approvedDecision == TrainingDecision.FormOwnerless)
            {
                // 首次成形以获批任务的完成为准。零阶记录可以复用，新记录在挂载前写好起始严重度。
                if (stage.Stage != 0) return null;
                var ownerless = startingOwnerless;
                bool adding = ownerless == null;
                if (adding)
                {
                    var def = DefDatabase<HediffDef>.GetNamedSilentFail(Hediff_SSCOwnerlessSlave.DefName);
                    if (def?.hediffClass != typeof(Hediff_SSCOwnerlessSlave)) return null;
                    ownerless = (Hediff_SSCOwnerlessSlave)HediffMaker.MakeHediff(def, pawn);
                }
                // 已挂载的零阶记录在写 Severity 时立即生效，必须在赋值前复核。
                if (!SettlementParticipantsCurrent(need) || !HasCurrentBinding()) return null;
                ownerless.Severity = InitialTrainingProgress;
                if (adding && SettlementParticipantsCurrent(need) && HasCurrentBinding()) health.AddHediff(ownerless);
                return SameCarrier() && TrainingOutcomeUtility.GetSexSlaveProgress(pawn) == ownerless ? ownerless : null;
            }

            // 同一场的普通收益发生后才读取当前恶堕。若原载体已被外部推进跨阶，本场额外进度为零。
            int startingStage = boundEpisode ? startingChainStage : startingOwnerlessStage;
            if (original != null && stage.Stage == startingStage && stage.Next.HasValue)
            {
                float next = CorruptionProgressionUtility.CalculateChainProgress(before, need.CurLevel, stage.Next);
                if (next > before)
                {
                    if (!SettlementParticipantsCurrent(need) || !HasCurrentBinding()) return null;
                    if (original is Hediff_ChainOfSexSlave chain) chain.SetProgressSeverity(pawn, next);
                    else original.Severity = next;
                }
            }
            return SameCarrier() && HasCurrentBinding() && SSCSlaveBreakdown.GetNeed(pawn) == need ? original : null;
        }

        /// <summary>首次成形和等进度绑定可在 SSC 结果提交后尝试原版转奴。纯成长不消耗这次判定。</summary>
        /// <remarks>共用仪式开关，爆发使用普通调教评分及非仪式概率。转奴结果只用于反馈。</remarks>
        private string TryVanillaEnslavement(Need_Corruption need, Hediff written)
        {
            // 我方囚犯可能同时满足 IsColonist。爆发不为其掷骰，仪式保留独立判定。
            if (requestWasPrisoner || pawn.IsPrisonerOfColony ||
                approvedDecision is TrainingDecision.AdvanceBound or TrainingDecision.AdvanceOwnerless ||
                SSCMod.settings?.enableRitualEnslavement == false || !ModsConfig.IdeologyActive ||
                !SettlementParticipantsCurrent(need) || TrainingOutcomeUtility.GetSexSlaveProgress(pawn) != written ||
                pawn.IsSlave || pawn.guest == null || pawn.apparel == null || !pawn.IsColonist || need.CurLevel < .2f)
                return null;
            float chance = WillReductionUtility.CalculateEnslaveChance(pawn, completedTrainingScore, need.CurLevel,
                isRitual: false, out _);
            if (!SettlementParticipantsCurrent(need) || TrainingOutcomeUtility.GetSexSlaveProgress(pawn) != written ||
                pawn.IsSlave || !pawn.IsColonist) return null;
            bool converted = Rand.Chance(chance) && GenGuest.TryEnslavePrisoner(requestTrainer, pawn);
            return converted && pawn.IsSlave ? "SSC_BreakdownSuccess_Enslaved" : "SSC_BreakdownSuccess_EnslaveFailed";
        }

        private void PublishEpisodeOutcome()
        {
            if (episodeResult == EpisodeResult.None || outcomeIssued) return;
            // 普通调教已认领成功。在写链、心情与信件之前先认领本次发布，防止同步回调重复发奖。
            // 整个退出流程还持有本场请求的原调教员，本方法返回后才释放相关字段。
            outcomeIssued = true;
            Need_Corruption need = SSCSlaveBreakdown.GetNeed(pawn);
            int beforeStage = 0;
            float before = 0f;
            var progress = episodeResult == EpisodeResult.Success ? ApplyTrainingDecision(need, out beforeStage, out before) : null;
            bool success = progress != null;
            if (success) temporaryIdentity = false;
            else episodeResult = EpisodeResult.Failure;
            // 在原版转奴通知前记录实际完成的归属与阶段。原版身份变化不会改写本场 SSC 结果。
            TaggedString progressText = success ? FormatProgress(progress, beforeStage, before) : default;
            string ownerName = success && IsBindingDecision(approvedDecision) ? SSCBondUtility.GetBoundMaster(pawn)?.LabelShort : null;
            string enslavement = success ? TryVanillaEnslavement(need, progress) : null;
            // 原版转奴可能触发换人格。任何记忆仍只由原人格领取。
            var memories = SameCarrier() && !pawn.Dead ? pawn.needs?.mood?.thoughts?.memories : null;
            var mood = DefDatabase<ThoughtDef>.GetNamedSilentFail(success ? "SSC_BreakdownSuccess" : "SSC_BreakdownFailure");
            if (mood != null)
            {
                // 原版刷新同一 ThoughtDef 的单条成功记忆，并切换到本场分支的描述。
                if (success) memories?.TryGainMemoryFast(mood, startingOwnerlessStage > 0 || boundEpisode ? 1 : 0);
                else memories?.TryGainMemory(mood);
            }
            if (success)
            {
                var opinion = DefDatabase<ThoughtDef>.GetNamedSilentFail("SSC_BreakdownTrainerOpinion");
                if (opinion != null && TrainerIdentityCurrent && SameCarrier())
                    memories?.TryGainMemory(opinion, requestTrainer);
                if (LetterDefOf.PositiveEvent != null && Find.LetterStack != null)
                {
                    string trainerName = requestTrainer?.LabelShort ?? "Unknown".Translate().ToString();
                    bool formed = approvedDecision is TrainingDecision.FormBound or TrainingDecision.FormOwnerless;
                    TaggedString text = (formed ? "SSC_BreakdownSuccess_Text" : "SSC_BreakdownSuccess_BoundText")
                        .Translate(pawn.LabelShort, trainerName) + "\n\n" + progressText;
                    if (ownerName != null) text += "\n" + "SSC_BreakdownSuccess_NewOwner".Translate(ownerName);
                    if (enslavement != null) text += "\n" + enslavement.Translate();
                    Find.LetterStack.ReceiveLetter("SSC_BreakdownSuccess_Label".Translate(), text, LetterDefOf.PositiveEvent, pawn);
                }
            }
            else if (LetterDefOf.NegativeEvent != null && Find.LetterStack != null)
            {
                Find.LetterStack.ReceiveLetter("SSC_BreakdownFailure_Label".Translate(),
                    "SSC_BreakdownFailure_Text".Translate(pawn.LabelShort), LetterDefOf.NegativeEvent, pawn);
            }
        }

        private TaggedString FormatProgress(Hediff progress, int beforeStage, float before)
        {
            int stage = TrainingOutcomeUtility.GetSexSlaveProgressStage(progress).Stage;
            float after = progress.Severity;
            if (approvedDecision is TrainingDecision.FormBound or TrainingDecision.FormOwnerless or TrainingDecision.BindOwnerless)
                return "SSC_BreakdownSuccess_CurrentProgress".Translate(stage, after.ToStringPercent());
            if (stage > beforeStage) return "SSC_BreakdownSuccess_StageAdvanced".Translate(beforeStage, stage);
            if (after > before) return "SSC_BreakdownSuccess_ProgressAdvanced".Translate(stage, before.ToStringPercent(), after.ToStringPercent());
            return "SSC_BreakdownSuccess_StageUnchanged".Translate();
        }
    }

    /// <summary>原版选择信保存描述和时限，SSC 保存参与者引用，实际决定交给受方的现行精神状态。</summary>
    public sealed class ChoiceLetter_SSCBreakdownTraining : ChoiceLetter
    {
        internal Pawn Subject;
        internal Pawn Trainer;
        // 右键静默移除会跳过拒绝语义。稍后决定沿用原版，只关闭对话并保留信件。
        public override bool CanDismissWithRightClick => false;
        public override bool ShouldAutomaticallyOpenLetter => false;

        public override IEnumerable<DiaOption> Choices
        {
            get
            {
                var state = MentalState_SSCSlaveBreakdown.CurrentFor(Subject);
                if (ArchivedOnly || state?.IsPendingDecision(this) != true)
                {
                    yield return Option_Close;
                    yield break;
                }
                // 点击时重新查当前状态，并用这封信的原 ID 复核。旧对话无法借用同 Pawn 的新发作。
                foreach (var decision in state.TrainingChoices())
                {
                    // 建绑选项显示这封信记录的调教员。实际授权仍按选项枚举和活信核对。
                    bool createsBinding = MentalState_SSCSlaveBreakdown.IsBindingDecision(decision);
                    string key = "SSC_BreakdownRequest_Dev_" + decision;
                    var label = createsBinding ? key.Translate(Trainer.LabelShort) : key.Translate();
                    var accept = new DiaOption(label) { resolveTree = true,
                        action = () => MentalState_SSCSlaveBreakdown.CurrentFor(Subject)?.Decide(this, decision) };
                    if (!state.CanApprove(this, decision))
                    {
                        var cooldown = Hediff_SSCBondReleaseAftereffect.Active(Subject);
                        accept.Disable(createsBinding && cooldown != null
                            ? "SSC_BondRelease_BindingCooldown".Translate(cooldown.LabelInBrackets)
                            : "SSC_BreakdownRequest_Unavailable".Translate());
                    }
                    yield return accept;
                }
                yield return new DiaOption("RejectLetter".Translate()) { resolveTree = true,
                    action = () => MentalState_SSCSlaveBreakdown.CurrentFor(Subject)?.Decide(this,
                        MentalState_SSCSlaveBreakdown.TrainingDecision.None) };
                yield return Option_Postpone;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref Subject, "sscBreakdownSubject");
            Scribe_References.Look(ref Trainer, "sscBreakdownTrainer");
        }
    }
}
