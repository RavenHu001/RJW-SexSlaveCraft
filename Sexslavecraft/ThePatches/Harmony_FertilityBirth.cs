// AI 辅助生成：实际出生结果旁路结算，外围范围合并HAR递归与月经出生循环。
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;

namespace SexSlaveCraft
{
    [HarmonyPatch]
    internal static class Harmony_FertilityNativeBirth
    {
        // 前置按名字接收分娩对象与父方。与生成改写共用预检，防止接口改名时只装上一侧。
        internal static MethodBase TargetMethod() => SSCFertilityGenerationPatches.NativeTarget();
        internal static bool Prepare() => TargetMethod() != null;

        /// <summary>原版真实出生参数提供临时亲代与原人格凭据，不固定受孕时资格。</summary>
        internal static void Prefix(Thing birtherThing, Pawn father, out SSCFertilityBirthUtility.Scope __state)
            => __state = SSCFertilityBirthUtility.Begin(birtherThing as Pawn, father, true);
        /// <summary>只认原出生实际执行后的活Pawn结果；Corpse及被替代跳过的调用不纳入。</summary>
        internal static void Postfix(Thing __result, bool __runOriginal, SSCFertilityBirthUtility.Scope __state)
        {
            if (__runOriginal) __state?.Observe(__result as Pawn);
        }
        /// <summary>正常与异常退出都释放；沿原异常返回，不吞掉出生失败。</summary>
        internal static Exception Finalizer(Exception __exception, SSCFertilityBirthUtility.Scope __state)
        { __state?.Finish(__exception); return __exception; }
    }

    [HarmonyPatch(typeof(Hediff_LaborPushing), nameof(Hediff_LaborPushing.PreRemoved))]
    internal static class Harmony_FertilityLaborBirthScope
    {
        /// <summary>包住完整自然分娩，月经在里面循环调用多个出生结果时仍只结算一胎次。</summary>
        internal static void Prefix(Hediff_LaborPushing __instance, out SSCFertilityBirthUtility.Scope __state)
            => __state = SSCFertilityBirthUtility.Begin(__instance.pawn);
        /// <summary>外围出生结束后统一结算并释放，异常不补造完成。</summary>
        internal static Exception Finalizer(Exception __exception, SSCFertilityBirthUtility.Scope __state)
        { __state?.Finish(__exception); return __exception; }
    }

    [HarmonyPatch(typeof(RitualOutcomeEffectWorker_ChildBirth), nameof(RitualOutcomeEffectWorker_ChildBirth.Apply))]
    internal static class Harmony_FertilityRitualBirthScope
    {
        /// <summary>仪式独立发起时也建立整次范围；嵌套于自然分娩时复用其根汇总。</summary>
        internal static void Prefix(LordJob_Ritual jobRitual, out SSCFertilityBirthUtility.Scope __state)
            => __state = SSCFertilityBirthUtility.Begin(jobRitual?.assignments?.FirstAssignedPawn("mother"));
        /// <summary>仪式零结果或异常不发培养；恢复进入前的临时上下文。</summary>
        internal static Exception Finalizer(Exception __exception, SSCFertilityBirthUtility.Scope __state)
        { __state?.Finish(__exception); return __exception; }
    }

    [HarmonyPatch]
    internal static class Harmony_FertilityRjwBirth
    {
        // 两个具体实现各自循环放置后代。只包装它们内部的调用，不在原版全局孵化入口
        // 上打补丁，也不遍历 RJW 保存的 babies 列表（其中可能有未出生或被替换的个体）。
        internal static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(rjw.Hediff_HumanlikePregnancy), nameof(rjw.Hediff_HumanlikePregnancy.GiveBirth));
            yield return AccessTools.DeclaredMethod(typeof(rjw.Hediff_BestialPregnancy), nameof(rjw.Hediff_BestialPregnancy.GiveBirth));
        }

        /// <summary>
        /// 同一兽类妊娠入口也处理普通动物生产。只有类人怀胎者需要记录本次分娩，
        /// 兽类路径只接入后代印记，即使实际生下类人也不额外开启原有的分娩培养。
        /// </summary>
        internal static void Prefix(rjw.Hediff_BasePregnancy __instance, out SSCFertilityBirthUtility.Scope __state)
            => __state = __instance.pawn?.RaceProps?.Humanlike == true
                ? SSCFertilityBirthUtility.Begin(__instance.pawn, __instance.father, true,
                    allowProgress: __instance is rjw.Hediff_HumanlikePregnancy)
                : null;
        /// <summary>克隆等前缀跳过原出生时没有活产记录；不据调用本身发放培养。</summary>
        internal static Exception Finalizer(Exception __exception, SSCFertilityBirthUtility.Scope __state)
        { __state?.Finish(__exception); return __exception; }

        /// <summary>原RJW忽略放置返回值；只在真实放置成功且婴儿存活后标记，不改原返回与分娩处理。</summary>
        internal static bool Spawn(Pawn baby, Thing mother, IntVec3? positionOverride)
        {
            bool success = PawnUtility.TrySpawnHatchedOrBornPawn(baby, mother, positionOverride);
            if (success) SSCFertilityBirthUtility.Observe(mother as Pawn, baby);
            return success;
        }

        /// <summary>保留原放置结果及后续亲缘、训练与产后处理。某一路径失配时保留该方法的原始 IL。</summary>
        internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            var codes = instructions.ToList();
            var original = AccessTools.Method(typeof(PawnUtility), nameof(PawnUtility.TrySpawnHatchedOrBornPawn));
            if (codes.Count(c => c.Calls(original)) != 1)
            {
                Log.Error($"[SSC] {__originalMethod.DeclaringType} 出生放置调用不唯一，保留原分娩，跳过活产结算。");
                return codes;
            }
            foreach (var code in codes)
                if (code.Calls(original)) { code.opcode = OpCodes.Call; code.operand = AccessTools.Method(typeof(Harmony_FertilityRjwBirth), nameof(Spawn)); }
            return codes;
        }
    }
}
