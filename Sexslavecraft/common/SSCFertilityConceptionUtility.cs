// AI 辅助生成
using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using rjw;
using Verse;
using static SexSlaveCraft.FertilityAbilityUtility;
using Parent = rjw.Hediff_BasePregnancy.DnaGivingParent;

namespace SexSlaveCraft
{
    /// <summary>负责一次已完成技能的建孕提交。技能冷却仍由原 Ability 管理，孕期和后代归原生后端。</summary>
    internal static class SSCFertilityConceptionUtility
    {
        // 初始化会同步触发健康、生成和其他模组回调。只在调用栈内防止同一施法者重复提交。
        private static readonly HashSet<Pawn> submitting = new();

        private enum Backend { Vanilla, RjwHumanlike, RjwBestial, CycleMultiple }

        // 周期组件的归属与最终使用的妊娠类型相互独立。这里只在一次提交内传递决定，
        // 不写入存档，也不把设置或角色缓存在后续施法中。
        private readonly record struct Plan(Backend Kind, Parent Source, SSCFertilityCycle Cycle);

        private static Plan ResolvePlan(Context c, SSCOffspringSpeciesSource species)
        {
            var cycle = SSCFertilityCycle.Resolve(c.Caster);
            // 多重妊娠自行逐卵决定物种，Initialize 的亲代参数不会参与选种。
            if (cycle?.Source == SSCFertilityCycle.Mode.MultiplePregnancy)
                return new Plan(Backend.CycleMultiple, Parent.Mother, cycle);

            // 未启用周期和 BaseRJW 均跟随 RJW 的开关（已含 DLC 检查）。
            // 原版类人直到生成后代时才读物种预设，不提前消耗遗传随机数。
            bool native = cycle?.Source == SSCFertilityCycle.Mode.Biotech || RJWPregnancySettings.UseVanillaPregnancy;
            bool animal = c.Target.RaceProps.Animal;
            if (native && !animal) return new Plan(Backend.Vanilla, Parent.Mother, cycle);

            Parent source = species switch
            {
                SSCOffspringSpeciesSource.Self => Parent.Mother,
                SSCOffspringSpeciesSource.Partner => Parent.Father,
                _ => Hediff_BasePregnancy.SelectDnaGivingParent(c.Caster, c.Target)
            };
            // 动物来源的后代必须由 RJW 兽类妊娠承载。沿用刚刚选中的来源，避免分流后重抽。
            if (native && source == Parent.Mother) return new Plan(Backend.Vanilla, source, cycle);
            return new Plan(animal ? Backend.RjwBestial : Backend.RjwHumanlike, source, cycle);
        }

        /// <summary>正常完成后才决定物种。选择预览、任务重检和进行中的场景均不掷 RJW 遗传随机数。</summary>
        internal static bool TryConceive(Context c)
        {
            if (!IsCurrent(c) || c.Ability is not Ability_FertilityConception { Submitting: true } ||
                !CanApply(c.Caster, c.Target) || !submitting.Add(c.Caster)) return false;
            try
            {
                if (!SSCFertilityPreconceptionUtility.TryGetApplicableSettings(c.Caster, out var settings)) return false;
                var plan = ResolvePlan(c, settings.SpeciesSource);
                // 周期和遗传查询可能经过外部回调。只在最后一次验证通过后进入唯一后端。
                if (!IsCurrent(c) || !CanApply(c.Caster, c.Target) || AnimalBusyReason(c.Target, false) != null) return false;
                Hediff result = plan.Kind == Backend.Vanilla ? CreateNative(c) : CreateRjw(c, plan);
                if (result == null) return false;
                plan.Cycle?.Attach(result, c.Target);
                return true;
            }
            finally { submitting.Remove(c.Caster); }
        }

        // 显式提供遗传母方。即使健康通知在挂载后抛错，仍能通过真实双亲确认原版结果。
        private static Hediff_Pregnant CreateNative(Context c)
        {
            try { PregnancyHelper.StartVanillaPregnancy(c.Caster, c.Target, geneticMother: c.Caster); }
            catch (Exception ex) { Log.Warning("[SSC] Fertility conception callback: " + ex.GetType().Name); }
            return c.Caster.health.hediffSet.hediffs.OfType<Hediff_Pregnant>()
                .FirstOrDefault(h => h.Mother == c.Caster && h.Father == c.Target);
        }

