// AI 辅助生成
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using rjw;
using Verse;

namespace SexSlaveCraft
{
    /// <summary>
    /// 月经周期是可选依赖。启动时只解析接口，不读配置、不缓存 Pawn。每次技能提交临时选择
    /// 实际管理这具身体的空闲组件。已挂载的妊娠后来即使切换配置，仍由自身类型负责分娩。
    /// </summary>
    internal sealed class SSCFertilityCycle
    {
        internal enum Mode { BaseRJW, MultiplePregnancy, Biotech }
        internal static Type MultipleType { get; private set; }
        private static FieldInfo source, twins;
        private static PropertyInfo pregnancy;
        private static Func<Pawn, bool> shouldCycle;
        private static Func<Pawn, IEnumerable<HediffComp>> components;
        private static MethodInfo addBaby;
        private static PropertyInfo hasBaby;
        private static Func<HediffDef, Pawn, BodyPartRecord, Hediff_BasePregnancy> makeMultiple;
        private readonly HediffComp womb;
        internal readonly Mode Source;
        private static bool bindingReady;
        // 仅在主动技能调用原版预生成组件的同步栈中标记已选择类人后代的混合双亲。
        // 该组件还会自行抽一次物种，不能把已经分到原版路径的后代又改回动物。
        [ThreadStatic] private static (Pawn Mother, Pawn Father) nativePair;
        internal static bool SelectedMother(Pawn mother, Pawn father) =>
            nativePair.Mother == mother && nativePair.Father == father;

        private SSCFertilityCycle(HediffComp womb, Mode mode)
        {
            this.womb = womb;
            Source = mode;
        }

        /// <summary>配置和归属仅依赖周期本身。多胎组件或多重妊娠的接口变化不应关闭周期绑定。</summary>
        internal static void Register(Harmony harmony)
        {
            const string binding = "RJW Menstruation cycle binding";
            bindingReady = false;
            SSCPatchRegistration.Install(binding, () =>
            {
                var cycle = AccessTools.TypeByName("RJW_Menstruation.HediffComp_Menstruation");
                if (cycle == null)
                {
                    SSCPatchRegistration.Record(binding, SSCPatchState.Skipped, stage: "Resolve",
                        skipReason: SSCPatchSkipReason.MissingDependency);
                    return null;
                }
                var utility = cycle.Assembly.GetType("RJW_Menstruation.MenstruationUtility", true);
                source = cycle.Assembly.GetType("RJW_Menstruation.Configurations", true).GetField("PregnancySource");
                pregnancy = cycle.GetProperty("Pregnancy");
                if (source?.IsStatic != true || !source.FieldType.IsEnum || pregnancy?.PropertyType != typeof(Hediff) ||
                    pregnancy.GetMethod?.IsStatic != false || pregnancy.SetMethod?.IsStatic != false)
                    throw new MissingMemberException("Unexpected menstruation pregnancy settings or component");
                shouldCycle = SSCOptionalPatchGroup.RequireTarget(utility, "ShouldCycle", typeof(bool), true, typeof(Pawn))
                    .CreateDelegate<Func<Pawn, bool>>();
                components = SSCOptionalPatchGroup.RequireTarget(utility, "GetMenstruationComps",
                    typeof(IEnumerable<>).MakeGenericType(cycle), true, typeof(Pawn))
                    .CreateDelegate<Func<Pawn, IEnumerable<HediffComp>>>();
                bindingReady = true;
                return SSCPatchState.Ready;
            }, stage: "Resolve");
            RegisterMultiple(harmony);
            FertilityCycleTickHook.Register(harmony);
        }

        /// <summary>与 Biotech 预生成及取出补丁一起预检。仅在该组安装成功时使用反射句柄。</summary>
        internal static void ConfigureTwins(MethodInfo add)
        {
            addBaby = add;
            twins = add.DeclaringType.Assembly.GetType("RJW_Menstruation.Configurations", true).GetField("EnableBiotechTwins");
            hasBaby = add.DeclaringType.GetProperty("HasBaby");
            if (twins?.IsStatic != true || twins.FieldType != typeof(bool) ||
                hasBaby?.PropertyType != typeof(bool) || hasBaby.GetMethod?.IsStatic != false)
                throw new MissingMemberException("Unexpected Biotech twin settings or component");
        }

