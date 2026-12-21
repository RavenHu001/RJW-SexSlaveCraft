// AI 辅助生成：接入真实技能驱动、RJW Initialize、SSC 生成包装器及健康列表。
using HarmonyLib;
using RimWorld;
using rjw;
using SexSlaveCraft;
using Verse;
using Verse.AI;
using ParentSource = rjw.Hediff_BasePregnancy.DnaGivingParent;
using AnimalMode = rjw.RJWPregnancySettings.BestialPregnancy;

internal static partial class Program
{
    private static bool skillNoInteraction, failAnimalGeneration;
    private static ParentSource? observedAnimalSource;
    private static Action<Hediff_BasePregnancy> skillLitterCallback;
    private static Action<Pawn> skillDestroyCallback;

    // 只隔离销毁末端，记录生产代码实际试图回收的对象和顺序，避免启动完整地图清理。
    private static bool SkillDestroyBoundary(Pawn __instance)
    {
        if (skillDestroyCallback == null) return true;
        skillDestroyCallback(__instance);
        return false;
    }

    // 直接使用无训练组件、无欲兽化记录的普通动物。成年点、RJW 种族成熟判断和
    // 任务对象都用实际游戏类型，不借用类人角色的年龄或生育资格。
    private static Pawn SkillAnimal()
    {
        var target = AnimalNewborn();
        PrepareMatureAnimal(target);
        target.RaceProps.lifeStageAges[0].minAge = .5f;
        target.ageTracker.AgeBiologicalTicks = target.ageTracker.AdultMinAgeTicks;
        target.RaceProps.gestationPeriodDays = 10;
        target.RaceProps.hasGenders = true;
        target.jobs = new Pawn_JobTracker(target);
        target.stances = new Pawn_StanceTracker(target);
        target.pather = new Pawn_PathFollower(target);
        target.mindState = new Pawn_MindState(target);
        skillPawns.Add(target);
        return target;
    }

    // 世界生成和随机遗传为边界，记录 SSC 实际交给 RJW 的亲代参数。
    // 生产 Initialize 在进入本方法之前已挂载妊娠，可复现只有空记录的异常窗口。
    private static bool SkillAnimalLitter(Hediff_BasePregnancy __instance, ParentSource __0)
    {
        if (!skillPawns.Contains(__instance.pawn)) return true;
        observedAnimalSource = __0;
        if (failAnimalGeneration) throw new InvalidOperationException("simulated litter failure");
        var parent = __0 == ParentSource.Father ? __instance.father : __instance.pawn;
        var baby = SSCFertilityGenerationPatches.GenerateRjw(NewbornRequest(parent.kindDef), __instance);
        __instance.babies.Add(baby);
        skillLitterCallback?.Invoke(__instance);
        return false;
    }

