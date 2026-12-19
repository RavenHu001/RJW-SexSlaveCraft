// AI 辅助生成
using System;
using RimWorld;
using Verse;
using Verse.AI;

namespace SexSlaveCraft
{
    /// <summary>
    /// 主人成长记录持有「塑造欲兽」的时钟。能力实例负责显示和原版施放，随时可以被撤销或重建。
    /// 在任时保存截止时刻，离任或人格离体时只保留剩余量。两种表示互斥，无需逐 Tick 更新。
    /// </summary>
    public sealed partial class Hediff_MasterProgression
    {
        private int shapeCooldownEndTick;

        // 只用于撤销外部已从 tracker 移走的旧任务。原版自行保存 Ability，读档后重新关联。
        private Ability_ShapeDesireBeast linkedShapeAbility;

        internal int RemainingShapeTicks => pausedShapeTicks > 0
            ? pausedShapeTicks : Math.Max(0, shapeCooldownEndTick - GenTicks.TicksGame);

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref pausedShapeTicks, "sscPausedShapeTicks");
            Scribe_Values.Look(ref shapeCooldownEndTick, "sscShapeCooldownEndTick");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                pausedShapeTicks = Math.Max(0, pausedShapeTicks);
                if (pausedShapeTicks > 0) shapeCooldownEndTick = 0;
            }
        }

        /// <summary>成功提交和开发者重置共用。能力读档、重复同步都不得重新发放整段冷却。</summary>
        internal void SetShapeCooldown(int ticks)
        {
            pausedShapeTicks = 0;
            shapeCooldownEndTick = ticks > 0 ? GenTicks.TicksGame + ticks : 0;
        }

        public override void PostAdd(DamageInfo? dinfo)
        {
            base.PostAdd(dinfo);
            SyncShapeAbility();
        }

        protected override void OnStageIndexChanged(int stageIndex)
        {
            base.OnStageIndexChanged(stageIndex);
            SyncShapeAbility();
        }

        public override void PostRemoved()
        {
            base.PostRemoved();
            if (Scribe.mode == LoadSaveMode.Inactive && linkedShapeAbility != null)
                Revoke(linkedShapeAbility);
        }

        /// <summary>按实例撤销。旧记录迟到的清理回调不能删除同名的新能力或新任务。</summary>
        private void Revoke(Ability_ShapeDesireBeast ability)
        {
            if (linkedShapeAbility == ability) linkedShapeAbility = null;
            if (pawn.abilities?.GetAbility(ability.def) == ability)
                pawn.abilities.RemoveAbility(ability.def);
            if (pawn.jobs == null) return;
            // 先释放排队任务的预约，再中断自己的预热。换人格过程中不启动下一项工作。
            pawn.jobs.jobQueue.RemoveAll(pawn, job => job.ability == ability);
            if (pawn.CurJob?.ability == ability && pawn.jobs.curDriver is JobDriver_ShapeDesireBeast)
                pawn.jobs.EndCurrentJob(JobCondition.InterruptForced, startNewJob: false);
        }

        internal bool ShapeUnlocked(AbilityDef skill) => IsActive &&
            !SSCPersonalityRuntimeUtility.IsMutating(pawn) &&
            CurStageIndex + 1 >= skill.GetModExtension<DesireBeastUnlock>().masterStage;

        /// <summary>
        /// 身份、阶段、空壳和人格替换事件复用此入口。加载期等 FinalizeInit 恢复完交叉引用。
        /// 未挂到健康列表的临时记录也会触发阶段变化，必须先验证它就是当前人格的记录。
        /// </summary>
        partial void SyncShapeAbility()
        {
            var skill = DesireBeastDefOf.SSC_ShapeDesireBeast;
            if (skill == null || Scribe.mode != LoadSaveMode.Inactive || pawn?.abilities == null ||
                SSCMasterProgressionUtility.GetRecord(pawn) != this || !DesireBeastSettings.Valid) return;
            var tracker = pawn.abilities;
            var ability = tracker.GetAbility(skill) as Ability_ShapeDesireBeast;
            // 兼容第二批初版的存档及直接对原能力调用 StartCooldown 的外部来源。
            // 只在成长记录没有时钟时接收原实例的正剩余量，不用新能力的默认零值覆盖它。
            var prior = linkedShapeAbility ?? ability;
            if (prior != null && (prior.Owner == null || prior.Owner == this) &&
                RemainingShapeTicks == 0 && prior.CooldownTicksRemaining > 0)
                SetShapeCooldown(prior.CooldownTicksRemaining);

            if (linkedShapeAbility != null && linkedShapeAbility != ability)
                Revoke(linkedShapeAbility);

            // 外部编辑器可能直接替换健康列表，跳过原记录的 PostRemoved。只有同一人格可以
            // 接续旧记录的时钟。绝不改写旧能力的凭据，否则旧的选取回调也会跟着获得新权限。
            if (ability?.Owner != null && (ability.Owner != this || !ability.SamePersonality))
            {
                if (ability.Owner != this && ability.SamePersonality && RemainingShapeTicks == 0)
                    SetShapeCooldown(ability.Owner.RemainingShapeTicks);
                Revoke(ability);
                ability = null;
            }

            if (!ShapeUnlocked(skill))
            {
                pausedShapeTicks = RemainingShapeTicks;
                shapeCooldownEndTick = 0;
                if (ability != null) Revoke(ability);
                return;
            }

            if (ability == null)
            {
                tracker.GainAbility(skill);
                ability = tracker.GetAbility(skill) as Ability_ShapeDesireBeast;
                if (ability == null) return;
            }

            if (pausedShapeTicks > 0) SetShapeCooldown(pausedShapeTicks);
            linkedShapeAbility = ability;
            ability.Bind(this);
            // 保留原版已经正确的计时和进度条。只有重建或计时不一致时才恢复剩余量。
            int remaining = RemainingShapeTicks;
            if (remaining > 0 && ability.CooldownTicksRemaining != remaining) ability.StartCooldown(remaining);
            else if (remaining == 0 && ability.OnCooldown) ability.ResetCooldown();
        }
    }
}
