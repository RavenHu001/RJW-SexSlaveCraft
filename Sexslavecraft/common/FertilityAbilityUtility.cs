// AI 辅助生成
using System;
using System.Linq;
using System.Runtime.CompilerServices;
using RimWorld;
using RimWorld.Planet;
using rjw;
using Verse;
using Verse.AI;

namespace SexSlaveCraft
{
    /// <summary>定向孕育只负责一次采样提交；妊娠及婴儿仍由原后端与第四步负责。</summary>
    public static class FertilityAbilityUtility
    {
        public const string AbilityName = "SSC_FertilityConception";
        public const int CooldownTicks = 7 * GenDate.TicksPerDay;
        public static AbilityDef Definition => DefDatabase<AbilityDef>.GetNamedSilentFail(AbilityName);
        // Job弱表只保存原命令的当前进程授权，不恢复待施放场景；成功冷却仍保存于原Ability。
        private static readonly ConditionalWeakTable<Job, Context> requests = new();

        /// <summary>原命令的进程内归属，不序列化；未成功的施法在读档后取消，不能重授旧请求权限。</summary>
        public sealed class Context
        {
            internal readonly Pawn Caster, Target;
            internal readonly CompSexSlaveTraining Comp;
            internal readonly object Token, TargetToken;
            internal readonly CompSexSlaveTraining TargetComp;
            internal readonly Hediff_SSCUterusDevelopment Uterus;
            internal readonly Ability Ability;
            internal readonly Job Job;
            internal readonly int JobId;

            /// <summary>仅在选定命令时捕获双方人格和原身体；开始／完成／读档不得为旧命令重捕获。</summary>
            internal Context(Pawn caster, Pawn target, Ability ability, Job job)
            {
                Job = job; JobId = job.loadID;
                Caster = caster; Target = target; Ability = ability;
                Comp = caster?.TryGetComp<CompSexSlaveTraining>();
                TargetComp = target?.TryGetComp<CompSexSlaveTraining>();
                Token = SSCPersonalityRuntimeUtility.Capture(caster);
                TargetToken = SSCPersonalityRuntimeUtility.Capture(target);
                Uterus = SSCUterusDevelopmentUtility.Find(caster);
            }
        }

        /// <summary>原选取时登记，替换对象池遗留键；loadID同时使旧上下文失效。</summary>
        internal static void Register(Job job, Ability ability, Pawn target)
        { requests.Remove(job); requests.Add(job, new Context(ability.pawn, target, ability, job)); }

        /// <summary>只读取原Job的凭据，不为未登记或读档任务重新Capture。</summary>
        internal static Context Request(Job job) => job != null && requests.TryGetValue(job, out var c) ? c : null;

        /// <summary>人格、组件、身体、实际技能与任务世代须全部属于原提交。</summary>
        internal static bool IsCurrent(Context c) => c != null && c.Caster?.TryGetComp<CompSexSlaveTraining>() == c.Comp &&
            c.Target != null && c.Target.TryGetComp<CompSexSlaveTraining>() == c.TargetComp &&
            SSCPersonalityRuntimeUtility.IsCurrent(c.Target, c.TargetToken) && !SSCPersonalityRuntimeUtility.IsMutating(c.Target) &&
            c.Comp != null && SSCPersonalityRuntimeUtility.IsCurrent(c.Caster, c.Token) && !SSCPersonalityRuntimeUtility.IsMutating(c.Caster) &&
            ReferenceEquals(SSCUterusDevelopmentUtility.Find(c.Caster), c.Uterus) && c.Uterus != null &&
            c.Caster.abilities?.GetAbility(Definition) == c.Ability && c.Job.loadID == c.JobId &&
            c.Job.ability == c.Ability && c.Job.GetTarget(TargetIndex.A).Pawn == c.Target;

        /// <summary>持有与可用分开；孕期不移除Ability，不用自然双人受孕筛选排除对象。</summary>
        public static bool CanUse(Pawn p, out string reason)
        {
            reason = "SSC_FertilitySkill_Unavailable";
            if (!SSCSceneHookAvailability.SharedReady || !SSCSceneHookAvailability.DriverReady(typeof(JobDriver_FertilityConception))) return false;
            if (p == null || p.Dead || p.Destroyed || !p.Spawned || p.abilities == null || SSCPersonalityRuntimeUtility.IsMutating(p)) return false;
            if (!FertilitySpecializationUtility.HasFinalState(p) || !FertilitySpecializationUtility.MeetsConditions(p, out _)) return false;
            if (!ModsConfig.BiotechActive) { reason = "SSC_FertilitySkill_Biotech"; return false; }
            if (SSCUterusDevelopmentUtility.Find(p)?.FertilityEnabled != true) { reason = "SSC_FertilitySkill_Disabled"; return false; }
            if (SSCFertilityPreconceptionUtility.HasPregnancyOrLabor(p)) { reason = "SSC_FertilitySkill_Pregnant"; return false; }
            // 只保留施法者的实际器官及明确绝育前置；目标的性别、器官及不育均不参与此查询。
            if (p.health.hediffSet.HasHediffPreventsPregnancy() || p.SterileGenes() ||
                !p.health.hediffSet.hediffs.Any(h => h.pawn == p && TrainingExpUtility.IsPresentPart(p, h.Part) && Genital_Helper.is_vagina(h)))
            { reason = "SSC_FertilitySkill_Body"; return false; }
            reason = null; return true;
        }
        /// <summary>同地图全图选取；实际接近由原版GotoThing负责，不能把远端可选等同远端可施放。</summary>
        public static bool CanTarget(Pawn caster, Pawn target, out string reason)
        {
            if (!CanPair(caster, target, out reason)) return false;
            reason = AnimalBusyReason(target, checkWork: true);
            return reason == null;
        }

