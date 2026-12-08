// AI 辅助生成
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace SexSlaveCraft
{
    internal static class SSCMaintenanceApparelAcquisition
    {
        internal static bool IsDisabled(ThingDef def)
            => def?.defName is "Apparel_BulletproofSuit" or "Apparel_EFOutfit";
    }

    [HarmonyPatch(typeof(ThingSetMakerUtility), nameof(ThingSetMakerUtility.CanGenerate))]
    internal static class Harmony_MaintenanceApparelLoot
    {
        [HarmonyPostfix]
        private static void Postfix(ThingDef thingDef, ref bool __result)
        {
            if (SSCMaintenanceApparelAcquisition.IsDisabled(thingDef)) __result = false;
        }
    }

    [HarmonyPatch(typeof(Bill_Production), nameof(Bill_Production.ShouldDoNow))]
    internal static class Harmony_MaintenanceApparelBill
    {
        [HarmonyPrefix]
        private static bool Prefix(Bill_Production __instance, ref bool __result)
        {
            if (!SSCMaintenanceApparelAcquisition.IsDisabled(__instance.recipe?.ProducedThingDef)) return true;
            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(JobDriver_DoBill), "MakeNewToils")]
    internal static class Harmony_MaintenanceApparelBillJob
    {
        [HarmonyPrefix]
        private static void Prefix(JobDriver_DoBill __instance)
        {
            // 旧档中已派发的任务可以直接恢复驱动，需在耗料前停止。
            if (SSCMaintenanceApparelAcquisition.IsDisabled(__instance.job?.bill?.recipe?.ProducedThingDef))
                __instance.AddEndCondition(() => JobCondition.Incompletable);
        }
    }
}
