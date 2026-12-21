// AI 辅助生成
using System;
using System.Collections.Generic;
using RimWorld;
using rjw;
using Verse;
using Verse.AI;

namespace SexSlaveCraft
{
    /// <summary>同一任务承载接近、RJW场景及完成后技能；取消清理从不提交受孕。</summary>
    public class JobDriver_FertilityConception : JobDriver_SexBaseInitiator
    {
        // 接收任务只认本场安装的实例和loadID；不按JobDef清理另一场或后来的玩家工作。
        private Job receiverJob;
        private int receiverId;
        // 完成凭据只在当前进程内产生。读档取消；FinishAction不能补造正常完成事实。
        private bool sceneStarted, normalCompletion, completionClaimed, outcomeCompleted, cleaned;
        internal bool SubmittingCompletion { get; private set; }
        private FertilityAbilityUtility.Context Context => FertilityAbilityUtility.Request(job);

        /// <summary>原请求、原Job世代和实际发起驱动均需保留；已结束或换人格的任务不能继续结算。</summary>
        internal bool Current => !ended && pawn?.jobs?.curDriver == this && pawn.CurJob == job && FertilityAbilityUtility.IsCurrent(Context);

        /// <summary>归属只用于精确清理；接收驱动是否已结束另在持续资格中判断。</summary>
        internal bool OwnReceiver => receiverJob != null && receiverJob.loadID == receiverId && Partner?.CurJob == receiverJob &&
            Partner.jobs.curDriver is JobDriver_FertilityReceiver r && r.Partner == pawn;

        /// <summary>受方只接受实际安装它的原发起任务；读档或发起者清理后自行退出。</summary>
        internal bool ReceiverValid(Job j) => !cleaned && Current && receiverJob == j && j.loadID == receiverId;

        // 双方共用身体条件。目标处于精神状态时仍需能站立、保持清醒能力，
        // 接管前也照常检查其当前工作能否中断，不主动结束目标的精神状态。
        private static bool PhysicallyAvailable(Pawn p) => p != null && !p.Dead && !p.Destroyed && p.Spawned &&
            !p.Downed && p.health.capacities.CanBeAwake;

        // 只有施法者必须始终受控。目标的精神状态可能通过 ForceHostileTo 产生实际敌意，
        // 因此保留双向敌对检查，接近、互动和结算前都适用。SexTick 和减少休息值可触发
        // 回调，返回后重查这里的条件即可，无需每 Tick 扫描器官、孕态、特化和 RJW 种族规则。
        private bool SceneIntact => Current && PhysicallyAvailable(pawn) && !pawn.InMentalState &&
            PhysicallyAvailable(Partner) && Partner.Map == pawn.Map &&
            (receiverJob == null || (OwnReceiver && !Partner.jobs.curDriver.ended));

        // 接近和互动期间走轻量检查。抵达或结算时 CanApply 已经核对相同的双向敌意，
        // 直接共用场景归属和身体条件，避免在一次完整检查中重复调用两次 HostileTo。
        private bool CanContinue => SceneIntact && !Partner.HostileTo(pawn) && !pawn.HostileTo(Partner);

        /// <summary>抵达、接管与结算都重新检查完整资格。目标途中接到新命令时，保留该命令并
        /// 给出和选取时相同的提示。已接管后只检查外部转移状态，专属任务由 OwnReceiver 验证。</summary>
        private bool ReadyForScene()
        {
            if (!SceneIntact || !FertilityAbilityUtility.CanApply(pawn, Partner)) return false;
            string reason = FertilityAbilityUtility.AnimalBusyReason(Partner, checkWork: receiverJob == null);
            if (reason != null)
            {
                Messages.Message(reason.Translate(), pawn, MessageTypeDefOf.RejectInput, false);
                return false;
            }
            return receiverJob != null || Partner.RaceProps.Animal || FertilityAbilityUtility.WorkInterruptible(Partner);
        }

        /// <summary>未完成命令仅有进程内原请求；读档不重新Capture，双方任务均安全取消。</summary>
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            if (!FertilityAbilityUtility.IsCurrent(Context)) return false;
            if (!FertilityAbilityUtility.CanTarget(pawn, Partner, out string reason))
            {
                if (errorOnFailed) Messages.Message(reason.Translate(), pawn, MessageTypeDefOf.RejectInput, false);
                return false;
            }
            return (!SSCRestrictionJobGuard.TryReserve(this, out bool allowed) || allowed) &&
                pawn.Reserve(Partner, job, 1, 0, null, errorOnFailed);
        }

