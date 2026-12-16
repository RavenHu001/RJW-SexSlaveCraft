using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace SexSlaveCraft
{
    // 两个衰减倍率已由原版从 CurStage.statFactors 生成。只补充没有对应角色属性的剂量和爆发许可。
    [HarmonyPatch(typeof(HediffStatsUtility), nameof(HediffStatsUtility.SpecialDisplayStats))]
    internal static class Harmony_CrystalCollarDisplay
    {
        // 悬停和项圈实例信息页都经过此入口。无实例的定义预览没有佩戴者，不展示主动剂量或许可。
        internal static void Postfix(Hediff instance, ref IEnumerable<StatDrawEntry> __result)
        {
            if (instance is not Hediff_SSCApparelEffect effect) return;
            // 只认这条穿戴状态绑定的实物，旧记录不能借用刚换入的项圈。项链仍由原版展示固定倍率。
            var source = effect.TryGetComp<HediffComp_SSCCrystalFacility>();
            if (source?.props is not HediffCompProperties_SSCCrystalFacility { requiresActiveHypnosis: true } dose ||
                source.WornCollar() is not { } collar)
                return;

            __result = __result.Concat(Effects(collar, effect.pawn, dose.hypnosisPerBatch));
        }

        private static IEnumerable<StatDrawEntry> Effects(CompSSCCrystalCollar collar, Pawn wearer, float perBatch)
        {
            // 开关随实物保存，主动施加还要看当前佩戴者是否免疫。爆发许可不代表已经发作。
            string hypnosis;
            if (!collar.ActiveHypnosis) hypnosis = "SSC_Collar_HypnosisOff".Translate();
            else if (!SSCCorruptionGelEffectUtility.CanReceive(wearer)) hypnosis = "SSC_Collar_HypnosisImmune".Translate();
            else hypnosis = "SSC_Collar_HypnosisRate".Translate(HediffComp_SSCHypnosisDecay.HourlyDose(perBatch).ToString("0.##%"));

            yield return new StatDrawEntry(StatCategoryDefOf.CapacityEffects, "SSC_Collar_Hypnosis_Label".Translate(),
                hypnosis, "SSC_Collar_Hypnosis_Tip".Translate(), 4069);
            yield return new StatDrawEntry(StatCategoryDefOf.CapacityEffects, "SSC_Collar_Breakdown".Translate(),
                (collar.AllowBreakdown ? "SSC_Collar_BreakdownAllowed" : "SSC_Collar_BreakdownBlocked").Translate(),
                "SSC_Collar_AllowBreakdown_Tip".Translate(), 4068);
        }
    }
}
