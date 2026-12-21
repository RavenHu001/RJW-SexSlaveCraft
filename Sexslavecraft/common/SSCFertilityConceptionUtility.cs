// AI 辅助生成
using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using rjw;
using Verse;
using static SexSlaveCraft.FertilityAbilityUtility;

namespace SexSlaveCraft
{
    /// <summary>负责一次已完成技能的建孕提交。技能冷却仍由原 Ability 管理，孕期和后代归原生后端。</summary>
    internal static class SSCFertilityConceptionUtility
    {
        // 初始化会同步触发健康、生成和其他模组回调。只在调用栈内防止同一施法者重复提交。
        private static readonly HashSet<Pawn> submitting = new();

        /// <summary>正常完成后才决定物种。选择预览、任务重检和进行中的场景均不掷 RJW 遗传随机数。</summary>
        internal static bool TryConceive(Context c)
        {
            if (!IsCurrent(c) || c.Ability is not Ability_FertilityConception { Submitting: true } ||
                !CanApply(c.Caster, c.Target) || !submitting.Add(c.Caster)) return false;
            try
            {
                if (c.Target.RaceProps.Animal)
                {
                    if (!SSCFertilityPreconceptionUtility.TryGetApplicableSettings(c.Caster, out var settings))
                        return false;
                    var source = settings.SpeciesSource switch
                    {
                        SSCOffspringSpeciesSource.Self => Hediff_BasePregnancy.DnaGivingParent.Mother,
                        SSCOffspringSpeciesSource.Partner => Hediff_BasePregnancy.DnaGivingParent.Father,
                        _ => Hediff_BasePregnancy.SelectDnaGivingParent(c.Caster, c.Target)
                    };
                    // 与 RJW AddPregnancyHediff 的分流保持一致。该方法会重新检查 Limited 并
                    // 再抽一次亲代，所以在技能内直接使用它下游的两个入口。原版妊娠要显式
                    // 传入遗传母方，否则不能按下面的双亲校验确认成功。
                    if (!IsCurrent(c) || !CanApply(c.Caster, c.Target) || AnimalBusyReason(c.Target, false) != null) return false;
                    if (source != Hediff_BasePregnancy.DnaGivingParent.Mother || !RJWPregnancySettings.UseVanillaPregnancy)
                        return TryAnimalPregnancy(c, source);
                }
                // 类人目标保持原有路径。即使后置通知抛异常，也按实际落地的双亲记录决定冷却。
                try { PregnancyHelper.StartVanillaPregnancy(c.Caster, c.Target, geneticMother: c.Caster); }
                catch (Exception ex) { Log.Warning("[SSC] Fertility conception callback: " + ex.GetType().Name); }
                return c.Caster.health.hediffSet.hediffs.OfType<HediffWithParents>().Any(h =>
                    h is Hediff_Pregnant && h.Mother == c.Caster && h.Father == c.Target);
            }
            finally { submitting.Remove(c.Caster); }
        }

        /// <summary>
        /// RJW Create 的 Initialize 先挂载、再预生成后代、最后写入孕期。提前持有本次实例，
        /// 避免生成回调抛错后按 Def 误删其他模组刚加入的妊娠。具体遗传、胎数、特殊混血
        /// 和孕期都交给原生 Initialize，SSC 不复制生成循环或保存第二份孕次数据。
        /// </summary>
        private static bool TryAnimalPregnancy(Context c, Hediff_BasePregnancy.DnaGivingParent source)
        {
            var mother = c.Caster;
            var def = DefDatabase<HediffDef>.GetNamedSilentFail("RJW_pregnancy_beast");
            if (def == null) return false;
            Hediff_BestialPregnancy pregnancy = null;
            try
            {
                var torso = mother.RaceProps.body.AllParts.FirstOrDefault(p => p.def.defName == "Torso");
                pregnancy = HediffHelper.MakeHediff<Hediff_BestialPregnancy>(def, mother, torso);
                pregnancy.Initialize(mother, c.Target, source);
            }
            catch (Exception ex) { Log.Warning($"[SSC] Animal conception initialization: {ex}"); }
            if (pregnancy == null) return false;
            // 后置通知也可能抛错。以实际挂载的精确实例、双亲、活胎和完整孕期为准，
            // 避免已成功的妊娠免费，也避免把只有空壳或死胎的记录当作成功。
            if (pregnancy.pawn == mother && mother.health.hediffSet.hediffs.Contains(pregnancy) &&
                pregnancy.father == c.Target && pregnancy.babies is { Count: > 0 } &&
                pregnancy.babies.All(b => IsUnplaced(b, c) && !b.Destroyed && !b.Dead) &&
                float.IsFinite(pregnancy.p_start_tick) && float.IsFinite(pregnancy.p_end_tick) &&
                pregnancy.p_end_tick > pregnancy.p_start_tick) return true;

            Rollback(c, pregnancy);
            return false;
        }

        // 未 Spawn 的个体也可能已被放入容器或作为世界角色交给远行队。此处绝不能按
        // “不在地图上”推断其仍归本次妊娠所有，也不能处理被错误写入列表的任何一方亲代。
        private static bool IsUnplaced(Pawn baby, Context c) => baby != null && baby != c.Caster && baby != c.Target &&
            !baby.Discarded && !baby.Spawned && baby.holdingOwner == null &&
            !Find.WorldPawns.Contains(baby) && !Find.WorldPawns.IsBeingDiscarded(baby);

        /// <summary>只回收本次失败实例仍持有的未出生个体。每只的外部回调都可能移动下一只，
        /// 因此快照只用于遍历，提交原版丢弃流程前仍检查当前归属。单只异常不阻断同胎清理。</summary>
        private static void Rollback(Context c, Hediff_BestialPregnancy pregnancy)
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
                    catch (Exception ex) { Log.Warning($"[SSC] Animal conception cleanup: {ex}"); }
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
