// AI 辅助生成：显式可选DLL适配核验，--birth-compat独立执行，不计入默认核心分区。
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using HarmonyLib;
using RimWorld;
using SexSlaveCraft;
using Verse;

internal static partial class Program
{
    /// <summary>读取本机真实HAR／月经DLL；不启动这些Mod的整体初始化，不把适配核验当作实机。</summary>
    private static void BirthCompatibilityTests(Harmony harmony)
    {
        InitializeBirth(harmony);
        string game = Path.GetDirectoryName(typeof(Pawn).Assembly.Location);
        string harPath = Environment.GetEnvironmentVariable("SSC_TEST_HAR_PATH") ?? Path.GetFullPath(Path.Combine(game, "../../workshop/content/294100/839005762/1.7/Assemblies/AlienRace.dll"));
        string menstruationPath = Environment.GetEnvironmentVariable("SSC_TEST_MENSTRUATION_PATH") ?? Path.Combine(game, "Mods/RJW-玩法-月经周期（RJW Menstruation Cycle）/1.7/Assemblies/RJW_Menstruation.dll");
        Require(File.Exists(harPath) && File.Exists(menstruationPath), "Explicit HAR and menstruation DLLs are required for --birth-compat.");
        var har = AssemblyLoadContext.Default.LoadFromAssemblyPath(harPath);
        var menstruation = AssemblyLoadContext.Default.LoadFromAssemblyPath(menstruationPath);
        Console.WriteLine($"HAR: {harPath}, MVID: {har.ManifestModule.ModuleVersionId:N}");
        Console.WriteLine($"Menstruation: {menstruationPath}, MVID: {menstruation.ManifestModule.ModuleVersionId:N}");
        // 游戏未加载周期贴图及外部物品定义，避免这两个类型的静态资源初始化。
        var womb = menstruation.GetType("RJW_Menstruation.HediffComp_Menstruation", true);
        var defs = menstruation.GetType("RJW_Menstruation.VariousDefOf", true);
        foreach (Type type in new[] { womb, defs })
            harmony.Patch(type.TypeInitializer, prefix: new HarmonyMethod(typeof(Program), nameof(Skip)));

        Check("birth compatibility actual HAR child kind is honored only for the selected species", () =>
        {
            var source = ImprintPawn();
            var race = (ThingDef)RuntimeHelpers.GetUninitializedObject(har.GetType("AlienRace.ThingDef_AlienRace", true));
            race.defName = "BirthHarBoundary"; race.race = source.def.race; race.category = ThingCategory.Pawn;
            source.def = race; source.kindDef.race = race;
            object reproduction = race;
            foreach (string name in new[] { "alienRace", "generalSettings", "reproduction" })
            {
                var field = AccessTools.Field(reproduction.GetType(), name);
                var value = RuntimeHelpers.GetUninitializedObject(field.FieldType); field.SetValue(reproduction, value); reproduction = value;
            }
            var child = new PawnKindDef { defName = "BirthHarChild", race = race };
            var childField = AccessTools.Field(reproduction.GetType(), "childKindDef"); childField.SetValue(reproduction, child);
            var original = ImprintPawn().kindDef;
            Require(SSCFertilityOffspringUtility.TryResolveKind(source, original, out var kind)); Equal(child, kind);
            childField.SetValue(reproduction, original);
            Require(SSCFertilityOffspringUtility.TryResolveKind(source, original, out kind)); Equal(source.kindDef, kind);
        });
        Check("birth compatibility actual menstruation replacement retains existing babies and fallback applies current controls", () =>
        {
            var native = AccessTools.Method(typeof(PregnancyUtility), nameof(PregnancyUtility.ApplyBirthOutcome));
            var replacementType = menstruation.GetType(SSCFertilityGenerationPatches.MenstruationBirthType, true);
            var transpiler = AccessTools.Method(replacementType, "Transpiler");
            var optionalOwner = new Harmony("RJW_Menstruation");
            try
            {
                optionalOwner.Patch(native, transpiler: new HarmonyMethod(transpiler));
                foreach (Type type in new[] { typeof(Harmony_FertilityNativeGeneration), typeof(Harmony_FertilityNativeBirth) })
                    harmony.CreateClassProcessor(type).Patch();
                // 从生产安装入口挂接两个可选钩子，覆盖真实程序集的签名预检与整组启用。
                SSCFertilityGenerationPatches.RegisterMenstruation(harmony);
                var take = AccessTools.Method(replacementType, "GetPregeneratedBaby");
                var instructions = PatchProcessor.GetCurrentInstructions(native).ToList();
                Equal(1, instructions.Count(c => c.Calls(take)));
                Equal(0, instructions.Count(c => c.Calls(AccessTools.Method(typeof(SSCFertilityGenerationPatches), "GenerateNative"))));
                Equal(4, PatchProcessor.GetCurrentInstructions(take).Count(c => c.Calls(AccessTools.Method(typeof(SSCFertilityGenerationPatches), "GenerateFallback"))));
                var add = AccessTools.Method(menstruation.GetType(SSCFertilityGenerationPatches.MenstruationType, true), "AddNewBaby");
                Equal(1, PatchProcessor.GetCurrentInstructions(add).Count(c => c.Calls(AccessTools.Method(typeof(SSCFertilityGenerationPatches), "GenerateMenstruation"))));

                var mother = BirthMother(); var father = ImprintPawn();
                Require(SSCFertilityPreconceptionUtility.TrySetSpeciesSource(SSCFertilityPreconceptionUtility.Capture(mother),
                    SSCOffspringSpeciesSource.Partner, out string reason), reason);
                var scope = SSCFertilityBirthUtility.Begin(mother, father, true);
                try
                {
                    var request = NewbornRequest(mother.kindDef);
                    var baby = (Pawn)take.Invoke(null, new object[] { request, mother });
                    Equal(father.def, baby.def); Equal(Gender.Male, baby.gender); Equal(SSCImprintKind.Initial, SSCImprintUtility.GetKind(baby));
                    // 现有列表是月经自己的载体；SSC不保存/搬运胎儿，只验证原取出路径未被覆盖。
                    var compType = menstruation.GetType(SSCFertilityGenerationPatches.MenstruationType, true);
                    var comp = (HediffComp)Activator.CreateInstance(compType);
                    var labor = new Hediff_LaborPushing { pawn = mother, def = HediffDefOf.PregnancyLaborPushing };
                    comp.parent = labor;
                    AccessTools.Field(typeof(HediffWithComps), "comps").SetValue(labor, new List<HediffComp> { comp });
                    var existing = ImprintPawn(age: 0); existing.gender = Gender.Female;
                    AccessTools.Field(compType, "babies").SetValue(comp, new List<Pawn> { existing });
                    mother.health.hediffSet.hediffs.Add(labor);
                    harmony.Patch(AccessTools.Method(menstruation.GetType("RJW_Menstruation.MenstruationUtility", true), "ShouldCycle"),
                        prefix: new HarmonyMethod(typeof(Program), nameof(BirthCycleBoundary)));
                    var taken = (Pawn)take.Invoke(null, new object[] { request, mother });
                    Require(ReferenceEquals(existing, taken)); Equal(Gender.Female, taken.gender);
                    Equal(SSCImprintKind.None, SSCImprintUtility.GetKind(taken));
                }
                finally { scope.Finish(null); }
            }
            finally { optionalOwner.UnpatchAll(optionalOwner.Id); }
        });
        Check("birth compatibility cycle tick skips both skill drivers but still processes the same pair normally", () =>
        {
            // 让 Harmony 从 RJW 的 SexTick 调用真实月经后置方法。只隔离 RJW 原方法内的
            // 地图和动画，并在月经第一个外部资格查询处截断，避免依赖器官和随机数。
            var tick = menstruation.GetType("RJW_Menstruation.SexTick_Patch", true).GetMethod("Postfix");
            var tickOwner = new Harmony("SSC.Test.CycleTick");
            var check = menstruation.GetType("RJW_Menstruation.MenstruationUtility", true).GetMethod("UsingCondom");
            var boundary = AccessTools.Method(typeof(Program), nameof(CountCycleTick));
            harmony.Patch(check, prefix: new HarmonyMethod(boundary));
            try
            {
                tickOwner.Patch(AccessTools.Method(typeof(rjw.JobDriver_Sex), nameof(rjw.JobDriver_Sex.SexTick)),
                    prefix: new HarmonyMethod(typeof(Program), nameof(Skip)), postfix: new HarmonyMethod(tick));
                var actor = ImprintPawn();
                var target = ImprintPawn();
                void Run(rjw.JobDriver_Sex driver)
                {
                    driver.pawn = actor;
                    driver.ticks_between_thrusts = 1;
                    driver.Sexprops = new rjw.SexProps(actor, target);
                    AccessTools.Field(typeof(rjw.SexProps), "_sexType").SetValue(driver.Sexprops, rjw.xxx.rjwSextype.Vaginal);
                    driver.SexTick(actor, target);
                }
                cycleTickCalls = 0;
                Run(new JobDriver_FertilityConception());
                Run(new JobDriver_FertilityReceiver());
                Equal(0, cycleTickCalls);
                Run(new rjw.JobDriver_SexQuick());
                Equal(1, cycleTickCalls);
            }
            finally
            {
                tickOwner.UnpatchAll(tickOwner.Id);
                harmony.Unpatch(check, boundary);
            }
        });
        Check("birth compatibility missing IL rolls back only the affected optional group", () =>
        {
            // 第二个方法保留正确参数，但没有 GeneratePawn 调用。Harmony 可生成包装器，
            // SSC 必须识别改写失败，撤销本组已装的前缀，保留同一 owner 的真实适配。
            const string group = "Test missing birth call";
            var tick = AccessTools.Method(typeof(Program), nameof(TestCycleCallback));
            var changed = AccessTools.Method(typeof(ChangedCycle), nameof(ChangedCycle.AddNewBaby));
            bool installed = SSCOptionalPatchGroup.Install(harmony, group, () => new[]
            {
                (tick, typeof(FertilityCycleTickHook), HarmonyPatchType.Prefix),
                (changed, typeof(Harmony_FertilityMenstruationGeneration), HarmonyPatchType.Transpiler)
            });
            Require(!installed);
            Equal(SSCPatchState.Failed, SSCPatchRegistration.Snapshot().Single(entry => entry.Key == group).Value.State);
            Require(errors.Count == 1 && errors[0].Contains("GenerateMenstruation"));
            errors.RemoveAt(0);
            foreach (var method in new[] { tick, changed })
                Require(Harmony.GetPatchInfo(method)?.Owners.Contains(harmony.Id) != true);
            var real = AccessTools.Method(menstruation.GetType(SSCFertilityGenerationPatches.MenstruationType, true), "AddNewBaby");
            Require(SSCFertilityGenerationPatches.MenstruationInstalled && Harmony.GetPatchInfo(real).Owners.Contains(harmony.Id));
        });
        Check("birth compatibility multiple pregnancy uses per-egg parents and both delivery paths", () =>
        {
            Type multi = menstruation.GetType("RJW_Menstruation.Hediff_MultiplePregnancy", true);
            Equal(multi, SSCFertilityCycle.MultipleType);
            var generate = AccessTools.Method(multi, "GenerateBaby");
            Equal(1, PatchProcessor.GetCurrentInstructions(generate).Count(c =>
                c.Calls(AccessTools.Method(typeof(SSCFertilityGenerationPatches), "GenerateMultiple"))));
            foreach (string name in new[] { "HumanlikeBirth", "BestialBirth" })
                Equal(1, PatchProcessor.GetCurrentInstructions(AccessTools.Method(multi, name)).Count(c =>
                    c.Calls(AccessTools.Method(typeof(Harmony_FertilityRjwBirth), "Spawn"))));
            var patches = Harmony.GetPatchInfo(AccessTools.Method(multi, "GiveBirth"));
            Require(patches.Prefixes.Any(p => p.owner == harmony.Id) && patches.Finalizers.Any(p => p.owner == harmony.Id));
            var mother = BirthMother();
            var animal = AnimalNewborn();
            animal.kindDef = new PawnKindDef { race = animal.def };
            animal.RaceProps.hasGenders = true;
            var original = NewbornRequest(animal.kindDef);
            var self = SSCFertilityGenerationPatches.GenerateMultiple(original, mother, animal);
            Equal(mother.def, self.def);
            Equal(SSCImprintKind.Initial, SSCImprintUtility.GetKind(self));
            SetPreconceptionChoices(mother, SSCOffspringGender.Male, SSCOffspringSpeciesSource.Partner, true);
            var request = NewbornRequest(mother.kindDef);
            var baby = SSCFertilityGenerationPatches.GenerateMultiple(request, mother, animal);
            Equal(animal.def, baby.def);
            Equal(Gender.Male, baby.gender);
            request.FixedGender = Gender.Female;
            Equal(Gender.Female, SSCFertilityGenerationPatches.GenerateMultiple(request, mother, animal).gender);
            // 同一次妊娠的追加父方不能沿用上一只的物种。特殊第三物种也不由 SSC 覆盖。
            var other = ImprintPawn();
            Equal(other.def, SSCFertilityGenerationPatches.GenerateMultiple(request, mother, other).def);
            var hybrid = ImprintPawn().kindDef;
            Equal(hybrid.race, SSCFertilityGenerationPatches.GenerateMultiple(NewbornRequest(hybrid), mother, animal).def);
        });
        Check("birth compatibility actual menstruation delivery counts animal litter once only after successful placement", () =>
        {
            var multi = SSCFertilityCycle.MultipleType;
            var mother = BirthMother(.3f);
            // 母体和后代保持同一无阵营状态，独立宿主不启动殖民地医疗设置和训练指派。
            mother.SetFactionDirect(null);
            var progress = mother.TryGetComp<CompSexSlaveTraining>();
            // 运行实际 GiveBirth 以及内部的 BestialBirth。只隔离亲缘查询、产后效果和地图。
            harmony.Patch(AccessTools.DeclaredMethod(multi, "PostBirth"),
                prefix: new HarmonyMethod(typeof(Program), nameof(Skip)));
            harmony.Patch(AccessTools.Method(menstruation.GetType("RJW_Menstruation.Utility", true), "GetFather"),
                prefix: new HarmonyMethod(typeof(Program), nameof(Skip)));
            foreach (bool placed in new[] { false, true })
            {
                var pregnancy = (rjw.Hediff_BasePregnancy)Activator.CreateInstance(multi);
                pregnancy.pawn = mother;
                pregnancy.def = DefDatabase<HediffDef>.GetNamed("RJW_pregnancy");
                pregnancy.PostMake();
                pregnancy.babies = new List<Pawn> { AnimalNewborn(), AnimalNewborn() };
                // 月经周期在每只放置后都会重置时间年龄，最小动物夹具默认没有年龄跟踪器。
                foreach (var baby in pregnancy.babies) baby.ageTracker = new Pawn_AgeTracker(baby);
                mother.health.hediffSet.hediffs.Add(pregnancy);
                birthSpawnSucceeded = placed;
                pregnancy.GiveBirth();
                Require(!mother.health.hediffSet.hediffs.Contains(pregnancy));
                Near(placed ? .38f : .30f, progress.specializationProgress);
            }
        });
        Check("birth compatibility skill selects the installed cycle backend, binds once and honors native twins", () =>
        {
            InstallFertilityScene(harmony);
            var settings = menstruation.GetType("RJW_Menstruation.Configurations", true);
            var option = settings.GetField("PregnancySource");
            var twins = settings.GetField("EnableBiotechTwins");
            var saved = (option.GetValue(null), twins.GetValue(null));
            var core = AccessTools.Field(typeof(rjw.RJWPregnancySettings), "UseVanillaPregnancyWithoutBiotechDLCCheck");
            var oldCore = core.GetValue(null);
            var oldAnimal = (rjw.RJWSettings.bestiality_enabled, rjw.RJWPregnancySettings.bestial_pregnancy);
            var multi = SSCFertilityCycle.MultipleType;
            Require(multi != null);
            var pre = menstruation.GetType(SSCFertilityGenerationPatches.MenstruationType, true);
            // 实际执行技能、RJW 初始化、周期归属和孕期计算。只隔离 AddNewBaby 内部依赖
            // 世界生成和绘制的部分，另一个用例验证该方法内部使用的真实生成补丁。
            harmony.Patch(AccessTools.Method(multi, "AddNewBaby"),
                prefix: new HarmonyMethod(typeof(Program), nameof(CycleLitterBoundary)));
            harmony.Patch(AccessTools.Method(pre, "AddNewBaby"),
                prefix: new HarmonyMethod(typeof(Program), nameof(CycleTwinsBoundary)));
            var nativeDef = HediffDefOf.PregnantHuman;
            var oldComps = nativeDef.comps;
            nativeDef.comps = new List<HediffCompProperties>(oldComps) { new HediffCompProperties { compClass = pre } };
            var record = new HediffDef { defName = "CycleTestWomb", hediffClass = typeof(HediffWithComps) };
            SetStatic(defs, "allvaginas", new HashSet<HediffDef> { record });
            try
            {
                rjw.RJWSettings.bestiality_enabled = true;
                rjw.RJWPregnancySettings.bestial_pregnancy = rjw.RJWPregnancySettings.BestialPregnancy.Limited;
                foreach (var (mode, enableTwins) in new[] { ("MultiplePregnancy", true), ("Biotech", true),
                    ("BaseRJW", true), ("BaseRJW", false) })
                {
                    // Biotech 测试刻意关闭 RJW 原版选项，同时假设外部预生成抽到动物，
                    // 验证已经选定的母方来源不会因二次抽取改变。
                    core.SetValue(null, mode != "Biotech");
                    option.SetValue(null, Enum.Parse(option.FieldType, mode));
                    twins.SetValue(null, enableTwins);
                    var (mother, father, ability, _) = SkillRequest(mode != "BaseRJW");
                    SetPreconceptionChoices(mother, SSCOffspringGender.Male,
                        mode == "MultiplePregnancy" ? SSCOffspringSpeciesSource.Partner : SSCOffspringSpeciesSource.Self, true);
                    Require(SSCFertilityCycle.Resolve(mother) == null);
                    var owner = new HediffWithComps { pawn = mother, def = record };
                    var cycle = (HediffComp)RuntimeHelpers.GetUninitializedObject(womb);
                    cycle.parent = owner;
                    owner.comps = new List<HediffComp> { cycle };
                    mother.health.hediffSet.hediffs.Add(owner);
                    var stage = womb.GetField("curStage");
                    stage.SetValue(cycle, Enum.Parse(stage.FieldType, "Pregnant"));
                    var resolved = SSCFertilityCycle.Resolve(mother);
                    Equal(mode, resolved?.Source.ToString());
                    cycleGenerationCalls = 0;
                    var driver = Scene(mother, true);
                    Require(driver.CompleteScene());
                    var result = (Hediff)womb.GetProperty("Pregnancy").GetValue(cycle);
                    Require(mother.health.hediffSet.hediffs.Contains(result));
                    Equal(mode == "MultiplePregnancy" ? multi : typeof(Hediff_Pregnant), result.GetType());
                    Equal(enableTwins ? 1 : 0, cycleGenerationCalls);
                    if (result is rjw.Hediff_BasePregnancy rjwPregnancy)
                        Equal(father.def, rjwPregnancy.babies.Single().def);
                    else if (enableTwins)
                    {
                        Equal(mother.def, birthRequest.KindDef.race);
                        // BaseRJW 经 RJW 转入原版时也必须先占据首胎位置。重复通知不能多生成一只，
                        // 而后续月经周期自行追加的胚胎应排在首胎之后。
                        var native = (Hediff_Pregnant)result;
                        resolved.Attach(native, father);
                        Equal(1, cycleGenerationCalls);
                        var comp = native.comps.Single(pre.IsInstanceOfType);
                        var babies = (List<Pawn>)AccessTools.Field(pre, "babies").GetValue(comp);
                        var first = babies.Single();
                        var appended = ImprintPawn(age: 0);
                        babies.Add(appended);
                        var pop = pre.GetMethod("PopBaby");
                        Equal(first, (Pawn)pop.Invoke(comp, null));
                        Equal(appended, (Pawn)pop.Invoke(comp, null));
                    }
                    Require(SSCUterusPregnancyUtility.IsSupported(result));
                    Near(.32f, result.TryGetComp<HediffComp_SSCUterusPregnancy>().DurationFactor);
                    Require(SSCFertilityPreconceptionUtility.HasPregnancyOrLabor(mother));
                    Equal(FertilityAbilityUtility.CooldownTicks, ability.CooldownTicksRemaining);
                    driver.CleanupScene();
                }
            }
            finally
            {
                nativeDef.comps = oldComps;
                option.SetValue(null, saved.Item1);
                twins.SetValue(null, saved.Item2);
                core.SetValue(null, oldCore);
                (rjw.RJWSettings.bestiality_enabled, rjw.RJWPregnancySettings.bestial_pregnancy) = oldAnimal;
            }
        });
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void TestCycleCallback(rjw.JobDriver_Sex driver, Pawn pawn, Thing target) { }
    private sealed class ChangedCycle
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void AddNewBaby(Pawn mother, Pawn father) { }
    }
    private static int cycleTickCalls;
    private static bool CountCycleTick(ref bool __result)
    {
        cycleTickCalls++;
        __result = true;
        return false;
    }
    private static int cycleGenerationCalls;
    private static bool CycleLitterBoundary(rjw.Hediff_BasePregnancy __instance, Pawn mother, Pawn father, ref bool __result)
    {
        cycleGenerationCalls++;
        __instance.babies.Add(SSCFertilityGenerationPatches.GenerateMultiple(NewbornRequest(mother.kindDef), mother, father));
        __result = true;
        return false;
    }
    private static bool CycleTwinsBoundary(HediffComp __instance, Pawn mother, Pawn father)
    {
        cycleGenerationCalls++;
        var baby = SSCFertilityGenerationPatches.GenerateMenstruation(NewbornRequest(father.kindDef), mother, father);
        AccessTools.Field(__instance.GetType(), "babies").SetValue(__instance, new List<Pawn> { baby });
        return false;
    }
    /// <summary>隔离月经周期资格，不测试其周期算法；实际已有婴儿取出及SSC不追补路径继续执行。</summary>
    private static bool BirthCycleBoundary(ref bool __result) { __result = true; return false; }
}