        /// <summary>接近、同场行为及成功提交在一个Job内完成；所有退出共用只清理的FinishAction。</summary>
        protected override IEnumerable<Toil> MakeNewToils()
        {
            // 认领结算后的收尾只确认原任务归属，不因结果回调改变双方状态而重复取消。
            this.FailOn(() => completionClaimed ? !Current : !CanContinue);
            AddFinishAction(_ => CleanupScene());
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.OnCell);
            yield return Toils_General.Do(BeginScene);
            // 不用CastVerb或独立预热；真实SexTick耗尽后才转到最后的Instant结算步骤。
            var scene = ToilMaker.MakeToil("FertilityScene");
            scene.defaultCompleteMode = ToilCompleteMode.Never;
            scene.socialMode = RandomSocialMode.Off;
            scene.handlingFacing = true;
            scene.tickAction = TickScene;
            yield return scene;
            yield return Toils_General.Do(() => { try { CompleteScene(); } finally { CleanupScene(); } });
        }

        /// <summary>原对象可中断时建立专属接收任务；回调后复查原人格与工作，不调用StopAll。</summary>
        internal void BeginScene()
        {
            if (!ReadyForScene())
            { EndJobWith(JobCondition.Incompletable); return; }
            Job previous = Partner.CurJob; int previousId = previous?.loadID ?? -1;
            bool CanTakeOver() => ReadyForScene() && Partner.CurJob == previous && (Partner.CurJob?.loadID ?? -1) == previousId;
            try
            {
                setup_ticks();
                beatings = beatonce = neverendingsex = false;
                Sexprops = SexUtility.SelectSextype(pawn, Partner, false, false);
                // RJW 找不到适合双方的动作时仍可能返回空壳 SexProps。此时读取 interaction
                // 会尝试按空 Def 重建；先看实际选择结果，保留目标原工作且不进入建孕流程。
                if (Sexprops?.dictionaryKey == null)
                {
                    Messages.Message("SSC_FertilitySkill_NoInteraction".Translate(), pawn, MessageTypeDefOf.RejectInput, false);
                    return;
                }
                // 预先选好的SexProps会跳过原版Start的选取分支，须同步其原有反向动作标志。
                Sexprops.isRevese = Sexprops.interaction.HasInteractionTag(SexInteractionTag.Reverse);
                FertilitySceneUtility.Protect(Sexprops);
                if (!CanTakeOver() || (SSCRestrictionJobGuard.TryCheck(this, "Start", out bool allowed) && !allowed)) return;
                // 许可查询也可能调用外部代码，不能在回调后替换人格或工作时继续安装接收任务。
                if (!CanTakeOver()) return;
                // 先记归属再安装，StartJob／Start回调拒绝或中途换工作时仍可精确释放本场受方。
                var def = DefDatabase<JobDef>.GetNamed("SSC_Job_FertilityReceiver");
                receiverJob = JobMaker.MakeJob(def, pawn); receiverId = receiverJob.loadID;
                Partner.jobs.StartJob(receiverJob, JobCondition.InterruptForced);
                if (!ReadyForScene()) return;
                pawn.pather.StopDead(); Partner.pather.StopDead();
                Start();
                sceneStarted = ReadyForScene() && SSCRestrictionJobGuard.HasStartedScene(this, SSCInteractionKind.Consensual);
                if (sceneStarted) FertilitySceneUtility.Protect((Partner.jobs.curDriver as JobDriver_Sex)?.Sexprops);
            }
            catch (Exception ex) { Log.Warning("[SSC] Fertility scene start: " + ex.GetType().Name); }
            finally { if (!sceneStarted && pawn.jobs?.curDriver == this) EndJobWith(JobCondition.Incompletable); }
        }

        /// <summary>持续推进实际RJW计时；仅本Tick观察到正常耗尽才建立完成凭据。</summary>
        internal void TickScene()
        {
            if (!sceneStarted || !CanContinue) { EndJobWith(JobCondition.Incompletable); return; }
            SexTick(pawn, Partner);
            if (!CanContinue) return;
            SexUtility.reduce_rest(Partner); SexUtility.reduce_rest(pawn);
            // 只有耗尽计时时才要签发完成凭据。其他 Tick 返回后由下一次步骤守卫复查；
            // 最后一帧仍在休息值回调之后复查，不能对刚失效的场景提交成果。
            if (ticks_left <= 0 && CanContinue) { normalCompletion = true; ReadyForNextToil(); }
        }

        /// <summary>认领正常完成后先处理RJW结果，再一次性提交技能；失败、重入、重复回调都不补交。</summary>
        internal bool CompleteScene()
        {
            if (cleaned || completionClaimed || !normalCompletion || !sceneStarted || ticks_left > 0 || !ReadyForScene()) return false;
            completionClaimed = true;
            // 先认领后调用外部结算；回调若换人格或工作，后续技能提交必须取消，不能再次领奖。
            SexUtility.ProcessSex(Sexprops);
            if (!ReadyForScene()) return false;
            outcomeCompleted = true;
            SubmittingCompletion = true;
            try { return job.ability is Ability_FertilityConception a && a.Activate(Partner, LocalTargetInfo.Invalid); }
            finally { SubmittingCompletion = false; }
        }

        /// <summary>幂等清理本场；仅正常完成才调用带有结锁等后续行为的原生End，中断只回收现场。</summary>
        internal void CleanupScene()
        {
            if (cleaned) return;
            cleaned = true;
            bool owns = OwnReceiver;
            // 动画或第三方可能在Start后替换SexProps；清理前登记当前引用，迟到受孕仍属于旧场。
            FertilitySceneUtility.Protect(Sexprops);
            if (owns) FertilitySceneUtility.Protect(((JobDriver_Sex)Partner.jobs.curDriver).Sexprops);
            try
            {
                if (sceneStarted && outcomeCompleted && owns && !Partner.jobs.curDriver.ended && pawn.jobs?.curDriver == this)
                    End();
            }
            finally
            {
                // End或外观回收异常也必须释放确切受方；每次回调后复查，不能结束后来换入的任务。
                try { if (pawn.jobs?.curDriver == this) FertilitySceneUtility.ClearAppearance(pawn); }
                finally
                {
                    if (owns && OwnReceiver)
                    {
                        var r = (JobDriver_FertilityReceiver)Partner.jobs.curDriver;
                        r.parteners.Remove(pawn);
                        try { FertilitySceneUtility.ClearAppearance(Partner); }
                        finally
                        {
                            if (OwnReceiver) Partner.jobs.EndCurrentJob(JobCondition.Incompletable, startNewJob: false);
                        }
                    }
                }
            }
        }
    }

    /// <summary>专用受方不依赖原Loved驱动的JobDef白名单，也不把征召施法者判成失效。</summary>
    public class JobDriver_FertilityReceiver : JobDriver_SexBaseReciever
    {
        /// <summary>只维持专属等待；原发起请求失效即退出，不在受方计时或清理时提交技能。</summary>
        protected override IEnumerable<Toil> MakeNewToils()
        {
            setup_ticks(); parteners.AddDistinct(Partner);
            this.FailOn(() => Partner?.jobs?.curDriver is not JobDriver_FertilityConception d || !d.ReceiverValid(job));
            AddFinishAction(_ => { if (pawn.jobs?.curDriver == this) FertilitySceneUtility.ClearAppearance(pawn); });
            var wait = ToilMaker.MakeToil("FertilityReceiver");
            wait.defaultCompleteMode = ToilCompleteMode.Never; wait.socialMode = RandomSocialMode.Off;
            yield return wait;
        }
    }

    /// <summary>只供旧存档解析原curDriver类型与JobDef；不恢复独立后续性交，不重交已成功技能。</summary>
    public class JobDriver_FertilityFollowup : JobDriver_SexBaseInitiator
    {
        /// <summary>旧队列命令拒绝启动，旧存档仅保留类型解析能力。</summary>
        public override bool TryMakePreToilReservations(bool errorOnFailed) => false;

        /// <summary>已保存为当前驱动的旧任务立即取消，不调用Start／End或重放已成功建孕。</summary>
        protected override IEnumerable<Toil> MakeNewToils()
        {
            AddFinishAction(_ => { if (pawn.jobs?.curDriver == this) FertilitySceneUtility.ClearAppearance(pawn); });
            yield return Toils_General.Do(() => EndJobWith(JobCondition.Incompletable));
        }
    }
}
