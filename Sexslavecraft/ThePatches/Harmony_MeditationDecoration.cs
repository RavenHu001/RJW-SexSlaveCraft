// AI 辅助生成：在原版实际冥想步骤的起止处挂卸装饰效果。
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace SexSlaveCraft
{
    [HarmonyPatch]
    internal static class SSCMeditationToilPatch
    {
        // 原版会回收 Toil 实例，以任务驱动为键保留当次构建的步骤，用于地图加载时识别恢复位置。
        private static readonly ConditionalWeakTable<JobDriver_Meditate, Toil> meditationToils = new();
        private static readonly Func<JobDriver, Toil> currentToil = AccessTools.MethodDelegate<Func<JobDriver, Toil>>(
            AccessTools.PropertyGetter(typeof(JobDriver), "CurToil"));

        private static IEnumerable<MethodBase> TargetMethods()
        {
            // 普通冥想和冥想祈祷共用基类驱动，王座冥想重写步骤生成。
            yield return AccessTools.DeclaredMethod(typeof(JobDriver_Meditate), "MakeNewToils");
            yield return AccessTools.DeclaredMethod(typeof(JobDriver_Reign), "MakeNewToils");
        }

        private static void Postfix(JobDriver_Meditate __instance, ref IEnumerable<Toil> __result) =>
            __result = AttachToMeditation(__instance, __result);

        internal static bool IsMeditating(JobDriver_Meditate driver) =>
            meditationToils.TryGetValue(driver, out Toil meditation) && currentToil(driver) == meditation;

        private static IEnumerable<Toil> AttachToMeditation(JobDriver_Meditate driver, IEnumerable<Toil> toils)
        {
            meditationToils.Remove(driver);
            foreach (Toil toil in toils)
            {
                // 两个原版驱动都用任务的 joyDuration 标记真正冥想的 Delay 步骤，赶路步骤使用到达条件。
                if (toil.defaultCompleteMode == ToilCompleteMode.Delay && toil.defaultDuration == driver.job.def.joyDuration &&
                    !meditationToils.TryGetValue(driver, out _))
                {
                    meditationToils.Add(driver, toil);
                    toil.AddPreInitAction(() => driver.pawn.Map?.GetComponent<MapComponent_SSCMeditationDecorations>()?.Begin(driver));
                    toil.AddFinishAction(() => driver.pawn.Map?.GetComponent<MapComponent_SSCMeditationDecorations>()?.End(driver));
                }
                yield return toil;
            }
        }
    }

    [HarmonyPatch(typeof(Thing), nameof(Thing.Position), MethodType.Setter)]
    internal static class SSCMeditationPositionPatch
    {
        private static void Postfix(Thing __instance)
        {
            // 两类设施共用原有位置回调。照灯对任何任务生效，冥想则只需刷新已进入冥想任务的角色。
            // 传送可能保留原任务，因此不能只靠任务起止更新覆盖。
            if (__instance is not Pawn { Spawned: true } pawn) return;
            MapComponent_SSCCrystalLamps.PositionChanged(pawn);
            if (pawn.jobs?.curDriver is JobDriver_Meditate)
                pawn.Map?.GetComponent<MapComponent_SSCMeditationDecorations>()?.RefreshRegisteredPawn(pawn);
        }
    }
}
