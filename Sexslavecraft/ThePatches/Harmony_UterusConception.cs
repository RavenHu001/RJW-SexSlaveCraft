// AI 辅助生成
using System;
using HarmonyLib;
using RimWorld;
using rjw;
using Verse;
using static SexSlaveCraft.SSCUterusDevelopmentUtility;

namespace SexSlaveCraft
{
    /// <summary>
    /// 原版 PregnancyChanceForPawn 已经读取受 fertilityFactor 影响的 Fertility。
    /// RJW 不走原版妊娠时会单独计算生殖能力。只在该能力完成部位、基因及 Hediff 叠加后
    /// 收紧最终值，避免其他来源的正偏移把零值抬高。不要给子宫添加 setMax 为零的 capMod，
    /// Luxandra 生育脉冲会将这类 Hediff 当作避孕措施清除，连带丢失身体培养记录。
    /// </summary>
    [HarmonyPatch(typeof(PawnCapacityUtility), nameof(PawnCapacityUtility.CalculateCapacityLevel))]
    internal static class Harmony_UterusReproduction
    {
        internal static void Postfix(HediffSet __0, PawnCapacityDef __1, ref float __result)
        {
            // 所有身体能力共用此路径。先按 Def 排除无关项，避免初始化 RJW 的全局 xxx 或遍历健康列表。
            if (__result > 0f && __1?.defName == "RJW_Fertility" && BlocksConception(__0?.pawn))
                __result = 0f;
        }
    }

    /// <summary>
    /// 常规受孕入口只否决本应通过的母体。保留 RJW 对配偶、物种、部位及配置的全部拒绝。
    /// 不拦截 AddPregnancyHediff 或健康列表写入，避免打断已有妊娠恢复、分娩与外部调用者的后续初始化。
    /// </summary>
    [HarmonyPatch(typeof(PregnancyHelper), nameof(PregnancyHelper.CanImpregnate))]
    internal static class Harmony_UterusCanImpregnate
    {
        internal static void Postfix(Pawn __1, ref bool __result)
        {
            if (__result && BlocksConception(__1)) __result = false;
        }
    }

    internal static class SSCUterusConception
    {
        /// <summary>
        /// 周期是可选依赖，独立于孕母技能的预生成和出生适配。预检完整签名后再安装，
        /// 某个接口变更时只撤回本组，不影响原版生育因子、RJW 或 Luxandra 的独立入口。
        /// </summary>
        internal static bool RegisterCycle(Harmony harmony) =>
            SSCOptionalPatchGroup.Install(harmony, "Uterus cycle conception", () =>
            {
                var cycle = AccessTools.TypeByName("RJW_Menstruation.HediffComp_Menstruation");
                if (cycle == null) return null;
                if (!typeof(HediffComp).IsAssignableFrom(cycle)) throw new InvalidOperationException(cycle.FullName);
                return new[]
                {
                    (SSCOptionalPatchGroup.RequireTarget(cycle, "FertilizationCheck", typeof(void), false),
                        typeof(CycleFertilization), HarmonyPatchType.Prefix),
                    (SSCOptionalPatchGroup.RequireTarget(cycle, "InterspeciesImplantFactor", typeof(float), false, typeof(Pawn)),
                        typeof(CycleImplantation), HarmonyPatchType.Postfix)
                };
            });

        internal static class CycleFertilization
        {
            // 在遍历未受精卵前退出。脉冲替换的是更内层的 Fertilize，因而不会抢先选择父体、
            // 增加受精计数或写入卵子。外层的周期推进和 EggDecay 仍然正常执行。
            internal static bool Prefix(HediffComp __instance) => !BlocksConception(__instance.parent?.pawn);
        }

        internal static class CycleImplantation
        {
            // 关闭前可能已有受精卵。Implant 对同种、跨种都要乘这个因子，三种妊娠来源在此后才分流。
            // 脉冲可通过前缀跳过原方法并强制返回正值，后置检查仍能令本次着床失败，交由周期处理到期卵子。
            // 不改公共 ImplantChance，避免 ShouldBeInfertile 误切换整个周期并清空尚未到期的卵子。
            // 不写概率缓存、不改 Pregnancy 引用，重新开放后直接沿用当时的倍率。
            internal static void Postfix(HediffComp __instance, ref float __result)
            {
                if (BlocksConception(__instance.parent?.pawn)) __result = 0f;
            }
        }
    }
}