        /// <summary>多重妊娠重写 GenerateBabies 和 GiveBirth。其独立的生成与放置补丁必须成组可用。</summary>
        private static void RegisterMultiple(Harmony harmony)
        {
            MultipleType = null;
            Type multiple = null;
            bool installed = SSCOptionalPatchGroup.Install(harmony, "RJW Menstruation MultiplePregnancy", () =>
            {
                multiple = AccessTools.TypeByName("RJW_Menstruation.Hediff_MultiplePregnancy");
                if (multiple == null) return null;
                if (!typeof(Hediff_BasePregnancy).IsAssignableFrom(multiple)) throw new InvalidCastException(multiple.FullName);
                // 使用 RJW 自己的构造器先取得精确实例。Initialize 抛错时仍能只回收这一胎。
                makeMultiple = typeof(HediffHelper).GetMethod(nameof(HediffHelper.MakeHediff)).MakeGenericMethod(multiple)
                    .CreateDelegate<Func<HediffDef, Pawn, BodyPartRecord, Hediff_BasePregnancy>>();

                var generate = SSCOptionalPatchGroup.RequireTarget(multiple, "GenerateBaby", typeof(Pawn), false,
                    typeof(PawnGenerationRequest), typeof(Pawn), typeof(Pawn), typeof(List<Trait>), typeof(int));
                if (generate.GetParameters()[1].Name != "mother" || generate.GetParameters()[2].Name != "father")
                    throw new InvalidOperationException("Unexpected GenerateBaby parent order");
                // 月经在 AddNewBaby 中先选一次物种，再逐只调用 GenerateBaby。范围须覆盖整个外层调用，
                // 否则进入第一只的生成器时已错过选种，或在同卵循环中途丢失本次杂交记录。
                var add = SSCOptionalPatchGroup.RequireTarget(multiple, "AddNewBaby", typeof(bool), false, typeof(Pawn), typeof(Pawn));
                var birth = SSCOptionalPatchGroup.RequireTarget(multiple, "GiveBirth", typeof(void), false);
                var human = SSCOptionalPatchGroup.RequireTarget(multiple, "HumanlikeBirth", typeof(void), false, typeof(Pawn));
                var animal = SSCOptionalPatchGroup.RequireTarget(multiple, "BestialBirth", typeof(void), false, typeof(Pawn));
                var hook = typeof(Harmony_FertilityRjwBirth);
                return new[]
                {
                    (add, typeof(SSCFertilityGenerationScope), HarmonyPatchType.Prefix),
                    (add, typeof(SSCFertilityGenerationScope), HarmonyPatchType.Finalizer),
                    (generate, typeof(Harmony_FertilityMultipleGeneration), HarmonyPatchType.Transpiler),
                    (birth, hook, HarmonyPatchType.Prefix),
                    (birth, hook, HarmonyPatchType.Finalizer),
                    (human, hook, HarmonyPatchType.Transpiler),
                    (animal, hook, HarmonyPatchType.Transpiler)
                };
            });
            if (!installed) return;
            MultipleType = multiple;
            // 记录杂交结果的补丁单独安装。若月经更新后无法匹配选种方法，多重妊娠和分娩适配仍可用。
            // 缺少杂交记录时继续执行亲代预设，不能仅凭物种与双亲不同就跳过预设。
            SSCOptionalPatchGroup.Install(harmony, "RJW Menstruation hybrid selection", () =>
            {
                var decide = SSCOptionalPatchGroup.RequireTarget(multiple.Assembly.GetType("RJW_Menstruation.PregnancyCommon"),
                    "BabyPawnKindDecider", typeof(PawnKindDef), true, typeof(Pawn), typeof(Pawn), typeof(bool));
                if (decide.GetParameters()[0].Name != "mother" || decide.GetParameters()[1].Name != "father" ||
                    decide.GetParameters()[2].Name != "noAnimalsFromHumanlikes")
                    throw new InvalidOperationException("Unexpected BabyPawnKindDecider argument layout");
                return new[] { (decide, typeof(Harmony_FertilityHybridChoice), HarmonyPatchType.Transpiler) };
            });
        }