        /// <summary>
        /// 三种 RJW 派生类共用 Initialize，依次挂载、预生成、计算孕期。月经多重妊娠与
        /// RJW 类人共用 RJW_pregnancy 定义，需按实际类型构造。兽类模式沿用独立定义。
        /// 不再调用 AddPregnancyHediff，避免重抽亲代及重新施加自然受孕的 Limited 门槛。
        /// </summary>
        private static Hediff_BasePregnancy CreateRjw(Context c, Plan plan)
        {
            var mother = c.Caster;
            bool beast = plan.Kind == Backend.RjwBestial;
            var def = DefDatabase<HediffDef>.GetNamedSilentFail(beast ? "RJW_pregnancy_beast" : "RJW_pregnancy");
            if (def == null) return null;
            Hediff_BasePregnancy pregnancy = null;
            try
            {
                var torso = mother.RaceProps.body.AllParts.FirstOrDefault(p => p.def.defName == "Torso");
                pregnancy = plan.Kind switch
                {
                    Backend.CycleMultiple => plan.Cycle.MakeMultiple(def, mother, torso),
                    Backend.RjwBestial => HediffHelper.MakeHediff<Hediff_BestialPregnancy>(def, mother, torso),
                    Backend.RjwHumanlike => HediffHelper.MakeHediff<Hediff_HumanlikePregnancy>(def, mother, torso),
                    _ => throw new InvalidOperationException("Expected an RJW pregnancy type")
                };
                pregnancy.Initialize(mother, c.Target, plan.Source);
            }
            catch (Exception ex) { Log.Warning($"[SSC] Pregnancy initialization: {ex}"); }
            if (pregnancy == null) return null;
            // 后置通知也可能抛错。以实际挂载的精确实例、双亲、活胎和完整孕期为准。
            if (pregnancy.pawn == mother && mother.health.hediffSet.hediffs.Contains(pregnancy) &&
                pregnancy.father == c.Target && pregnancy.babies is { Count: > 0 } &&
                pregnancy.babies.All(b => IsUnplaced(b, c) && !b.Destroyed && !b.Dead) &&
                float.IsFinite(pregnancy.p_start_tick) && float.IsFinite(pregnancy.p_end_tick) &&
                pregnancy.p_end_tick > pregnancy.p_start_tick) return pregnancy;

            Rollback(c, pregnancy);
            return null;
        }

        // 未 Spawn 的个体也可能已被放入容器或作为世界角色交给远行队。此处绝不能按
        // “不在地图上”推断其仍归本次妊娠所有，也不能处理被错误写入列表的任何一方亲代。
        private static bool IsUnplaced(Pawn baby, Context c) => baby != null && baby != c.Caster && baby != c.Target &&
            !baby.Discarded && !baby.Spawned && baby.holdingOwner == null &&
            !Find.WorldPawns.Contains(baby) && !Find.WorldPawns.IsBeingDiscarded(baby);

        /// <summary>只回收本次失败实例仍持有的未出生个体。每只的外部回调都可能移动下一只，
        /// 因此快照只用于遍历，提交原版丢弃流程前仍检查当前归属。单只异常不阻断同胎清理。</summary>
        private static void Rollback(Context c, Hediff_BasePregnancy pregnancy)
        {
            bool StillOwned(Pawn baby) => pregnancy.pawn == c.Caster && pregnancy.babies?.Contains(baby) == true &&
                IsUnplaced(baby, c);
            try
            {
                if (pregnancy.babies == null) return;
                foreach (Pawn baby in pregnancy.babies.ToArray())
                {
                    try
                    {
                        if (!StillOwned(baby)) continue;
                        // 1.7 直接 Destroy 会尝试把未登记的 Pawn 送入 WorldPawns。
                        // Discard 模式先标记正在丢弃，阻止 Destroy 再次登记，即使回调抛错
                        // 原版也会在 finally 中释放标记，不会污染下一只的回收。
                        Find.WorldPawns.PassToWorld(baby, PawnDiscardDecideMode.Discard);
                    }
                    catch (Exception ex) { Log.Warning($"[SSC] Pregnancy cleanup: {ex}"); }
                }
            }
            finally
            {
                // 不调用流产或分娩逻辑，避免再次遍历整胎。其他回调新挂载的同 Def 记录保留。
                if (pregnancy.pawn == c.Caster && c.Caster.health.hediffSet.hediffs.Contains(pregnancy))
                    c.Caster.health.RemoveHediff(pregnancy);
            }
        }
    }
}
