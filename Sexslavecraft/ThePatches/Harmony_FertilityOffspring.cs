// AI 辅助生成：局部生成调用包装，保留HAR选种及月经预生成取出补丁。
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace SexSlaveCraft
{
    /// <summary>以实际GeneratePawn调用为锚；不全局补丁PawnGenerator，不改遗传或胎数循环。</summary>
    internal static class SSCFertilityGenerationPatches
    {
        internal const string MenstruationType = "RJW_Menstruation.HediffComp_PregeneratedBabies";
        internal const string MenstruationBirthType = "RJW_Menstruation.ApplyBirthOutcome_PregeneratedBabies_Patch";
        private static readonly MethodInfo generate = AccessTools.Method(typeof(PawnGenerator), nameof(PawnGenerator.GeneratePawn), new[] { typeof(PawnGenerationRequest) });
        internal static bool MenstruationInstalled { get; private set; }

        /// <summary>原生出生观察和婴儿生成改写使用同一目标签名及亲代参数校验。</summary>
        internal static MethodInfo NativeTarget()
        {
            var method = AccessTools.DeclaredMethod(typeof(PregnancyUtility), nameof(PregnancyUtility.ApplyBirthOutcome), new[]
            {
                typeof(RitualOutcomePossibility), typeof(float), typeof(Precept_Ritual), typeof(List<GeneDef>),
                typeof(Pawn), typeof(Thing), typeof(Pawn), typeof(Pawn), typeof(LordJob_Ritual),
                typeof(RitualRoleAssignments), typeof(bool)
            });
            return method?.IsStatic == true && method.ReturnType == typeof(Thing) &&
                HasArguments(method, (5, "birtherThing", typeof(Thing)), (6, "father", typeof(Pawn))) ? method : null;
        }

        /// <summary>成对安装预生成和即时回退两条入口。已有婴儿仍由月经模组的原方法取出。</summary>
        internal static void RegisterMenstruation(Harmony harmony)
        {
            MenstruationInstalled = false;
            MenstruationInstalled = SSCOptionalPatchGroup.Install(harmony, "RJW Menstruation", () =>
            {
                var preGeneration = AccessTools.TypeByName(MenstruationType);
                var birth = AccessTools.TypeByName(MenstruationBirthType);
                if (preGeneration == null && birth == null) return null;
                var add = SSCOptionalPatchGroup.RequireTarget(preGeneration, "AddNewBaby", typeof(void), false, typeof(Pawn), typeof(Pawn));
                var take = SSCOptionalPatchGroup.RequireTarget(birth, "GetPregeneratedBaby", typeof(Pawn), true, typeof(PawnGenerationRequest), typeof(Thing));
                // 两个亲代均为 Pawn。仅按类型无法发现换位，名字与位置不符时保留外部生成路径。
                if (!HasArguments(add, (0, "mother", typeof(Pawn)), (1, "father", typeof(Pawn))) ||
                    !HasArguments(take, (1, "birtherThing", typeof(Thing))))
                    throw new InvalidOperationException("Unexpected birth argument layout for AddNewBaby or GetPregeneratedBaby");
                SSCFertilityCycle.ConfigureTwins(add);
                return new[]
                {
                    (add, typeof(SSCFertilityGenerationScope), HarmonyPatchType.Prefix),
                    (add, typeof(SSCFertilityGenerationScope), HarmonyPatchType.Finalizer),
                    (add, typeof(Harmony_FertilityMenstruationGeneration), HarmonyPatchType.Transpiler),
                    (take, typeof(Harmony_FertilityMenstruationFallback), HarmonyPatchType.Transpiler)
                };
            });
            // 独立多重妊娠使用另一套生成和放置方法，单独注册，互不撤销。
            SSCFertilityCycle.Register(harmony);
        }

        /// <summary>原请求压栈后添加本入口上下文，包装器内部只调用一次原生成；匹配失败保留整段原IL。</summary>
        internal static IEnumerable<CodeInstruction> Rewrite(IEnumerable<CodeInstruction> instructions, Type hook, string wrapper,
            CodeInstruction[] arguments, bool allowPregeneratedReplacement = false, bool multiple = false)
        {
            var codes = instructions.ToList();
            MethodInfo replacement = AccessTools.DeclaredMethod(typeof(SSCFertilityGenerationPatches), wrapper);
            int count = generate == null ? 0 : codes.Count(c => c.Calls(generate));
            // 月经接管原版生成时，当前调用负责取出预生成婴儿。其即时生成分支由独立入口处理。
            if (count == 0 && allowPregeneratedReplacement && codes.Any(c => c.operand is MethodInfo method &&
                method.DeclaringType?.FullName == MenstruationBirthType && method.Name == "GetPregeneratedBaby")) return codes;
            if (replacement == null || count < 1 || (!multiple && count != 1))
            {
                SSCPatchRegistration.RewriteCheck.Report(hook,
                    $"婴儿生成接入失败，{wrapper} 的 GeneratePawn 匹配数为 {count}，保留原生成。");
                return codes;
            }
            var result = new List<CodeInstruction>();
            foreach (var code in codes)
            {
                if (!code.Calls(generate)) { result.Add(code); continue; }
                // 旧调用上的分支/异常块必须先进入新增参数加载，避免跳过栈参数。
                var loads = arguments.Select(c => new CodeInstruction(c)).ToArray();
                loads[0].MoveLabelsFrom(code).MoveBlocksFrom(code);
                result.AddRange(loads);
                result.Add(new CodeInstruction(OpCodes.Call, replacement));
            }
            return result;
        }

        /// <summary>安装前核对参数位置、名字和类型。确认语义后，Transpiler 才能使用对应的参数槽。</summary>
        private static bool HasArguments(MethodBase method, params (int Index, string Name, Type Type)[] expected)
        {
            var parameters = method.GetParameters();
            return expected.All(p => p.Index < parameters.Length && parameters[p.Index].Name == p.Name &&
                parameters[p.Index].ParameterType == p.Type);
        }

        /// <summary>真实怀胎Pawn提供身体设置；生长舱不借遗传母方资格套用这些设置。</summary>
        internal static Pawn GenerateNative(PawnGenerationRequest request, Thing birtherThing, Pawn father)
            => SSCFertilityOffspringUtility.Generate(request, birtherThing as Pawn, father);

        /// <summary>
        /// 仅处理类人怀胎者。兽类妊娠的物种由 RJW 在构造请求前确定，生成时只调性别
        /// 和类人初始印记。普通动物生产、虫卵、机械妊娠等仍直接走原生成。
        /// </summary>
        internal static Pawn GenerateRjw(PawnGenerationRequest request, rjw.Hediff_BasePregnancy pregnancy)
            => pregnancy is rjw.Hediff_HumanlikePregnancy ||
                (pregnancy is rjw.Hediff_BestialPregnancy && pregnancy.pawn?.RaceProps?.Humanlike == true &&
                 pregnancy.father?.RaceProps?.Animal == true)
                ? SSCFertilityOffspringUtility.Generate(request, pregnancy.pawn, pregnancy.father)
                : PawnGenerator.GeneratePawn(request);

        /// <summary>月经真实预生成使用其现有亲代参数，其余前后置处理仍由原方法执行。</summary>
        /// <remarks>组安装失败时，残留包装器直接调用原生成，以原参数继续。</remarks>
        internal static Pawn GenerateMenstruation(PawnGenerationRequest request, Pawn mother, Pawn father)
            => MenstruationInstalled ? SSCFertilityOffspringUtility.Generate(request, mother, father,
                SSCFertilityOffspringUtility.Generation.CycleBiotech) : PawnGenerator.GeneratePawn(request);

        /// <summary>一胎可先后追加不同亲代的后代。这里使用本次 GenerateBaby 的亲代，
        /// 不能用整个 Hediff.father 代替。外层保留月经模组的同卵循环和亲缘处理。</summary>
        internal static Pawn GenerateMultiple(PawnGenerationRequest request, Pawn mother, Pawn father)
            => SSCFertilityCycle.MultipleType != null ? SSCFertilityOffspringUtility.Generate(request, mother, father,
                SSCFertilityOffspringUtility.Generation.CycleMultiple) : PawnGenerator.GeneratePawn(request);

        /// <summary>仅月经内部即时生成回退调用；已有Pawn返回路径不经过这里，不追补。</summary>
        internal static Pawn GenerateFallback(PawnGenerationRequest request, Thing birtherThing)
            => MenstruationInstalled
                ? SSCFertilityOffspringUtility.Generate(request, birtherThing as Pawn, SSCFertilityBirthUtility.CurrentFather(birtherThing as Pawn))
                : PawnGenerator.GeneratePawn(request);
    }

    [HarmonyPatch]
    [HarmonyAfter("RJW_Menstruation", "rimworld.erdelf.alien_race.main")]
    internal static class Harmony_FertilityNativeGeneration
    {
        internal static void Prefix(Thing birtherThing, Pawn father, out SSCFertilityGenerationScope __state)
            => __state = new SSCFertilityGenerationScope(birtherThing as Pawn, father, "Biotech");
        internal static Exception Finalizer(Exception __exception, SSCFertilityGenerationScope __state)
            => SSCFertilityGenerationScope.Finalizer(__exception, __state);

        internal static MethodBase TargetMethod() => SSCFertilityGenerationPatches.NativeTarget();
        internal static bool Prepare()
        {
            if (TargetMethod() != null) return true;
            Log.WarningOnce("[SSC Fertility] ApplyBirthOutcome signature or birth arguments changed. Keeping original birth.", 0x5353464E);
            return false;
        }

        /// <summary>月经已替换为取出已有婴儿时不覆盖调用，其回退由独立局部补丁接通。</summary>
        internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            => SSCFertilityGenerationPatches.Rewrite(instructions, typeof(Harmony_FertilityNativeGeneration), nameof(SSCFertilityGenerationPatches.GenerateNative),
                new[] { CodeInstruction.LoadArgument(5), CodeInstruction.LoadArgument(6) }, true);
    }

    [HarmonyPatch]
    internal static class Harmony_FertilityRjwGeneration
    {
        internal static void Prefix(rjw.Hediff_BasePregnancy __instance, out SSCFertilityGenerationScope __state)
            => __state = new SSCFertilityGenerationScope(__instance.pawn, __instance.father, __instance.GetType().Name, __instance);
        internal static Exception Finalizer(Exception __exception, SSCFertilityGenerationScope __state)
            => SSCFertilityGenerationScope.Finalizer(__exception, __state);

        internal static MethodBase TargetMethod()
        {
            var target = AccessTools.DeclaredMethod(typeof(rjw.Hediff_BasePregnancy), "GenerateBabies",
                new[] { typeof(rjw.Hediff_BasePregnancy.DnaGivingParent) });
            return target?.IsStatic == false && target.ReturnType == typeof(void) ? target : null;
        }

        internal static bool Prepare()
        {
            if (TargetMethod() != null) return true;
            Log.WarningOnce("[SSC Fertility] RJW GenerateBabies signature changed. Keeping original generation.", 0x53534652);
            return false;
        }

        /// <summary>生成循环和遗传计算不动，仅向生成包装器传当前妊娠实例。</summary>
        internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            => SSCFertilityGenerationPatches.Rewrite(instructions, typeof(Harmony_FertilityRjwGeneration),
                nameof(SSCFertilityGenerationPatches.GenerateRjw), new[] { new CodeInstruction(OpCodes.Ldarg_0) });
    }

    internal static class Harmony_FertilityMenstruationGeneration
    {
        // AddNewBaby 是实例方法，arg.0 为 this。已验证的两位亲代对应 arg.1 和 arg.2。
        /// <summary>只包裹AddNewBaby内部生成，不改月经原双胎或遗传处理。</summary>
        internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            => SSCFertilityGenerationPatches.Rewrite(instructions, typeof(Harmony_FertilityMenstruationGeneration), nameof(SSCFertilityGenerationPatches.GenerateMenstruation),
                new[] { CodeInstruction.LoadArgument(1), CodeInstruction.LoadArgument(2) });
    }

    /// <summary>只观察两条真实杂交选择，不重跑概率、配置或亲代选择。后段 Nymph 兜底不作杂交。</summary>
    internal static class Harmony_FertilityHybridChoice
    {
        internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            var codes = instructions.ToList();
            var extension = AccessTools.DeclaredMethod(__originalMethod.DeclaringType, "GetHybrid", new[] { typeof(Pawn), typeof(Pawn) });
            // GetHybrid 包含玩家覆盖与种族扩展。RaceGroupDef 在 Nymph 检查前仅有一次按列表选 Kind。
            // Nymph 替换也会调用 RandomElement<PawnKindDef>。限定区间并要求唯一匹配，避免把兜底记为杂交。
            int start = codes.FindIndex(c => c.opcode == OpCodes.Ldstr && (string)c.operand == "MotherKindDef");
            int end = codes.FindIndex(c => c.opcode == OpCodes.Ldstr && (string)c.operand == "Nymph");
            var choices = codes.Where((c, i) => i > start && i < end && c.opcode == OpCodes.Call &&
                c.operand is MethodInfo m && m.DeclaringType == typeof(GenCollection) &&
                m.Name == nameof(GenCollection.RandomElement) && m.ReturnType == typeof(PawnKindDef)).ToList();
            if (extension?.ReturnType != typeof(PawnKindDef) || codes.Count(c => c.Calls(extension)) != 1 ||
                start < 0 || choices.Count != 1)
            {
                SSCPatchRegistration.RewriteCheck.Report(typeof(Harmony_FertilityHybridChoice),
                    "BabyPawnKindDecider hybrid selection changed");
                return codes;
            }
            var record = AccessTools.Method(typeof(SSCFertilityGenerationScope), nameof(SSCFertilityGenerationScope.RecordHybrid));
            var result = new List<CodeInstruction>();
            foreach (var code in codes)
            {
                result.Add(code);
                if (!code.Calls(extension) && code != choices[0]) continue;
                // 栈顶是月经刚选出的 Kind。复制一份交给观察器，原值留给月经继续处理。
                // 双亲按外层 BabyPawnKindDecider 的母、父顺序读取，内部 GetHybrid 的实参顺序相反。
                result.Add(new CodeInstruction(OpCodes.Dup));
                result.Add(CodeInstruction.LoadArgument(0));
                result.Add(CodeInstruction.LoadArgument(1));
                result.Add(CodeInstruction.LoadArgument(2));
                result.Add(new CodeInstruction(OpCodes.Call, record));
            }
            return result;
        }
    }

    internal static class Harmony_FertilityMultipleGeneration
    {
        // 实例方法的 arg.1 是原请求，arg.2 与 arg.3 是当前双亲。
        internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            => SSCFertilityGenerationPatches.Rewrite(instructions, typeof(Harmony_FertilityMultipleGeneration), nameof(SSCFertilityGenerationPatches.GenerateMultiple),
                new[] { CodeInstruction.LoadArgument(2), CodeInstruction.LoadArgument(3) });
    }

    internal static class Harmony_FertilityMenstruationFallback
    {
        // GetPregeneratedBaby 是静态方法，arg.1 为实际分娩对象。只在即时生成调用处追加该参数。
        /// <summary>只包裹取出器的即时生成分支，已有婴儿返回分支保持不变。</summary>
        internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            => SSCFertilityGenerationPatches.Rewrite(instructions, typeof(Harmony_FertilityMenstruationFallback), nameof(SSCFertilityGenerationPatches.GenerateFallback),
                new[] { CodeInstruction.LoadArgument(1) }, multiple: true);
    }
}
