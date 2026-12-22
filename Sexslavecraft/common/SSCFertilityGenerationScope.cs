// AI 辅助生成
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Verse;

namespace SexSlaveCraft
{
    /// <summary>仅覆盖一次生成循环。月经同卵后代共享选种结果，下一次追加或嵌套调用不继承。</summary>
    internal sealed class SSCFertilityGenerationScope
    {
        [ThreadStatic] private static SSCFertilityGenerationScope current;
        // 不同卵可在不同 tick 追加到同一妊娠。仅提示去重随 Hediff 生存，绝不复用其亲代或选种。
        private static readonly ConditionalWeakTable<Hediff, HashSet<string>> pregnancyWarnings = new();
        private readonly SSCFertilityGenerationScope previous;
        private readonly Pawn mother, father;
        private readonly Hediff pregnancy;
        private readonly string backend;
        private PawnKindDef hybrid;
        private HashSet<string> warnings;
        private List<(Pawn Baby, string Decision)> traces;

        internal SSCFertilityGenerationScope(Pawn mother, Pawn father, string backend, Hediff pregnancy = null)
        {
            previous = current;
            this.mother = mother;
            this.father = father;
            this.backend = backend;
            this.pregnancy = pregnancy;
            current = this;
        }

        // 由月经两种 AddNewBaby 的实际双亲建立范围，不读取整胎的 father。
        internal static void Prefix(Pawn mother, Pawn father, object __instance, out SSCFertilityGenerationScope __state)
            => __state = new SSCFertilityGenerationScope(mother, father, __instance.GetType().Name,
                (__instance as HediffComp)?.parent ?? __instance as Hediff);

        internal static Exception Finalizer(Exception __exception, SSCFertilityGenerationScope __state)
        {
            __state?.Finish(__exception);
            return __exception;
        }

        internal void Finish(Exception error)
        {
            if (current != this) return;
            current = previous;
            // 此时原版及月经已处理 SetXenotypeDirect、混血标志和同卵复制。
            if (error != null || traces == null) return;
            try
            {
                foreach (var (baby, decision) in traces)
                    Log.Message($"[SSC Fertility] {backend} mother={Describe(mother)} father={Describe(father)} {decision} baby={Describe(baby)}");
            }
            catch (Exception ex)
            {
                // 可选种族的属性读取失败也不能让已完成的建孕或分娩抛错。
                Log.WarningOnce($"[SSC Fertility] Generation trace unavailable: {ex}", 0x53534647);
            }
        }

        private static string Describe(Pawn pawn) => pawn == null ? "-" :
            $"{pawn.thingIDNumber}(race={pawn.def?.defName},kind={pawn.kindDef?.defName},xenotype={pawn.genes?.Xenotype?.defName ?? "-"},hybrid={pawn.genes?.hybrid == true})";

        internal static void Trace(Pawn mother, Pawn baby, SSCOffspringSpeciesSource preset,
            PawnGenerationRequest original, PawnGenerationRequest request, SSCFertilityOffspringUtility.SpeciesResult outcome)
        {
            if (current == null || current.mother != mother || !Prefs.DevMode) return;
            // 不为诊断执行动态 getter。
            static string Kind(PawnGenerationRequest r) => r.PawnKindDefGetter != null ? "dynamic" : r.KindDef?.defName ?? "-";
            (current.traces ??= new()).Add((baby,
                $"preset={preset} original={Kind(original)} requested={Kind(request)} result={outcome}"));
        }

        internal static bool ShouldWarn(Pawn mother, string key)
        {
            if (current == null || current.mother != mother) return true;
            current.warnings ??= current.pregnancy == null ? new() : pregnancyWarnings.GetOrCreateValue(current.pregnancy);
            return current.warnings.Add(key);
        }

        internal static void RecordHybrid(PawnKindDef kind, Pawn mother, Pawn father, bool biotech)
        {
            if (!biotech && current != null && current.mother == mother && current.father == father)
                current.hybrid = kind;
        }

        internal static bool IsHybrid(Pawn mother, Pawn father, PawnKindDef kind) =>
            father != null && kind?.race != null && kind.race != mother.def && kind.race != father.def &&
            current != null && current.mother == mother && current.father == father && current.hybrid?.race == kind.race;
    }
}