        private static bool CanPair(Pawn caster, Pawn target, out string reason)
        {
            if (!CanUse(caster, out reason)) return false;
            reason = "SSC_FertilitySkill_Target";
            if (target == null || target == caster || target.Dead || target.Destroyed || !target.Spawned || target.Map != caster.Map)
                return false;
            if (target.RaceProps.Animal)
            {
                // 资格只用于终极孕母的这次主动技能。普通动物和欲兽均可，不要求玩家控制权，
                // 不用类人的 18 岁门槛。保留原版成年与 RJW 种族自身的成熟条件。
                if (target.kindDef == null || target.jobs == null || target.ageTracker?.Adult != true ||
                    target.Faction?.HostileTo(caster.Faction) == true || target.GetRJWPawnData() == null ||
                    !xxx.can_do_loving(target)) return false;
                // Limited 的生育增强器要求只在此处豁免。禁用和未知模式均不放行，
                // 不写 RJW 设置，也不修改自然受孕的 BeastialPregnancyPossible。
                if (!xxx.can_do_animalsex(caster, target) || RJWPregnancySettings.bestial_pregnancy is not
                    (RJWPregnancySettings.BestialPregnancy.Limited or RJWPregnancySettings.BestialPregnancy.Unlimited))
                { reason = "SSC_FertilitySkill_AnimalDisabled"; return false; }
            }
            else if (!SSCCultureGenderUtility.IsAdult(target)) return false;
            if (target.HostileTo(caster) || caster.HostileTo(target)) return false;
            reason = null; return true;
        }
        /// <summary>只在选取和接管前检查当前工作。接管成功后的专属受方本身就是 RJW 任务，
        /// 再把它当作外来的工作检查会使一次正常的结算永远失败。</summary>
        internal static bool WorkInterruptible(Pawn target) => target.jobs != null &&
            target.jobs.curDriver is not JobDriver_Sex && !target.jobs.jobQueue.Any() &&
            target.CurJob?.playerForced != true && target.CurJob?.def.forceCompleteBeforeNextJob != true &&
            target.jobs.IsCurrentJobPlayerInterruptible();

        // 征召和转移状态可在场景中变化，故即便已安装本场受方，也要在提交前重新检查。
        // 顺序优先给出可操作的原因，例如牵引可能同时产生一个不可中断的工作。
        internal static string AnimalBusyReason(Pawn target, bool checkWork)
        {
            if (!target.RaceProps.Animal) return null;
            if (target.Drafted) return "SSC_FertilitySkill_AnimalDrafted";
            if (target.roping?.IsRoped == true) return "SSC_FertilitySkill_AnimalRoped";
            if (target.IsFormingCaravan()) return "SSC_FertilitySkill_AnimalCaravan";
            if (PawnUtility.IsExitingMap(target)) return "SSC_FertilitySkill_AnimalLeaving";
            return checkWork && !WorkInterruptible(target) ? "SSC_FertilitySkill_AnimalBusy" : null;
        }

        /// <summary>接触距离只约束开场和结算。接管前的任务检查由驱动单独执行。</summary>
        internal static bool CanApply(Pawn caster, Pawn target) => CanPair(caster, target, out _) &&
            caster.CanReachImmediate(target, PathEndMode.Touch);

        /// <summary>有终极成果就保留技能；失去身体资格只由CanCast禁用。</summary>
        public static void Maintain(Pawn p)
        {
            if (Scribe.mode != LoadSaveMode.Inactive && Scribe.mode != LoadSaveMode.PostLoadInit) return;
            var def = Definition;
            if (def == null || p?.abilities == null) return;
            if (!FertilitySpecializationUtility.HasFinalState(p)) { Remove(p); return; }
            if (p.abilities.GetAbility(def) == null) p.abilities.GainAbility(def);
        }
        /// <summary>只撤销本技能，不调整其他技能、妊娠或绑定。</summary>
        public static void Remove(Pawn p) { if (Definition != null) p?.abilities?.RemoveAbility(Definition); }
        /// <summary>凝胶携带绝对结束时间，存放加工期间仍流逝；活体权威仍是原版Ability。</summary>
        public static int CaptureCooldown(Pawn p)
        {
            if (!FertilitySpecializationUtility.HasFinalState(p)) return 0;
            int remaining = Definition == null ? 0 : p?.abilities?.GetAbility(Definition)?.CooldownTicksRemaining ?? 0;
            return remaining > 0 ? Find.TickManager.TicksGame + remaining : 0;
        }
        /// <summary>植入时立即授予并恢复原截止时间；身体失格不清除该冷却。</summary>
        public static void RestoreCooldown(Pawn p, int deadline)
        {
            Maintain(p);
            var ability = Definition == null ? null : p?.abilities?.GetAbility(Definition);
            if (ability == null) return;
            int remaining = Math.Max(0, deadline - Find.TickManager.TicksGame);
            if (remaining > 0) ability.StartCooldown(remaining); else ability.ResetCooldown();
        }
    }
}
