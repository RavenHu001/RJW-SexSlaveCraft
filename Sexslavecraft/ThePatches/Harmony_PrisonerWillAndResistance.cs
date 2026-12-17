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
    internal static class Harmony_PrisonerWillAndResistance
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(InteractionWorker_RecruitAttempt), nameof(InteractionWorker_RecruitAttempt.Interacted));
            if (ModsConfig.IdeologyActive)
                yield return AccessTools.DeclaredMethod(typeof(InteractionWorker_EnslaveAttempt), nameof(InteractionWorker_EnslaveAttempt.Interacted));
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            var code = instructions.ToList();
            var negotiation = AccessTools.Field(typeof(StatDefOf), nameof(StatDefOf.NegotiationAbility));
            var getStat = AccessTools.DeclaredMethod(typeof(StatExtension), nameof(StatExtension.GetStatValue),
                new[] { typeof(Thing), typeof(StatDef), typeof(bool), typeof(int) });
            var matches = new List<int>();
            for (int i = 0; i + 4 < code.Count; i++)
            {
                if (code[i].opcode == OpCodes.Ldarg_1 && code[i + 1].LoadsField(negotiation) &&
                    code[i + 2].opcode == OpCodes.Ldc_I4_1 && code[i + 3].opcode == OpCodes.Ldc_I4_M1 &&
                    code[i + 4].Calls(getStat))
                    matches.Add(i + 5);
            }
            if (matches.Count != 1)
            {
                Log.WarningOnce($"[SSC] Could not find a unique prisoner loss calculation in {__originalMethod.DeclaringType?.Name}. Prisoner interaction will use its existing calculation.",
                    Gen.HashCombineInt(0x5353504C, __originalMethod.MetadataToken));
                return code;
            }

            // 两种互动都用监管者的谈判能力计算扣减。此时栈顶是该值，参数 2 是囚犯。
            // 只调整本次计算的局部值，后续裁剪、互动记录及招募／奴役判定仍由原版处理。
            code.Insert(matches[0], new CodeInstruction(OpCodes.Ldarg_2));
            code.Insert(matches[0] + 1, new CodeInstruction(OpCodes.Call,
                AccessTools.DeclaredMethod(typeof(Harmony_PrisonerWillAndResistance), nameof(ScaleNegotiation))));
            return code;
        }

        private static float ScaleNegotiation(float negotiation, Pawn recipient)
            => negotiation * WillReductionUtility.GetPrisonerLossFactor(recipient);
    }
}
