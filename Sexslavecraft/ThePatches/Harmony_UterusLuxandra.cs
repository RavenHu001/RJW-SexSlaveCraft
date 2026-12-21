// AI 辅助生成
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI.Group;
using static SexSlaveCraft.SSCUterusDevelopmentUtility;

namespace SexSlaveCraft
{
    /// <summary>
    /// Luxandra 2.3b 的两种受孕事件和虚空受孕仪式会跳过 CanImpregnate 直接建孕。
    /// 按各自的入口接入，不改变全局 IsPregnant，也不拦截 RJW 共用的建孕函数。
    /// 禁忌之恋读取 RJW_Fertility，侵体之暗直接检查原版 Fertility，其余周期路径由周期组负责。
    /// </summary>
    internal static class SSCUterusLuxandra
    {
        internal static void Register(Harmony harmony)
        {
            RegisterIncident(harmony, "DivineConception");
            RegisterIncident(harmony, "ForbiddenConception");
            RegisterRitual(harmony);
        }

        // 两个事件都有独立的可触发性检查和实际选人方法。分别预检并成对安装，
        // 防止所有候选都受限时事件仍占用一次触发，或选出禁育者后照发成功信件。
        internal static bool RegisterIncident(Harmony harmony, string incident) =>
            SSCOptionalPatchGroup.Install(harmony, "Uterus Luxandra " + incident, () =>
            {
                var worker = AccessTools.TypeByName("LuxandraLust.IncidentWorker_" + incident);
                if (worker == null) return null;
                return new[]
                {
                    (SSCOptionalPatchGroup.RequireTarget(worker, "CanFireNowSub", typeof(bool), false, typeof(IncidentParms)),
                        typeof(Candidates), HarmonyPatchType.Transpiler),
                    (SSCOptionalPatchGroup.RequireTarget(worker, "FindWomanTarget", typeof(Pawn), false, typeof(Map)),
                        typeof(Candidates), HarmonyPatchType.Transpiler)
                };
            });

        internal static class Candidates
        {
            // 只过滤事件已经按自己的资格规则筛出的新列表。原版地图名单、动物名单和
            // Luxandra 的年龄排序均保持原状，首选对象禁育时仍能自然选到下一名。
            internal static List<Pawn> Filter(List<Pawn> candidates)
            {
                candidates.RemoveAll(BlocksConception);
                return candidates;
            }

            internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var codes = instructions.ToList();
                var toList = ((Func<IEnumerable<Pawn>, List<Pawn>>)Enumerable.ToList).Method;
                int index = codes.FindIndex(code => code.Calls(toList));
                // 版本变化后出现第二个 Pawn 列表时无法推断用途。报告给可选补丁组，拒绝猜测。
                if (index < 0 || codes.FindIndex(index + 1, code => code.Calls(toList)) >= 0)
                {
                    SSCPatchRegistration.RewriteCheck.Report(typeof(Candidates), "Luxandra 受孕候选列表不唯一。");
                    return codes;
                }
                codes.Insert(index + 1, CodeInstruction.Call(typeof(Candidates), nameof(Filter)));
                return codes;
            }
        }

        internal static bool RegisterRitual(Harmony harmony) =>
            SSCOptionalPatchGroup.Install(harmony, "Uterus Luxandra void ritual", () =>
            {
                var role = AccessTools.TypeByName("LuxandraLust.PsychicRitualRoleDef_VoidImpregnationTarget");
                if (role == null) return null;
                var toil = role.Assembly.GetType("LuxandraLust.PsychicRitualToil_VoidImpregnation", true);
                // 用仪式本身的拒绝原因，保留原版 AnyEnum 的实际枚举类型及 Luxandra 的本地化提示。
                var reason = role.GetNestedType("VoidImpregnationTargetReason")
                    ?? throw new MissingMemberException(role.FullName, "VoidImpregnationTargetReason");
                RitualTarget.NotFertile = (AnyEnum)typeof(AnyEnum).GetMethod(nameof(AnyEnum.FromEnum))
                    .MakeGenericMethod(reason).Invoke(null, new[] { Enum.Parse(reason, "NotFertile") });
                return new[]
                {
                    (SSCOptionalPatchGroup.RequireTarget(role, "PawnCanDo", typeof(bool), false,
                        typeof(PsychicRitualRoleDef.Context), typeof(Pawn), typeof(TargetInfo), typeof(AnyEnum).MakeByRefType()),
                        typeof(RitualTarget), HarmonyPatchType.Postfix),
                    (SSCOptionalPatchGroup.RequireTarget(toil, "ApplyOutcome", typeof(void), false,
                        typeof(PsychicRitual), typeof(Pawn)), typeof(RitualOutcome), HarmonyPatchType.Prefix)
                };
            });

        internal static class RitualTarget
        {
            internal static AnyEnum NotFertile;
            internal static void Postfix(Pawn __1, ref AnyEnum __3, ref bool __result)
            {
                if (!__result || !BlocksConception(__1)) return;
                __3 = NotFertile;
                __result = false;
            }
        }

        internal static class RitualOutcome
        {
            // 指派后可能才关闭生育。阻止本次受孕结算及其成功信件，外层仪式仍由原模组收尾。
            internal static bool Prefix(Pawn __1)
            {
                if (!BlocksConception(__1)) return true;
                Messages.Message("SSC_FertilitySkill_Disabled".Translate(), __1, MessageTypeDefOf.RejectInput, false);
                return false;
            }
        }
    }
}