        /// <summary>无周期、禁用种族或无对应组件时沿用 RJW。若接口调用在创建前失败可以安全
        /// 回退；一旦进入建孕后端，绝不换另一个后端重试，以免一条命令创建两胎。</summary>
        internal static SSCFertilityCycle Resolve(Pawn mother)
        {
            if (!bindingReady) return null;
            try
            {
                if (!shouldCycle(mother)) return null;
                var available = components(mother).FirstOrDefault(c => c.Pawn == mother && pregnancy.GetValue(c) == null);
                if (available == null) return null;
                // 两个程序集的枚举序号没有契约，仅按公开名称解析。无 DLC 的旧 Biotech 设置
                // 跟随月经周期配置界面自己的回退规则。
                Mode mode = source.GetValue(null).ToString() switch
                {
                    "BaseRJW" => Mode.BaseRJW,
                    "Biotech" => Mode.Biotech,
                    "MultiplePregnancy" => Mode.MultiplePregnancy,
                    _ => throw new InvalidOperationException("Unknown menstruation pregnancy source")
                };
                if (mode == Mode.Biotech && !ModsConfig.BiotechActive) mode = Mode.MultiplePregnancy;
                // 外部类型不兼容时仅回退本次尚未开始的建孕，仍为最终结果保留周期绑定。
                if (mode == Mode.MultiplePregnancy && MultipleType == null) mode = Mode.BaseRJW;
                return new SSCFertilityCycle(available, mode);
            }
            catch (Exception ex)
            {
                Log.WarningOnce("[SSC] Cannot resolve menstruation settings, using RJW: " + ex.GetBaseException(), 0x53534371);
                return null;
            }
        }

        internal Hediff_BasePregnancy MakeMultiple(HediffDef def, Pawn mother, BodyPartRecord torso)
            => makeMultiple(def, mother, torso);

        /// <summary>只有已确认建孕才通知周期。首胎预生成与周期绑定各自容错，任何一项失败
        /// 都不能改投另一种妊娠或退还成功冷却。绑定仍然要复查回调是否移除了这条记录。</summary>
        internal void Attach(Hediff result, Pawn father)
        {
            if (result is Hediff_Pregnant native)
            {
                try { PrepareTwins(native, father); }
                catch (Exception ex) { Log.Warning("[SSC] Biotech pre-generation: " + ex.GetBaseException()); }
            }
            try { Bind(result); }
            catch (Exception ex) { Log.Warning("[SSC] Menstruation pregnancy binding: " + ex.GetBaseException()); }
        }

        /// <summary>原版技能先由 RJW 写入双亲。月经周期的原版多胎由 AddNewBaby 一次完成
        /// 同卵分裂，外部已预生成时不追加。出现异常仍保留已成立的妊娠及原版即时生成回退。</summary>
        private void PrepareTwins(Hediff_Pregnant native, Pawn father)
        {
            // BaseRJW 也可能经 RJW 创建原版妊娠。周期后续追加胚胎时只看实际 Hediff 和多胎开关，
            // 一旦预生成列表非空，分娩就只取列表中的后代。因此首个后代必须在追加前占有自己的位置。
            if (!SSCFertilityGenerationPatches.MenstruationInstalled || !(bool)twins.GetValue(null) ||
                !native.pawn.health.hediffSet.hediffs.Contains(native)) return;
            var comp = native.comps?.FirstOrDefault(c => addBaby.DeclaringType.IsInstanceOfType(c));
            if (comp == null || (bool)hasBaby.GetValue(comp)) return;
            var previous = nativePair;
            nativePair = (native.pawn, father);
            try { addBaby.Invoke(comp, new object[] { native.pawn, father }); }
            finally { nativePair = previous; }
        }

        /// <summary>只关联已确认成功的那一胎。TakeLoosePregnancy 会搜索首个无人认领的记录，
        /// 多子宫或同步回调时可能选错。这里直接调用公开 Pregnancy 属性，让原模组推进阶段。</summary>
        private void Bind(Hediff result)
        {
            var mother = result.pawn;
            if (!mother.health.hediffSet.hediffs.Contains(result)) return;
            var current = components(mother).ToList();
            if (current.Any(c => ReferenceEquals(pregnancy.GetValue(c), result))) return;
            if (!current.Contains(womb) || pregnancy.GetValue(womb) != null)
                throw new InvalidOperationException("Original menstruation component was replaced or occupied");
            pregnancy.SetValue(womb, result);
            if (!ReferenceEquals(pregnancy.GetValue(womb), result))
                throw new InvalidOperationException("Pregnancy was not accepted by the original component");
        }
    }
}
