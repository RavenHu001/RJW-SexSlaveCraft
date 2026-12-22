// AI 辅助生成：生成器、图形/地图为边界；请求处理、印记、原生准入和分娩汇总执行候选DLL。
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using SexSlaveCraft;
using Verse;

internal static partial class Program
{
    private static PawnGenerationRequest birthRequest;
    private static bool birthSpawnSucceeded;
    private static Action<Pawn> birthGenerationCallback;
    private static List<string> birthTraces;
    private static readonly List<string> birthMessages = new();

    /// <summary>只准备独立分区所需玩家及临产定义，不依赖先执行其他用例。</summary>
    private static void InitializeBirth(Harmony harmony)
    {
        AccessTools.Field(typeof(Game), "maps").SetValue(Current.Game, new List<Map>());
        Current.Game.World.factionManager ??= new FactionManager();
        if (Faction.OfPlayer == null)
            Current.Game.World.factionManager.Add(new Faction { def = new FactionDef { defName = "BirthPlayer", isPlayer = true, techLevel = TechLevel.Industrial } });
        preconceptionPlayer = Faction.OfPlayer;
        HediffDefOf.PregnancyLabor = DefDatabase<HediffDef>.GetNamedSilentFail("PregnancyLabor") ?? PregnancyDef("PregnancyLabor");
        HediffDefOf.PregnancyLaborPushing = DefDatabase<HediffDef>.GetNamedSilentFail("PregnancyLaborPushing") ?? PregnancyDef("PregnancyLaborPushing");
        harmony.Patch(AccessTools.Method(typeof(PawnGenerator), nameof(PawnGenerator.GeneratePawn), new[] { typeof(PawnGenerationRequest) }),
            prefix: new HarmonyMethod(typeof(Program), nameof(BirthGeneratorBoundary)));
        harmony.Patch(AccessTools.Method(typeof(PawnUtility), nameof(PawnUtility.TrySpawnHatchedOrBornPawn)),
            prefix: new HarmonyMethod(typeof(Program), nameof(BirthSpawnBoundary)) { priority = Priority.First });
        foreach (var method in AccessTools.GetDeclaredMethods(typeof(Messages)).Where(m => m.Name == "Message" &&
            m.GetParameters().Length == 4 && m.GetParameters()[1].ParameterType == typeof(LookTargets)))
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(Program), nameof(BirthMessageBoundary)) { priority = Priority.First });
    }

    /// <summary>只替代完整Pawn生成引擎，提供带真实SSC组件/健康的返回个体，并捕获生产送入的请求。</summary>
    private static bool BirthGeneratorBoundary(PawnGenerationRequest request, ref Pawn __result)
    {
        birthRequest = request;
        var kind = request.KindDef;
        var baby = ImprintPawn(age: 0); baby.def = kind.race; baby.kindDef = kind;
        baby.gender = request.FixedGender ?? Gender.Female;
        birthGenerationCallback?.Invoke(baby);
        __result = baby;
        return false;
    }
    // 消息边界优先于公共初始化的Skip，先采集再隔离屏幕队列，不依赖其他前缀的执行顺序。
    private static bool BirthMessageBoundary(object __0) { birthMessages.Add(__0.ToString()); return false; }
    /// <summary>地图／世界放置引擎为边界；生产RJW包装器继续读取原返回值并判断是否活产。</summary>
    private static bool BirthSpawnBoundary(ref bool __result) { __result = birthSpawnSucceeded; return false; }
    /// <summary>仅提供原请求，不在测试夹具中复制胎儿调控的修改算法。</summary>
    private static PawnGenerationRequest NewbornRequest(PawnKindDef kind)
        => new PawnGenerationRequest(kind, developmentalStages: DevelopmentalStage.Newborn);
    /// <summary>通过生产提交设定预设，再设置本例阶段，保持身体保存值与当前资格相互独立。</summary>
    private static Pawn BirthMother(float progress = .999f, SSCOffspringSpeciesSource species = SSCOffspringSpeciesSource.Self)
    {
        var mother = PreconceptionPawn();
        SetPreconceptionChoices(mother, SSCOffspringGender.Male, species, true);
        Toggle(mother, true);
        mother.TryGetComp<CompSexSlaveTraining>().specializationProgress = progress;
        return mother;
    }

    // 让已捕获的人格上下文失效，不改变身体和孕前设置。
    private static void AdvancePersonalityToken(Pawn pawn)
    {
        Require(SSCPersonalityRuntimeUtility.TryBeginMutation(pawn, out var mutation));
        mutation.Dispose();
    }

    /// <summary>真实候选执行生成、印记及结算；只隔离完整生成与地图、屏幕末端。</summary>
    private static void BirthTests(Harmony harmony)
    {
        InitializeBirth(harmony);
        Check("birth generation applies current sex species and initial imprint while preserving inherited parameters", () =>
        {
            var mother = BirthMother(); var father = ImprintPawn();
            Mark(mother, SSCImprintUtility.SlaveDefName);
            var genes = new List<GeneDef> { new GeneDef { defName = "InheritedBoundaryGene" } };
            var xenotype = new XenotypeDef { defName = "InheritedBoundaryXenotype" };
            var request = new PawnGenerationRequest(father.kindDef, forcedEndogenes: genes, forcedXenotype: xenotype,
                developmentalStages: DevelopmentalStage.Newborn);
            request.PawnKindDefGetter = _ => father.kindDef;
            var baby = SSCFertilityGenerationPatches.GenerateNative(request, mother, father);
            Equal(mother.def, baby.def); Equal(Gender.Male, baby.gender);
            Equal(SSCImprintKind.Initial, SSCImprintUtility.GetKind(baby));
            Equal(PawnIdentity.Unset, SSCIdentityUtility.GetIdentity(baby));
            Equal(PawnIdentity.Unset, SSCImprintUtility.GetImprintLockedIdentity(baby));
            Require(birthRequest.PawnKindDefGetter == null);
            Require(ReferenceEquals(request.ForcedEndogenes, birthRequest.ForcedEndogenes));
            Equal(xenotype, birthRequest.ForcedXenotype);
            Equal(request.Faction, birthRequest.Faction); Equal(request.AllowedDevelopmentalStages, birthRequest.AllowedDevelopmentalStages);
        });
        Check("birth late generation reads current qualification and natural choices keep original request", () =>
        {
            var mother = BirthMother(); var father = ImprintPawn(); var request = NewbornRequest(father.kindDef);
            var comp = mother.TryGetComp<CompSexSlaveTraining>(); comp.SetSpecialization(SexSlaveSpecializationType.None);
            var baby = SSCFertilityOffspringUtility.Generate(request, mother, father);
            Equal(father.def, baby.def); Equal(SSCImprintKind.None, SSCImprintUtility.GetKind(baby));
            Equal(SSCOffspringGender.Male, SSCUterusDevelopmentUtility.Find(mother).OffspringGender);
            mother.health.AddHediff(FertilitySpecializationUtility.FinalDef);
            baby = SSCFertilityOffspringUtility.Generate(request, mother, father);
            Equal(mother.def, baby.def); Equal(SSCImprintKind.Initial, SSCImprintUtility.GetKind(baby));
            var natural = PreconceptionPawn(); Toggle(natural, true); request.FixedGender = Gender.Female;
            baby = SSCFertilityOffspringUtility.Generate(request, natural, father);
            Equal(father.def, baby.def); Equal(Gender.Female, baby.gender); Equal(SSCImprintKind.None, SSCImprintUtility.GetKind(baby));
        });
        Check("birth species feedback distinguishes inactive selection from an override and logs final xenotype", () =>
        {
            var mother = BirthMother(.3f);
            var father = ImprintPawn();
            var prefs = (PrefsData)AccessTools.Field(typeof(Prefs), "data").GetValue(null);
            bool previous = prefs.devMode;
            birthMessages.Clear();
            birthTraces = new();
            var scope = new SSCFertilityGenerationScope(mother, father, "Biotech");
            try
            {
                prefs.devMode = false;
                Pawn Generate(Pawn parent) => SSCFertilityGenerationPatches.GenerateNative(NewbornRequest(parent.kindDef), mother, father);
                Generate(mother);
                Equal(0, birthMessages.Count);
                Generate(father);
                Generate(father);
                Equal(1, birthMessages.Count);
                prefs.devMode = true;
                mother.health.AddHediff(FertilitySpecializationUtility.FinalDef);
                birthGenerationCallback = b => b.def = father.def;
                var baby = Generate(father);
                Equal(mother.kindDef, birthRequest.KindDef);
                Equal(2, birthMessages.Count);
                Require(birthMessages[0] != birthMessages[1]);
                Equal(0, birthTraces.Count);
                baby.genes = new Pawn_GeneTracker(baby);
                AccessTools.Field(typeof(Pawn_GeneTracker), "xenotype").SetValue(baby.genes, new XenotypeDef { defName = "AfterGeneration" });
                scope.Finish(null);
                Require(birthTraces.Single().Contains("AfterGeneration") && birthTraces.Single().Contains("result=Overridden"));
            }
            finally
            {
                scope.Finish(new InvalidOperationException());
                prefs.devMode = previous;
                birthGenerationCallback = null;
                birthTraces = null;
            }
        });
        Check("birth unresolved partner species warns and preserves other independently applicable controls", () =>
        {
            var mother = BirthMother(species: SSCOffspringSpeciesSource.Partner);
            var kind = ImprintPawn().kindDef; birthMessages.Clear();
            var baby = SSCFertilityOffspringUtility.Generate(NewbornRequest(kind), mother, null);
            Equal(kind.race, baby.def); Equal(Gender.Male, baby.gender); Equal(SSCImprintKind.Initial, SSCImprintUtility.GetKind(baby));
            Equal(1, birthMessages.Count); Require(!birthMessages[0].Contains("SSC_Birth_"));
        });
        Check("birth mixed parents preserve RJW hybrid species and apply controls to the actual newborn", () =>
        {
            var mother = BirthMother(); var animal = AnimalNewborn();
            var pregnancy = new rjw.Hediff_BestialPregnancy { pawn = mother, father = animal };
            // RJW 特殊杂交可以选择不同于双方的类人物种。「自身」已在建孕时消费，
            // 不得再覆盖实际的混血 kind；性别和初始印记在真实生成时仍然有效。
            var hybrid = ImprintPawn().kindDef;
            var child = SSCFertilityGenerationPatches.GenerateRjw(NewbornRequest(hybrid), pregnancy);
            Equal(hybrid.race, child.def); Equal(Gender.Male, child.gender);
            Equal(SSCImprintKind.Initial, SSCImprintUtility.GetKind(child));
            // 原版母方分支也可能保有动物父方，不能被旧的父方类人门槛提前排除。
            var request = NewbornRequest(mother.kindDef);
            int selections = 0;
            request.PawnKindDefGetter = _ => { selections++; return mother.kindDef; };
            var native = SSCFertilityGenerationPatches.GenerateNative(request, mother, animal);
            Equal(1, selections);
            Equal(SSCImprintKind.Initial, SSCImprintUtility.GetKind(native));
            // 动态选种器实际返回无性别动物，即使原始 kind 有性别也不能写入预设。
            // 分别验证种类和种族的性别约束，观察真正交给生成器的请求而非夹具返回值。
            var kind = new PawnKindDef { race = animal.def };
            animal.RaceProps.hasGenders = false;
            birthMessages.Clear();
            selections = 0;
            request.PawnKindDefGetter = _ => { selections++; return kind; };
            SSCFertilityGenerationPatches.GenerateRjw(request, pregnancy);
            Equal(1, selections);
            Require(birthRequest.FixedGender == null && birthRequest.KindDef == kind);
            animal.RaceProps.hasGenders = true;
            kind.fixedGender = Gender.Female;
            SSCFertilityGenerationPatches.GenerateRjw(NewbornRequest(kind), pregnancy);
            Require(birthRequest.FixedGender == null && kind.fixedGender == Gender.Female);
            kind.fixedGender = null;
            animal.RaceProps.forceGender = Gender.Female;
            SSCFertilityGenerationPatches.GenerateRjw(NewbornRequest(kind), pregnancy);
            Require(birthRequest.FixedGender == null && birthMessages.Count == 0);
        });
        Check("birth nested and sequential babies award once per delivery and later deliveries still advance", () =>
        {
            var mother = BirthMother(.4f); var comp = mother.TryGetComp<CompSexSlaveTraining>();
            var outer = SSCFertilityBirthUtility.Begin(mother);
            for (int i = 0; i < 2; i++)
            {
                var inner = SSCFertilityBirthUtility.Begin(mother, ImprintPawn(), true);
                inner.Observe(ImprintPawn(age: 0)); inner.Finish(null);
                Near(.4f, comp.specializationProgress);
            }
            outer.Finish(null); outer.Finish(null); Near(.48f, comp.specializationProgress);
            var next = SSCFertilityBirthUtility.Begin(mother); next.Observe(ImprintPawn(age: 0)); next.Finish(null);
            Near(.56f, comp.specializationProgress);
        });
        Check("birth no live result skipped original and exceptional exits do not award or leak scope", () =>
        {
            var mother = BirthMother(.3f); var comp = mother.TryGetComp<CompSexSlaveTraining>();
            var scope = SSCFertilityBirthUtility.Begin(mother);
            Harmony_FertilityNativeBirth.Postfix(ImprintPawn(age: 0), false, scope); scope.Finish(null); Near(.3f, comp.specializationProgress);
            scope = SSCFertilityBirthUtility.Begin(mother); Harmony_FertilityNativeBirth.Postfix(new Corpse(), true, scope); scope.Finish(null); Near(.3f, comp.specializationProgress);
            scope = SSCFertilityBirthUtility.Begin(mother); scope.Observe(ImprintPawn(age: 0)); scope.Finish(new InvalidOperationException("boundary"));
            Near(.3f, comp.specializationProgress); Require(SSCFertilityBirthUtility.CurrentFather(mother) == null);
            scope = SSCFertilityBirthUtility.Begin(mother); birthSpawnSucceeded = false;
            Require(!Harmony_FertilityRjwBirth.Spawn(ImprintPawn(age: 0), mother, null)); scope.Finish(null); Near(.3f, comp.specializationProgress);
            scope = SSCFertilityBirthUtility.Begin(mother); birthSpawnSucceeded = true;
            Require(Harmony_FertilityRjwBirth.Spawn(ImprintPawn(age: 0), mother, null)); scope.Finish(null); Near(.38f, comp.specializationProgress);
        });
        Check("birth delivery token rejects personality replacement before awarding progress", () =>
        {
            var mother = BirthMother(.3f); var comp = mother.TryGetComp<CompSexSlaveTraining>();
            var scope = SSCFertilityBirthUtility.Begin(mother); scope.Observe(ImprintPawn(age: 0));
            AdvancePersonalityToken(mother);
            scope.Finish(null); Near(.3f, comp.specializationProgress);
        });
        Check("birth generation callback cannot grant imprint using the previous personality context", () =>
        {
            var mother = BirthMother(); var father = ImprintPawn();
            birthGenerationCallback = _ => AdvancePersonalityToken(mother);
            try
            {
                var baby = SSCFertilityOffspringUtility.Generate(NewbornRequest(father.kindDef), mother, father);
                Equal(mother.def, baby.def); Equal(SSCImprintKind.None, SSCImprintUtility.GetKind(baby));
                Require(SSCUterusDevelopmentUtility.Find(mother).OffspringImprintEnabled);
            }
            finally { birthGenerationCallback = null; }
        });
        Check("birth pregnancy and labor preserve excretion preparation and reject both extraction routes", () =>
        {
            var mother = BirthMother(.3f);
            var preparation = new Hediff_SSC_PersonalityExcreting { def = SSCDefOf.SSC_PersonalityExcreting, pawn = mother };
            mother.health.AddHediff(preparation); preparation.Severity = 1;
            var pregnancy = NewPregnancy(mother, "PregnantHuman");
            Require(!SSCPersonalityExcretionAdmission.CanExtract(mother)); Require(!preparation.ShouldRemove);
            ExcretionUtility.DoExcretion(mother);
            var driver = Bare<JobDriver_PE>(); driver.pawn = ImprintPawn(); driver.job = new Verse.AI.Job { targetA = mother };
            AccessTools.Method(typeof(JobDriver_PE), "CompletePersonalityExtraction").Invoke(driver, null);
            Require(mother.health.hediffSet.hediffs.Contains(preparation)); Near(1, preparation.Severity);
            SSCDefOf.SSC_InducePersonalityExcretion ??= new RecipeDef { defName = "SSC_InducePersonalityExcretion" };
            var surgery = new Recipe_AddHediff { recipe = SSCDefOf.SSC_InducePersonalityExcretion };
            Require(!Harmony_MasterBlocksExcretionOperation.Prefix(surgery, mother));
            mother.health.RemoveHediff(pregnancy);
            var labor = mother.health.AddHediff(HediffDefOf.PregnancyLaborPushing);
            Require(!SSCPersonalityExcretionAdmission.CanExtract(mother)); Require(!preparation.ShouldRemove);
            Require(!SSCUterusDevelopmentUtility.TrySetFertilityEnabled(mother, false, out _));
            SSCPersonalityExcretionAdmission.RemoveForbiddenPreparation(mother); Require(mother.health.hediffSet.hediffs.Contains(preparation));
            mother.health.RemoveHediff(labor); Require(SSCPersonalityExcretionAdmission.CanExtract(mother));
        });
        Check("birth actual native and RJW IL install local adapters and preserve branch entry", () =>
        {
            var method = AccessTools.Method(typeof(PregnancyUtility), nameof(PregnancyUtility.ApplyBirthOutcome));
            var codes = PatchProcessor.GetOriginalInstructions(method).ToList();
            var generate = AccessTools.Method(typeof(PawnGenerator), nameof(PawnGenerator.GeneratePawn), new[] { typeof(PawnGenerationRequest) });
            int at = codes.FindIndex(c => c.Calls(generate)); Require(at >= 0);
            // 跳转到生成调用时应先压入已验证的分娩参数，再执行 SSC 包装器。
            var label = new DynamicMethod("birth_labels", typeof(void), Type.EmptyTypes).GetILGenerator().DefineLabel(); codes[at].labels.Add(label);
            var rewritten = Harmony_FertilityNativeGeneration.Transpiler(codes).ToList();
            Require(rewritten[at].labels.Contains(label)); Require(rewritten[at + 2].Calls(AccessTools.Method(typeof(SSCFertilityGenerationPatches), "GenerateNative")));
            foreach (Type type in new[] { typeof(Harmony_FertilityNativeGeneration), typeof(Harmony_FertilityRjwGeneration), typeof(Harmony_FertilityNativeBirth),
                typeof(Harmony_FertilityLaborBirthScope), typeof(Harmony_FertilityRitualBirthScope), typeof(Harmony_FertilityRjwBirth) })
                harmony.CreateClassProcessor(type).Patch();
            var current = PatchProcessor.GetCurrentInstructions(method).ToList();
            Equal(1, current.Count(c => c.Calls(AccessTools.Method(typeof(SSCFertilityGenerationPatches), "GenerateNative"))));
            var rjw = AccessTools.Method(typeof(rjw.Hediff_BasePregnancy), "GenerateBabies");
            Equal(1, PatchProcessor.GetCurrentInstructions(rjw).Count(c => c.Calls(AccessTools.Method(typeof(SSCFertilityGenerationPatches), "GenerateRjw"))));
            foreach (var target in Harmony_FertilityRjwBirth.TargetMethods())
                Equal(1, PatchProcessor.GetCurrentInstructions(target).Count(c => c.Calls(AccessTools.Method(typeof(Harmony_FertilityRjwBirth), "Spawn"))));
        });
        AnimalBirthImprintTests();
        BirthExtractionReviewTests(harmony);
    }

    // 真实运行 RJW 的 GiveBirth 循环及 SSC 安装的放置补丁。只隔离依赖完整世界的
    // 产后记录、地图放置和亲属关系；未生成在地图上的动物仍应能获得身体印记。
    private sealed class TestAnimalPregnancy : rjw.Hediff_BestialPregnancy
    {
        public override void PostBirth(Pawn mother, Pawn father, Pawn baby) { }
    }

    private static Pawn AnimalNewborn(bool organic = true)
    {
        var baby = NewPawn();
        baby.def = Bare<ThingDef>();
        baby.def.defName = "AnimalNewborn" + baby.thingIDNumber;
        baby.def.category = ThingCategory.Pawn;
        baby.def.race = new RaceProperties { intelligence = Intelligence.Animal, body = human.race.body };
        var corpses = Bare<ThingCategoryDef>();
        corpses.defName = "CorpsesAnimal";
        AccessTools.Field(typeof(RaceProperties), "fleshType").SetValue(baby.RaceProps,
            new FleshTypeDef { defName = organic ? "Normal" : "Mechanoid", isOrganic = organic, corpseCategory = corpses });
        return baby;
    }

    private static void AnimalBirthImprintTests()
    {
        Check("birth animal and mixed litters award eight points once even with imprint locked or a stillbirth", () =>
        {
            var mother = BirthMother(.3f);
            var comp = mother.TryGetComp<CompSexSlaveTraining>();
            void Deliver(params Pawn[] babies)
            {
                var scope = SSCFertilityBirthUtility.Begin(mother);
                foreach (var baby in babies) scope.Observe(baby);
                scope.Finish(null);
            }
            // 放置时存活、结算前死亡也不能计入进度。混合胎再验证放置时已死亡的情况。
            var dead = AnimalNewborn();
            var interrupted = SSCFertilityBirthUtility.Begin(mother);
            interrupted.Observe(dead);
            dead.health.SetDead();
            interrupted.Finish(null);
            Near(.3f, comp.specializationProgress);
            Deliver(AnimalNewborn(), AnimalNewborn());
            Near(.38f, comp.specializationProgress);
            Deliver(dead, AnimalNewborn(), ImprintPawn(age: 0));
            Near(.46f, comp.specializationProgress);
        });
        // --birth 不依赖欲兽专项的加载顺序。此处只提供健康定义，完整成长曲线和 XML
        // 初值继续由 --desire-beast 读取与验证，不在分娩夹具再加载全部属性和训练定义。
        var previous = DesireBeastDefOf.SSC_Hediff_DesireBeast;
        var relationsDisabled = rjw.RJWSettings.Disable_bestiality_pregnancy_relations;
        var spawn = birthSpawnSucceeded;
        try
        {
            var def = DesireBeastDefOf.SSC_Hediff_DesireBeast = new HediffDef
            {
                defName = "SSC_Hediff_DesireBeast", hediffClass = typeof(Hediff_DesireBeast),
                initialSeverity = .01f, maxSeverity = 1f
            };
            rjw.RJWSettings.Disable_bestiality_pregnancy_relations = true;
            Check("birth RJW litter grants one active beast mark per flesh animal without taming or resetting growth", () =>
            {
                var mother = BirthMother();
                var first = AnimalNewborn(); var second = AnimalNewborn(); var inorganic = AnimalNewborn(false);
                // 1.7 的 RaceProperties.Animal 本身就要求 IsFlesh。保持相同智力，
                // 只更换肉体类型，确认非血肉个体没有因共用同一胎次而获得改造。
                Require(inorganic.RaceProps.intelligence == Intelligence.Animal && !inorganic.RaceProps.IsFlesh);
                var existing = AnimalNewborn();
                var mark = existing.health.AddHediff(def); mark.Severity = .61f;
                var pregnancy = new TestAnimalPregnancy
                {
                    pawn = mother, father = AnimalNewborn(), def = HediffDefOf.Pregnant,
                    babies = new List<Pawn> { first, second, existing, inorganic }
                };
                mother.health.hediffSet.hediffs.Add(pregnancy);
                birthSpawnSucceeded = true;
                pregnancy.GiveBirth();
                foreach (var baby in new[] { first, second })
                {
                    var granted = DesireBeastControlUtility.ActiveOn(baby);
                    Require(granted != null && baby.Faction == null && baby.drafter == null);
                    Near(.01f, granted.Severity);
                }
                Require(!inorganic.health.hediffSet.HasHediff(def));
                Equal(mark, existing.health.hediffSet.hediffs.Single(h => h.def == def));
                Near(.61f, mark.Severity);
            });
            Check("birth animal imprint requires successful delivery and the original eligible mother", () =>
            {
                var mother = BirthMother(); var baby = AnimalNewborn();
                // 每次都走同一个生产放置入口，分别验证放置失败、分娩中断和人格更换。
                void Deliver(bool placed, Exception error = null, Action afterSpawn = null)
                {
                    var scope = SSCFertilityBirthUtility.Begin(mother);
                    birthSpawnSucceeded = placed;
                    try
                    {
                        Equal(placed, Harmony_FertilityRjwBirth.Spawn(baby, mother, null));
                        afterSpawn?.Invoke();
                    }
                    finally { scope.Finish(error); }
                    Require(!baby.health.hediffSet.HasHediff(def));
                }
                Deliver(false);
                Deliver(true, new InvalidOperationException("aborted birth"));
                Deliver(true, afterSpawn: () => AdvancePersonalityToken(mother));
                // 生命状态可能在放置成功后、RJW 产后回调返回前发生变化。
                Deliver(true, afterSpawn: () => baby.health.SetDead());
                baby = AnimalNewborn();
                mother = BirthMother(.3f);
                Deliver(true);
                mother = BirthMother();
                SetPreconceptionImprint(mother, false);
                Deliver(true);
            });
        }
        finally
        {
            birthSpawnSucceeded = spawn;
            rjw.RJWSettings.Disable_bestiality_pregnancy_relations = relationsDisabled;
            DesireBeastDefOf.SSC_Hediff_DesireBeast = previous;
        }
    }
}