    private static void AnimalConceptionTests(Harmony harmony)
    {
        var saved = (RJWSettings.bestiality_enabled, RJWPregnancySettings.bestial_pregnancy,
            RJWPregnancySettings.use_parent_method, RJWPregnancySettings.bestiality_DNA_inheritance);
        var generate = AccessTools.Method(typeof(Hediff_BasePregnancy), "GenerateBabies");
        var hook = AccessTools.Method(typeof(Program), nameof(SkillAnimalLitter));
        // 完整宿主可能先运行过孕期倍率专项，移除它的生成和亲代替身，防止抢先返回。
        harmony.Unpatch(generate, AccessTools.Method(typeof(Program), nameof(GeneratePregnancyBabiesBoundary)));
        harmony.Unpatch(AccessTools.Method(typeof(Hediff_BasePregnancy), nameof(Hediff_BasePregnancy.SelectDnaGivingParent)),
            AccessTools.Method(typeof(Program), nameof(DnaParentBoundary)));
        harmony.Patch(generate, prefix: new HarmonyMethod(hook));
        try
        {
            RJWSettings.bestiality_enabled = true;
            RJWPregnancySettings.bestial_pregnancy = AnimalMode.Limited;
            Check("conception respects RJW mode for either partner and stays on RJW when Biotech is absent", () =>
            {
                const string option = "UseVanillaPregnancyWithoutBiotechDLCCheck";
                var setting = AccessTools.Field(typeof(RJWPregnancySettings), option);
                object savedMode = setting.GetValue(null);
                bool biotech = ModsConfig.BiotechActive;
                try
                {
                    setting.SetValue(null, false);
                    var (mother, father, ability, _) = SkillRequest();
                    SetPreconceptionChoices(mother, SSCOffspringGender.Male, SSCOffspringSpeciesSource.Partner, true);
                    var driver = Scene(mother, true);
                    Require(driver.CompleteScene());
                    var pregnancy = mother.health.hediffSet.hediffs.OfType<Hediff_HumanlikePregnancy>().Single();
                    Require(pregnancy.father == father && observedAnimalSource == ParentSource.Father);
                    Equal(Gender.Male, pregnancy.babies.Single().gender);
                    Equal(0, skillPregnancyCalls);
                    Equal(FertilityAbilityUtility.CooldownTicks, ability.CooldownTicksRemaining);
                    driver.CleanupScene();
                    // 切回原版只改变下次命令，不转换已保存的实例。
                    setting.SetValue(null, true);
                    Require(mother.health.hediffSet.hediffs.Contains(pregnancy) && !FertilityAbilityUtility.CanUse(mother, out _));
                    SetStatic(typeof(ModsConfig), "biotechActive", false);
                    (mother, father, ability, _) = SkillRequest(true);
                    SetPreconceptionChoices(mother, SSCOffspringGender.Female, SSCOffspringSpeciesSource.Self, false);
                    driver = Scene(mother, true);
                    Require(driver.CompleteScene() && observedAnimalSource == ParentSource.Mother);
                    var beast = mother.health.hediffSet.hediffs.OfType<Hediff_BestialPregnancy>().Single();
                    Equal(mother.def, beast.babies.Single().def);
                    Equal(0, skillPregnancyCalls);
                    driver.CleanupScene();
                }
                finally { SetStatic(typeof(ModsConfig), "biotechActive", biotech); setting.SetValue(null, savedMode); }
            });
            Check("conception animal admission honors age, interaction and pregnancy switches before installing receiver", () =>
            {
                var (mother, animal, ability, _) = SkillRequest(true);
                Require(ability.def.verbProperties.targetParams.canTargetAnimals);
                Require(ability.verb.ValidateTarget(animal, false));
                animal.ageTracker.AgeBiologicalTicks--;
                Require(!ability.verb.ValidateTarget(animal, false));
                animal.ageTracker.AgeBiologicalTicks++;
                RJWSettings.bestiality_enabled = false;
                Require(!ability.verb.ValidateTarget(animal, false));
                RJWSettings.bestiality_enabled = true;
                RJWPregnancySettings.bestial_pregnancy = AnimalMode.None;
                Require(!ability.verb.ValidateTarget(animal, false));
                RJWPregnancySettings.bestial_pregnancy = AnimalMode.Limited;
                skillNoInteraction = true;
                try { Scene(mother); }
                finally { skillNoInteraction = false; }
                Require(animal.CurJob == null && mother.CurJob == null);
                Equal(0, ability.CooldownTicksRemaining);
                // 已经安装接收任务的对象若在结算前离图，旧命令不得补交，也不能扣冷却。
                (mother, animal, ability, _) = SkillRequest(true);
                var driver = Scene(mother, true);
                Require(driver.OwnReceiver);
                skillPawns.Remove(animal);
                try { Require(!driver.CompleteScene() && !mother.IsPregnant()); }
                finally { skillPawns.Add(animal); driver.CleanupScene(); }
                Equal(0, ability.CooldownTicksRemaining);
            });
            Check("conception rejects drafted or queued animals with feedback and preserves new orders on approach", () =>
            {
                var (mother, animal, ability, _) = SkillRequest(true);
                // 直接准备已征召状态，绕开隔离地图中不可用的征召音效和工作清理。
                animal.drafter = new Pawn_DraftController(animal);
                var drafted = AccessTools.Field(typeof(Pawn_DraftController), "draftedInt");
                drafted.SetValue(animal.drafter, true);
                birthMessages.Clear();
                Require(!ability.verb.ValidateTarget(animal, false) && birthMessages.Count == 0);
                Require(!ability.verb.ValidateTarget(animal, true) && birthMessages.Count == 1);
                Require(!FertilityAbilityUtility.CanTarget(mother, animal, out var reason));
                Equal("SSC_FertilitySkill_AnimalDrafted", reason);
                drafted.SetValue(animal.drafter, false);
                Require(ability.verb.ValidateTarget(animal, false));
                var order = JobMaker.MakeJob(new JobDef { defName = "TestAnimalOrder" });
                animal.jobs.jobQueue.EnqueueLast(order);
                Require(!FertilityAbilityUtility.CanTarget(mother, animal, out reason));
                Equal("SSC_FertilitySkill_AnimalBusy", reason);
                Scene(mother);
                Equal(2, birthMessages.Count);
                Require(mother.CurJob == null && animal.CurJob == null && animal.jobs.jobQueue[0].job == order);
                Equal(0, ability.CooldownTicksRemaining);
            });
            Check("conception rechecks eligibility after callbacks without rejecting its own receiver", () =>
            {
                var (mother, animal, ability, _) = SkillRequest(true);
                skillSelectCallback = () => animal.jobs.jobQueue.EnqueueLast(JobMaker.MakeJob(new JobDef()));
                Scene(mother);
                Require(mother.CurJob == null && animal.CurJob == null && animal.jobs.jobQueue.Any());
                Equal(0, ability.CooldownTicksRemaining);

                (mother, animal, ability, _) = SkillRequest(true);
                var driver = Scene(mother, true);
                Require(driver.OwnReceiver);
                // 结算回调关闭妊娠，应在产生成果前重新核对，拒绝后不消耗冷却。
                skillProcessCallback = () => RJWPregnancySettings.bestial_pregnancy = AnimalMode.None;
                try { Require(!driver.CompleteScene() && skillProcessCalls == 1 && !mother.IsPregnant()); }
                finally { RJWPregnancySettings.bestial_pregnancy = AnimalMode.Limited; driver.CleanupScene(); }
                Equal(0, ability.CooldownTicksRemaining);
            });
            Check("conception limited mode allows only the skill to create a partner litter and charge once", () =>
            {
                var (mother, animal, ability, _) = SkillRequest(true);
                Require(!PregnancyHelper.BeastialPregnancyPossible(mother, animal));
                SetPreconceptionChoices(mother, SSCOffspringGender.Male, SSCOffspringSpeciesSource.Partner, true);
                var driver = Scene(mother, true);
                Require(driver.CompleteScene() && !driver.CompleteScene());
                var pregnancy = mother.health.hediffSet.hediffs.OfType<Hediff_BestialPregnancy>().Single();
                Require(pregnancy.father == animal && observedAnimalSource == ParentSource.Father);
                var baby = pregnancy.babies.Single();
                Equal(animal.def, baby.def); Equal(Gender.Male, baby.gender);
                Require(pregnancy.p_end_tick > pregnancy.p_start_tick && !PregnancyHelper.BeastialPregnancyPossible(mother, animal));
                Equal(0, skillNaturalCalls); Equal(0, skillPregnancyCalls);
                Equal(FertilityAbilityUtility.CooldownTicks, ability.CooldownTicksRemaining);
                driver.CleanupScene();
            });
            Check("conception natural uses RJW inheritance while self retains the original human pregnancy parents", () =>
            {
                RJWPregnancySettings.bestial_pregnancy = AnimalMode.Unlimited;
                RJWPregnancySettings.use_parent_method = true;
                RJWPregnancySettings.bestiality_DNA_inheritance = 0f;
                var (mother, animal, _, _) = SkillRequest(true);
                observedAnimalSource = null;
                var driver = Scene(mother, true);
                Require(driver.CompleteScene() && observedAnimalSource == ParentSource.Father);
                driver.CleanupScene();
                (mother, animal, _, _) = SkillRequest(true);
                SetPreconceptionChoices(mother, SSCOffspringGender.Female, SSCOffspringSpeciesSource.Self, true);
                driver = Scene(mother, true);
                Require(driver.CompleteScene());
                var pregnancy = mother.health.hediffSet.hediffs.OfType<Hediff_Pregnant>().Single();
                Require(pregnancy.Mother == mother && pregnancy.Father == animal);
                driver.CleanupScene();
            });
            Check("conception interrupted RJW initialization removes only the incomplete record and leaves cooldown ready", () =>
            {
                var (mother, _, ability, _) = SkillRequest(true);
                SetPreconceptionChoices(mother, SSCOffspringGender.Natural, SSCOffspringSpeciesSource.Partner, false);
                var driver = Scene(mother, true);
                observedAnimalSource = null;
                failAnimalGeneration = true;
                try { Require(!driver.CompleteScene()); }
                finally { failAnimalGeneration = false; driver.CleanupScene(); }
                Require(observedAnimalSource == ParentSource.Father && !mother.IsPregnant());
                Require(FertilityAbilityUtility.CanUse(mother, out _));
                Equal(0, ability.CooldownTicksRemaining);
            });
            Check("conception dead litter rolls back despite a destroy exception and skips transferred offspring", () =>
            {
                var (mother, _, ability, _) = SkillRequest(true);
                SetPreconceptionChoices(mother, SSCOffspringGender.Natural, SSCOffspringSpeciesSource.Partner, false);
                var driver = Scene(mother, true);
                var destroy = AccessTools.Method(typeof(Pawn), nameof(Pawn.Destroy));
                var boundary = AccessTools.Method(typeof(Program), nameof(SkillDestroyBoundary));
                var attempts = new List<Pawn>();
                Pawn first = null, second = AnimalNewborn(), moved = AnimalNewborn(), placed = AnimalNewborn();
                var worldPawn = AnimalNewborn();
                var held = AnimalNewborn();
                var world = Find.WorldPawns;
                // 只准备实际名册和容器归属，避免启动世界角色的自动治疗和地图通知。
                var alive = (HashSet<Pawn>)AccessTools.Field(world.GetType(), "pawnsAlive").GetValue(world);
                bool usedDiscard = true;
                Hediff_BasePregnancy original = null;
                skillLitterCallback = pregnancy =>
                {
                    original = pregnancy;
                    first = pregnancy.babies.Single();
                    first.health.SetDead();
                    pregnancy.babies.AddRange(new[] { moved, placed, worldPawn, held, second });
                };
                // 仅首只死亡，其他个体起初仍然有效。回收首只时模拟外部代码转移两只并抛错。
                skillDestroyCallback = baby =>
                {
                    attempts.Add(baby);
                    usedDiscard &= world.IsBeingDiscarded(baby);
                    if (baby != first) return;
                    original.babies.Remove(moved);
                    skillPawns.Add(placed);
                    alive.Add(worldPawn);
                    held.holdingOwner = new ThingOwner<Pawn>();
                    throw new InvalidOperationException("simulated destroy callback");
                };
                harmony.Patch(destroy, prefix: new HarmonyMethod(boundary));
                try
                {
                    Require(!driver.CompleteScene());
                    Require(usedDiscard && attempts.SequenceEqual(new[] { first, second }));
                    Require(!world.IsBeingDiscarded(first) && !world.IsBeingDiscarded(second));
                    Require(world.Contains(worldPawn) && !held.Discarded);
                    Require(!mother.IsPregnant() && FertilityAbilityUtility.CanUse(mother, out _));
                    Equal(0, ability.CooldownTicksRemaining);
                }
                finally
                {
                    skillDestroyCallback = null;
                    skillLitterCallback = null;
                    harmony.Unpatch(destroy, boundary);
                    alive.Remove(worldPawn);
                    skillPawns.Remove(placed);
                    driver.CleanupScene();
                }
            });
        }
        finally
        {
            harmony.Unpatch(generate, hook);
            (RJWSettings.bestiality_enabled, RJWPregnancySettings.bestial_pregnancy,
                RJWPregnancySettings.use_parent_method, RJWPregnancySettings.bestiality_DNA_inheritance) = saved;
        }
    }
}
