// AI 辅助生成
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace SexSlaveCraft
{
    /// <summary>
    /// 一份能力只服务一份主人成长记录和一次人格归属。原版 Job 保存能力与 Verb 引用，
    /// 运行时再核对记录和人格凭据，防止旧菜单或队列借用同一身体后来取得的资格。
    /// </summary>
    public sealed class Ability_ShapeDesireBeast : Ability
    {
        private object personality;
        internal Hediff_MasterProgression Owner { get; private set; }
        internal bool SamePersonality => SSCPersonalityRuntimeUtility.IsCurrent(pawn, personality);

        // 健康回调可能同步触发另一项施放。前者锁定施放者，后者阻止两个主人重入同一只动物。
        // 两个标记只在提交栈中有效，不随读条、存档或冷却保留。
        private bool applying;
        private static readonly HashSet<Pawn> targetsInProgress = new();

        public Ability_ShapeDesireBeast() { }
        public Ability_ShapeDesireBeast(Pawn pawn) : base(pawn) { }
        public Ability_ShapeDesireBeast(Pawn pawn, AbilityDef def) : base(pawn, def) { }

        internal void Bind(Hediff_MasterProgression record)
        {
            if (Owner != null) return;
            Owner = record;
            personality = SSCPersonalityRuntimeUtility.Capture(pawn);
        }

        // 能力可以随主人在世界地图上保存，施放只允许在场且能行动的我方主人。
        private bool Current => Owner != null && pawn.abilities?.GetAbility(def) == this &&
            SamePersonality && SSCMasterProgressionUtility.GetRecord(pawn) == Owner && Owner.ShapeUnlocked(def) &&
            pawn.Spawned && !pawn.Dead && !pawn.Downed && !pawn.InMentalState && pawn.Faction == Faction.OfPlayer;

        private bool ReadyToCast => !applying && Current && Owner.RemainingShapeTicks == 0 && !OnCooldown;

        public override AcceptanceReport CanCast
        {
            get
            {
                if (!ReadyToCast) return "SSC_DesireBeast_Caster".Translate();
                return base.CanCast;
            }
        }

        // 原版开发者按钮直接清除自身的 inCooldown 字段。仅在启用开发按钮时转发重置，
        // 不把其他模组移除、重建能力时出现的默认零冷却误当成玩家主动重置。
        public override IEnumerable<Command> GetGizmos() =>
            DebugSettings.ShowDevGizmos && OnCooldown ? WithDebugReset() : base.GetGizmos();

        private IEnumerable<Command> WithDebugReset()
        {
            foreach (var command in base.GetGizmos())
            {
                if (command is Command_Action reset && command != gizmo)
                {
                    var action = reset.action;
                    reset.action = () =>
                    {
                        if (Owner == null || !SamePersonality || pawn.abilities?.GetAbility(def) != this) return;
                        action();
                        if (!OnCooldown) Owner.SetShapeCooldown(0);
                    };
                }
                yield return command;
            }
        }

        /// <summary>接近和预热每次只检查同图、归属、在场状态和改造冲突。任务列表留在关键节点核对。</summary>
        internal bool CanContinue(Pawn animal) => ReadyToCast && InColony(animal) &&
            DesireBeastControlUtility.FindOn(animal) == null && !targetsInProgress.Contains(animal);

        private bool InColony(Pawn animal) =>
            DesireBeastControlUtility.ColonyAnimal(animal) && animal.Map == pawn.Map;

        // 托管与借用看实际任务关系。已成为正式奖励的动物即使保留任务标签也能改造。
        private static bool Temporary(Pawn animal) => animal.IsQuestLodger() || animal.IsBorrowedByAnyFaction();

        internal string Rejection(Pawn animal)
        {
            if (!ReadyToCast) return "SSC_DesireBeast_Caster";
            if (!InColony(animal) || Temporary(animal)) return "SSC_DesireBeast_Target";
            return DesireBeastControlUtility.FindOn(animal) != null || targetsInProgress.Contains(animal)
                ? "SSC_DesireBeast_Already" : null;
        }

        public override bool CanApplyOn(LocalTargetInfo target) =>
            Rejection(target.Pawn) == null && base.CanApplyOn(target);

        public override Job GetJob(LocalTargetInfo target, LocalTargetInfo destination)
        {
            var job = base.GetJob(target, destination);
            // 原版另存 ability、verb 和目标引用。即使执行中 A 被改写也只能提交原始目标。
            job.targetC = target;
            return job;
        }

        internal bool Owns(Job job, Pawn animal) => job != null && pawn.CurJob == job &&
            job.ability == this && job.verbToUse == verb && job.def == def.jobDef &&
            animal != null && job.targetA.Pawn == animal && job.targetC.Pawn == animal;

        /// <summary>
        /// 添加前必须没有改造，添加后必须精确匹配刚建立的实例。两次都检查原驱动、任务、
        /// 归属和即时接触，防止健康回调中换人、换任务、移动或隔墙后仍然扣费。
        /// </summary>
        private bool CanCommit(JobDriver_ShapeDesireBeast driver, Pawn animal, Hediff expected)
            => pawn.jobs.curDriver == driver && Owns(driver.job, animal) &&
               InColony(animal) && !Temporary(animal) && DesireBeastControlUtility.FindOn(animal) == expected &&
               pawn.CanReachImmediate(animal, PathEndMode.Touch);

        public override bool Activate(GlobalTargetInfo target) => false;

        public override bool Activate(LocalTargetInfo target, LocalTargetInfo dest)
        {
            Pawn animal = target.Pawn;
            if (!CanCast || pawn.jobs.curDriver is not JobDriver_ShapeDesireBeast driver ||
                !driver.Ready || !CanCommit(driver, animal, null) || !base.CanApplyOn(target) ||
                !targetsInProgress.Add(animal)) return false;

            applying = true;
            driver.Ready = false;
            Hediff_DesireBeast mark = null;
            try
            {
                mark = HediffMaker.MakeHediff(DesireBeastDefOf.SSC_Hediff_DesireBeast, animal) as Hediff_DesireBeast;
                if (mark == null) return false;
                // 必须在 AddHediff 前持有本实例。原版可能已经插入列表并建立控制器，
                // 随后的 PostAdd 或任一外部健康通知仍可能抛异常，未必能执行到复核。
                mark.BeginApplication();
                animal.health.AddHediff(mark);
                if (!Current || OnCooldown || Owner.RemainingShapeTicks > 0 || !CanCommit(driver, animal, mark))
                    return false;

                // 人格时钟和正式改造在同一提交点确定，中间没有外部回调。随后由原版
                // PreActivate 启动相同的固定冷却并通知装备，最后才触发会修改需求的 PNA 协调。
                // 此后即使健康补丁抛异常也保留改造和两份冷却，不能再回滚已清除的依赖。
                Owner.SetShapeCooldown(def.cooldownTicksRange.min);
                mark.CommitApplication();
                bool activated = base.Activate(target, dest);
                mark.RefreshPna();
                return activated;
            }
            finally
            {
                // 普通拒绝和异常退出共用清理。移除期间仍持有两把重入锁，避免清理回调再次施放。
                // 若第三方移除补丁也抛异常，单独记录清理失败，不覆盖首个异常或遗留施放锁。
                try { mark?.RollbackIfPending(animal); }
                catch (System.Exception error) { Log.Error($"[SSC] Failed to roll back desire beast on {animal.thingIDNumber}: {error}"); }
                finally
                {
                    applying = false;
                    targetsInProgress.Remove(animal);
                }
            }
        }
    }

    /// <summary>地图上允许先选远处可达目标。实际开始、维持预热、最终提交时都要求能直接接触。</summary>
    public sealed class Verb_ShapeDesireBeast : Verb_CastAbilityTouch
    {
        private Ability_ShapeDesireBeast Skill => (Ability_ShapeDesireBeast)ability;

        public override bool IsApplicableTo(LocalTargetInfo target, bool showMessages = false)
        {
            string reason = Skill.Rejection(target.Pawn);
            if (reason == null && !ability.pawn.CanReach(target, PathEndMode.Touch, Danger.Deadly))
                reason = "SSC_DesireBeast_NoPath";
            if (reason == null) return true;
            if (showMessages) Messages.Message(reason.Translate(), ability.pawn, MessageTypeDefOf.RejectInput, false);
            return false;
        }

        public override void OnGUI(LocalTargetInfo target)
        {
            // 保留原版接触技能的鼠标图标。共用一次校验，避免不可达时仍显示成功预览。
            bool valid = ValidateTarget(target, false);
            GenUI.DrawMouseAttachment(valid ? UIIcon : TexCommand.CannotShoot);
            DrawAttachmentExtraLabel(target);
            if (!valid) return;
            var growth = DesireBeastDefOf.SSC_Hediff_DesireBeast.GetModExtension<DesireBeastGrowth>();
            Widgets.MouseAttachedLabel("SSC_DesireBeast_Preview".Translate(
                growth.Estimate(target.Pawn).ToString("0.##"), ability.def.cooldownTicksRange.min.ToStringTicksToPeriod()));
        }

        public override bool CanHitTarget(LocalTargetInfo target) => CanHitTargetFrom(ability.pawn.Position, target);

        public override bool CanHitTargetFrom(IntVec3 root, LocalTargetInfo target) =>
            Skill.CanContinue(target.Pawn) &&
            ReachabilityImmediate.CanReachImmediate(root, target, ability.pawn.Map, PathEndMode.Touch, ability.pawn);

        public override bool TryStartCastOn(LocalTargetInfo castTarg, LocalTargetInfo destTarg,
            bool surpriseAttack = false, bool canHitNonTargetPawns = true,
            bool preventFriendlyFire = false, bool nonInterruptingSelfCast = false)
        {
            if (!Skill.Owns(ability.pawn.CurJob, castTarg.Pawn) || !ability.CanCast || !ability.CanApplyOn(castTarg) ||
                ability.pawn.jobs.curDriver is not JobDriver_ShapeDesireBeast driver) return false;

            // 原版先建立姿态，再按 XML 暂停目标。只有施放者的 ticksLeft 乘了瞄准倍率。
            // 刚开始时校正本 Verb 的姿态即可，进度条、目标暂停和施放共用同一时长。
            // 读档由原版恢复剩余时间，不在每 Tick、读档或其他能力的姿态上重新赋值。
            if (!base.TryStartCastOn(castTarg, destTarg, surpriseAttack, canHitNonTargetPawns,
                    preventFriendlyFire, nonInterruptingSelfCast) ||
                WarmupStance is not { } warmup || warmup.focusTarg != castTarg ||
                ability.pawn.jobs.curDriver != driver) return false;
            warmup.ticksLeft = WarmupTime.SecondsToTicks();
            driver.Ready = true;
            return true;
        }
    }

    /// <summary>接近、预热与收尾都交给原版任务系统。只有已开始且尚未提交的读条持有 Ready。</summary>
    public sealed class JobDriver_ShapeDesireBeast : JobDriver_CastAbility
    {
        internal bool Ready;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref Ready, "sscShapeWarmup");
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);
            this.FailOn(() => job.ability is not Ability_ShapeDesireBeast skill ||
                skill.pawn != pawn || !skill.Owns(job, TargetA.Pawn));
            AddFinishAction(_ =>
            {
                // 只中断本次预热，避免 Interrupt 后残留的回调补交效果或打断接替者。
                Ready = false;
                if (pawn.jobs?.curDriver != this) return;
                if (pawn.stances?.curStance is Stance_Warmup warmup && warmup.verb == job.verbToUse)
                    warmup.Interrupt();
                job.verbToUse?.Reset();
            });

            // 动物会移动。让原版寻路跟踪 Pawn，到达瞬间若距离变化则重新接近。
            var approach = Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            approach.FailOn(() => job.ability is not Ability_ShapeDesireBeast skill || !skill.CanContinue(TargetA.Pawn));
            yield return approach;
            yield return Toils_Jump.JumpIf(approach, () => !pawn.CanReachImmediate(TargetA, PathEndMode.Touch));
            yield return Toils_General.Do(() => pawn.pather.StopDead());

            // 不继承通用施放任务的结束扣费。成功后目标已改变且技能冷却，只在读条中检查接触。
            var cast = Toils_Combat.CastVerb(TargetIndex.A, TargetIndex.B, false);
            cast.FailOn(() => job.verbToUse.WarmingUp && !job.verbToUse.CanHitTarget(TargetA));
            cast.WithProgressBar(TargetIndex.A, () => job.verbToUse.WarmupProgress);
            yield return cast;
        }
    }
}
