// AI 辅助生成：实际Orgasm、摄入、需求写入和RJW Scribe；只隔离整场声效及世界服务。
using System.Xml;
using System.Xml.Linq;
using HarmonyLib;
using RimWorld;
using rjw;
using SexSlaveCraft;
using Verse;
using Verse.AI;

internal static partial class Program
{
    private static Action gelAfterBoost, gelAfterCorruptionWrite;
    private static Action<JobDriver_Sex> gelLoadSetup;
    private static float dailyCorruptionBudget;

    private static void GelFourthStepTests(string repo, Harmony harmony)
    {
        var previous = SSCMod.settings; SSCMod.settings = new SSCSettings();
        // 沿原版 XML、ResolveReferences 和 DefOf 绑定，限于本专项定义。
        var xml = new XmlDocument();
        xml.Load(Path.Combine(repo, "1.7/Defs/SSCCorruptionGain.xml"));
        var profiles = xml.DocumentElement.ChildNodes.OfType<XmlElement>()
            .Select(node => DirectXmlToObject.ObjectFromXml<SSCCorruptionGainDef>(node, false)).ToArray();
        foreach (var profile in profiles)
        {
            profile.ResolveReferences();
            DefDatabase<SSCCorruptionGainDef>.Add(profile);
        }
        AccessTools.Method(typeof(DefOfHelper), "BindDefsFor").Invoke(null, new object[] { typeof(SSCCorruptionGainDefOf) });
        // 分区不能依赖第三批空壳用例先登记这个夹具。
        const string hollowDefName = "Hediff_SSC_PersonalityExcreted_Done";
        SSCDefOf.SSC_PersonalityExcreted_Done ??= DefDatabase<HediffDef>.GetNamedSilentFail(hollowDefName) ??
            AddGelDef(new HediffDef { defName = hollowDefName, hediffClass = typeof(Hediff), initialSeverity = 1 });
        var sideEffects = new[] { AccessTools.Method(typeof(JobDriver_Sex), "PlayCumSound"),
            AccessTools.Method(typeof(JobDriver_Sex), "PlayOrgasmVoice"), AccessTools.Method(typeof(JobDriver_Sex), "CalculateSatisfactionPerTick"),
            AccessTools.Method(typeof(SexUtility), "SatisfyPersonal") };
        foreach (var method in sideEffects) harmony.Patch(method, prefix: new HarmonyMethod(typeof(Program), nameof(Skip)));
        harmony.Patch(sideEffects[0], prefix: new HarmonyMethod(typeof(Program), nameof(GelOrgasmSideEffect)));
        var boost = AccessTools.Method(typeof(HediffComp_SSCCorruptionGelProduction), "ApplySceneBoost");
        var write = AccessTools.Method(typeof(Need_Corruption), nameof(Need_Corruption.SetCorruption));
        var baseExpose = AccessTools.Method(typeof(JobDriver), nameof(JobDriver.ExposeData));
        bool skipped = Harmony.GetPatchInfo(baseExpose)?.Prefixes.Any(p => p.PatchMethod == AccessTools.Method(typeof(Program), nameof(Skip))) == true;
        if (!skipped) harmony.Patch(baseExpose, prefix: new HarmonyMethod(typeof(Program), nameof(Skip)));
        var lookup = AccessTools.Method(typeof(GenTypes), nameof(GenTypes.GetTypeInAnyAssembly));
        // 同一映射已由早期真实存档分区安装时只借用，不在结束后撤掉原边界。
        bool hadRjwTypeBoundary = Harmony.GetPatchInfo(lookup)?.Prefixes.Any(p => p.PatchMethod == AccessTools.Method(typeof(Program), nameof(RjwScribeTypeBoundary))) == true;
        if (!hadRjwTypeBoundary) harmony.Patch(lookup, prefix: new HarmonyMethod(typeof(Program), nameof(RjwScribeTypeBoundary)));
        harmony.Patch(boost, postfix: new HarmonyMethod(typeof(Program), nameof(GelAfterBoostCallback)));
        harmony.Patch(write, postfix: new HarmonyMethod(typeof(Program), nameof(GelAfterCorruptionCallback)));
        try
        {
            Check("daily scoring retains its planned will budget while actual corruption saturates at 100%", CorruptionDailyBudgetTest);
            CorruptionNeedLoadTests();
            Check("gel records only its own successful orgasm and writes only at interruption", () =>
            {
                var p = GelConsumer(); var need = GelUseNeed(p); GelDose(p); var d = GelUseDriver(p);
                var partner = GelConsumer(); var other = GelUseNeed(partner); GelMiddleDose(partner);
                d.PartnerPawn = partner; d.Sexprops.partner = partner; d.job.targetA = partner;
                d.Orgasm(); Near(0, need.CurLevel);
                GelFire(d); Near(0, need.CurLevel); Near(0, other.CurLevel);
                d.Cleanup(JobCondition.InterruptForced); Near(.005f, need.CurLevel); Near(0, other.CurLevel);
                d.Cleanup(JobCondition.Succeeded); Near(.005f, need.CurLevel);
            });
            Check("gel production keeps its own claim while short-interval consumption reaches scene cap", () =>
            {
                var d = GelDriver(); var p = d.pawn; var need = GelUseNeed(p); GelMiddleDose(p);
                for (int i = 0; i < 6; i++) GelFire(d);
                Near(0, need.CurLevel); Near(.1f, (float)GelComp(p).BatchProgress);
                d.Cleanup(JobCondition.Succeeded); Near(.05f, need.CurLevel);
            });
            Check("gel downgrade stops further gain and expiry retains pending points", () =>
            {
                var p = GelConsumer(); var need = GelUseNeed(p); GelMiddleDose(p); GelDose(p); var d = GelUseDriver(p);
                for (int i = 0; i < 4; i++) GelFire(d);
                var effect = SSCCorruptionGelEffectUtility.Find(p);
                effect.Severity = .5f; GelFire(d);
                p.health.RemoveHediff(effect);
                Near(0, need.CurLevel); d.Cleanup(JobCondition.InterruptForced); Near(.08f, need.CurLevel);
            });
            Check("gel upgrade opens only the remaining allowance and final gain clips at 100%", () =>
            {
                var p = GelConsumer(); var need = GelUseNeed(p); GelDose(p); var d = GelUseDriver(p);
                for (int i = 0; i < 5; i++) GelFire(d);
                GelDose(p); GelDose(p);
                for (int i = 0; i < 5; i++) GelFire(d);
                Near(0, need.CurLevel); need.SetCorruption(.8f);
                d.Cleanup(JobCondition.Succeeded); Near(.9f, need.CurLevel);
                var next = GelUseDriver(p); need.SetCorruption(.999f); GelFire(next);
                Near(.999f, need.CurLevel); next.Cleanup(JobCondition.Incompletable); Near(1f, need.CurLevel);
            });
            Check("gel event uses the initial stage and does not count medicine first received in the callback", () =>
            {
                var p = GelConsumer(); var need = GelUseNeed(p); var d = GelUseDriver(p);
                gelOrgasmCallback = () => GelDose(p); GelFire(d);
                gelOrgasmCallback = () => GelDose(p); GelFire(d);
                Near(0, need.CurLevel); d.Cleanup(JobCondition.Succeeded); Near(.005f, need.CurLevel);
            });
            Check("gel needs are never created by gain and replacement cannot collect a pending gain", () =>
            {
                var p = GelConsumer(); GelDose(p); var d = GelUseDriver(p);
                var old = GelUseNeed(p); p.needs.AllNeeds.Remove(old); GelFire(d);
                Require(p.needs.TryGetNeed<Need_Corruption>() == null);
                var added = GelUseNeed(p); GelFire(d);
                p.needs.AllNeeds.Remove(added); var replacement = GelUseNeed(p);
                d.Cleanup(JobCondition.InterruptForced); Near(0, replacement.CurLevel);
            });
            Check("gel cannot pass the original reward to a switched identity", () =>
            {
                var p = GelConsumer(); var need = GelUseNeed(p); GelMiddleDose(p); var d = GelUseDriver(p);
                GelFire(d);
                Require(SSCPersonalityRuntimeUtility.TryBeginMutation(p, out var scope)); scope.Dispose();
                d.Cleanup(JobCondition.Succeeded); Near(0, need.CurLevel);
            });
            Check("gel records each nested orgasm's stage and discards a failed orgasm observation", () =>
            {
                var p = GelConsumer(); var need = GelUseNeed(p); GelMiddleDose(p); var d = GelUseDriver(p);
                gelOrgasmCallback = () => { GelDose(p); GelFire(d); }; GelFire(d);
                gelOrgasmCallback = () => throw new InvalidOperationException("gel event failure");
                bool threw = false; try { GelFire(d); } catch (InvalidOperationException) { threw = true; }
                Require(threw); Near(0, need.CurLevel);
                d.Cleanup(JobCondition.InterruptForced); Near(.03f, need.CurLevel);
            });
            Check("settlement claims the scene before a synchronous callback can end it again", () =>
            {
                var p = GelConsumer(); var need = GelUseNeed(p); GelDose(p); var d = GelUseDriver(p); GelFire(d);
                gelAfterCorruptionWrite = () => d.Cleanup(JobCondition.Succeeded);
                d.Cleanup(JobCondition.InterruptForced); Near(.005f, need.CurLevel);
                var replacement = GelUseDriver(p, d.job); GelFire(replacement); replacement.Cleanup(JobCondition.Succeeded);
                Near(.005f, need.CurLevel);
            });
            Check("native Scribe and a same-job driver swap preserve the unclaimed gain and production claim", () =>
            {
                var d = GelDriver(); var p = d.pawn; var need = GelUseNeed(p); GelMiddleDose(p);
                for (int i = 0; i < 4; i++) GelFire(d);
                var restored = GelLoad(GelSave(d), p);
                var replacement = GelUseDriver(p, restored.job);
                restored = GelLoad(GelSave(replacement), p);
                GelFire(restored); GelFire(restored); Near(0, need.CurLevel);
                Near(.1f, (float)GelComp(p).BatchProgress);
                restored.Cleanup(JobCondition.InterruptForced); Near(.05f, need.CurLevel);
                restored = GelLoad(GelSave(restored), p); restored.Cleanup(JobCondition.Succeeded); Near(.05f, need.CurLevel);
            });
            Check("gel native PostLoadInit binds the ledger before SetupToils can replace its driver", () =>
            {
                var d = GelDriver(); var p = d.pawn; var need = GelUseNeed(p); GelMiddleDose(p); GelFire(d);
                var setup = AccessTools.Method(typeof(JobDriver), "SetupToils");
                harmony.Unpatch(baseExpose, AccessTools.Method(typeof(Program), nameof(Skip)));
                harmony.Patch(setup, prefix: new HarmonyMethod(typeof(Program), nameof(GelLoadSetupBoundary)));
                try
                {
                    string path = GelSave(d);
                    gelLoadSetup = loaded => GelUseDriver(p, loaded.job);
                    var restored = GelLoad(path, p);
                    Require(!ReferenceEquals(restored, p.jobs.curDriver));
                    var replacement = (JobDriver_Sex)p.jobs.curDriver;
                    restored = GelLoad(GelSave(replacement), p); GelFire(restored);
                    Near(0, need.CurLevel); Near(.1f, (float)GelComp(p).BatchProgress);
                    restored.Cleanup(JobCondition.Succeeded); Near(.02f, need.CurLevel);
                }
                finally
                {
                    gelLoadSetup = null;
                    harmony.Unpatch(setup, AccessTools.Method(typeof(Program), nameof(GelLoadSetupBoundary)));
                    harmony.Patch(baseExpose, prefix: new HarmonyMethod(typeof(Program), nameof(Skip)));
                }
            });
            Check("an additional Def uses the same recorder and cap without a built-in source ID", () =>
            {
                var p = GelConsumer(); var need = GelUseNeed(p); var ledger = new SSCCorruptionGainLedger();
                var extra = new SSCCorruptionGainDef { defName = "SSC_Test_ExtraGain", gainPerEventPoints = 2, maxPerScenePoints = 3 };
                extra.ResolveReferences();
                SSCCorruptionGainUtility.Record(ledger, extra, extra.TermsAt(0), 2);
                Near(0, need.CurLevel); SSCCorruptionGainUtility.Settle(ledger, need); Near(.03f, need.CurLevel);
                SSCCorruptionGainUtility.Settle(ledger, need); Near(.03f, need.CurLevel);
            });
            PartnerCorruptionTests(repo, harmony);
        }
        finally
        {
            gelOrgasmCallback = gelAfterBoost = gelAfterCorruptionWrite = null; gelLoadSetup = null; SSCMod.settings = previous;
            SSCCorruptionGainDefOf.SSC_CorruptionGain_Gel = SSCCorruptionGainDefOf.SSC_CorruptionGain_Partner = null;
            SSCCorruptionGainDefOf.SSC_CorruptionGain_SlaveOrgasm = SSCCorruptionGainDefOf.SSC_CorruptionGain_DesireInfestation = null;
            var remove = AccessTools.Method(typeof(DefDatabase<SSCCorruptionGainDef>), "Remove");
            foreach (var profile in profiles) remove.Invoke(null, new object[] { profile });
            foreach (var method in sideEffects) harmony.Unpatch(method, AccessTools.Method(typeof(Program), nameof(Skip)));
            harmony.Unpatch(sideEffects[0], AccessTools.Method(typeof(Program), nameof(GelOrgasmSideEffect)));
            harmony.Unpatch(boost, AccessTools.Method(typeof(Program), nameof(GelAfterBoostCallback)));
            harmony.Unpatch(write, AccessTools.Method(typeof(Program), nameof(GelAfterCorruptionCallback)));
            if (!skipped) harmony.Unpatch(baseExpose, AccessTools.Method(typeof(Program), nameof(Skip)));
            if (!hadRjwTypeBoundary) harmony.Unpatch(lookup, AccessTools.Method(typeof(Program), nameof(RjwScribeTypeBoundary)));
        }
    }

    private static void CorruptionDailyBudgetTest()
    {
        var boundary = new Harmony("ssc.tests.corruption.daily-budget");
        var originalSocial = SkillDefOf.Social;
        SkillDefOf.Social ??= new SkillDef { defName = "CorruptionTestSocial" };
        boundary.Patch(AccessTools.Method(typeof(WillReductionUtility), nameof(WillReductionUtility.ApplyWillReductionByCorruptionBand)),
            prefix: new HarmonyMethod(typeof(Program), nameof(CaptureDailyWillBudget)));
        boundary.Patch(AccessTools.PropertyGetter(typeof(SkillRecord), nameof(SkillRecord.TotallyDisabled)),
            prefix: new HarmonyMethod(typeof(Program), nameof(Skip)));
        foreach (var method in AccessTools.GetDeclaredMethods(typeof(Messages)).Where(method => method.Name == nameof(Messages.Message)))
            boundary.Patch(method, prefix: new HarmonyMethod(typeof(Program), nameof(Skip)));
        try
        {
            var master = GelConsumer();
            master.skills = new Pawn_SkillTracker(master);
            if (!master.skills.skills.Any(skill => skill.def == SkillDefOf.Social))
                master.skills.skills.Add(new SkillRecord(master, SkillDefOf.Social));
            master.skills.GetSkill(SkillDefOf.Social).Level = 15;
            var pawn = GelConsumer();
            var need = GelUseNeed(pawn);
            // 此例只走数值结算。没有心情需求时，现有两种评分会自然跳过记忆发放。
            pawn.needs.mood = null;
            foreach (var (oldScoring, budget) in new[] { (false, .12f), (true, .08f) })
            {
                SSCMod.settings.useOldScoring = oldScoring;
                need.SetCorruption(.115f);
                ConditioningUtility.ExecuteOutcome(master, pawn, 150f);
                Near(.115f + budget, need.CurLevel);
                need.SetCorruption(.995f);
                ConditioningUtility.ExecuteOutcome(master, pawn, 150f);
                Near(1f, need.CurLevel);
                Near(budget, dailyCorruptionBudget);
            }
        }
        finally
        {
            SSCMod.settings.useOldScoring = false;
            SkillDefOf.Social = originalSocial;
            boundary.UnpatchAll(boundary.Id);
        }
    }

    private static bool CaptureDailyWillBudget(float corruptionGain)
    {
        dailyCorruptionBudget = corruptionGain;
        return false;
    }

    private static void CorruptionNeedLoadTests()
    {
        Check("first refresh of a legacy corruption need fills the chain floor without regressing severity", () =>
        {
            var pawn = GelConsumer();
            var chain = pawn.health.AddHediff(SSCDefOf.ChainOfSexSlave);
            chain.Severity = .95f;
            var loaded = LoadCorruptionNeed(pawn, "0.89");
            Equal(.89f, loaded.CurLevel);
            Equal(.89f, loaded.HighestCorruptionLevel);
            loaded.NeedInterval();
            loaded.NeedInterval();
            Equal(.9f, loaded.CurLevel);
            Equal(.95f, chain.Severity);
        });

        Check("saved corruption above the old ceiling survives load and old scoring refresh", () =>
        {
            var pawn = GelConsumer();
            var chain = pawn.health.AddHediff(SSCDefOf.ChainOfSexSlave);
            chain.Severity = .2f;
            var loaded = LoadCorruptionNeed(pawn, "0.96", "0.98");
            SSCMod.settings.useOldScoring = true;
            try { loaded.NeedInterval(); }
            finally { SSCMod.settings.useOldScoring = false; }
            Equal(.96f, loaded.CurLevel);
            Equal(.98f, loaded.HighestCorruptionLevel);
            Equal(.2f, chain.Severity);
        });

        Check("native Scribe replaces malformed corruption without losing a valid saved peak", () =>
        {
            var pawn = GelConsumer();
            var chain = pawn.health.AddHediff(SSCDefOf.ChainOfSexSlave);
            chain.Severity = .55f;
            var loaded = LoadCorruptionNeed(pawn, "NaN", "0.95");
            Equal(0f, loaded.CurLevel);
            Equal(.95f, loaded.HighestCorruptionLevel);
            loaded.NeedInterval();
            Equal(.5f, loaded.CurLevel);
            Equal(.55f, chain.Severity);

            loaded = LoadCorruptionNeed(pawn, "0.6", "NaN");
            Equal(.6f, loaded.HighestCorruptionLevel);
        });
    }

    private static Need_Corruption LoadCorruptionNeed(Pawn pawn, string current, string peak = null)
    {
        var previous = GelUseNeed(pawn);
        string path = Path.Combine(saveDirectory, "corruption-need-" + ++nextId + ".xml");
        // 按旧 Need 的原生结构提供 fixture。读取字段、构造和 PostLoadInit 使用真实 Scribe。
        new XElement("CorruptionNeedFixture", new XElement("need", new XElement("def", previous.def.defName),
            new XElement("curLevel", current), peak == null ? null : new XElement("highestCorruptionLevel", peak))).Save(path);
        GelTestCorruption loaded = null;
        Scribe.loader.InitLoading(path);
        Scribe_Deep.Look(ref loaded, "need", pawn);
        Scribe.loader.FinalizeLoading();
        Require(loaded != null && loaded.def != null);
        pawn.needs.AllNeeds.Remove(previous);
        pawn.needs.AllNeeds.Add(loaded);
        return loaded;
    }

    private static void GelMiddleDose(Pawn p)
    {
        GelDose(p);
        GelDose(p);
    }

    private static void GelDose(Pawn p)
    {
        // 生产者夹具此前只需身体；真实摄入还会访问这些原生角色服务。
        p.story ??= new Pawn_StoryTracker(p); p.mindState ??= new Pawn_MindState(p); p.carryTracker ??= new Pawn_CarryTracker(p);
        var item = ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("SSC_CorruptionGel")); item.stackCount = 2;
        item.Ingested(p, 1f); Equal(1, item.stackCount);
    }
    private static Need_Corruption GelUseNeed(Pawn p)
    {
        var def = DefDatabase<NeedDef>.GetNamedSilentFail("GelCorruption");
        if (def == null) { def = new NeedDef { defName = "GelCorruption", needClass = typeof(Need_Corruption) }; DefDatabase<NeedDef>.Add(def); }
        // 注册NeedDef后新建的原生Tracker会自行生成需求，不可往列表再塞一份同类型需求。
        var need = p.needs.TryGetNeed<Need_Corruption>();
        if (need == null) { need = new Need_Corruption(p) { def = def }; p.needs.AllNeeds.Add(need); }
        need.SetCorruption(0, true); return need;
    }
    private static SSCGelTestDriver GelUseDriver(Pawn p, Job job = null)
    {
        p.jobs ??= new Pawn_JobTracker(p);
        var d = new SSCGelTestDriver { pawn = p, job = job ?? new Job { def = gelJob, loadID = ++nextId },
            Sexprops = new SexProps(p, p) { usedCondom = true }, orgasmstick = 1, sex_ticks = 100 };
        p.jobs.curDriver = d; p.jobs.curJob = d.job; return d;
    }
    private static void GelAfterBoostCallback() { var callback = gelAfterBoost; gelAfterBoost = null; callback?.Invoke(); }
    private static void GelAfterCorruptionCallback() { var callback = gelAfterCorruptionWrite; gelAfterCorruptionWrite = null; callback?.Invoke(); }
    private static bool GelLoadSetupBoundary(JobDriver __instance)
    {
        if (__instance is not SSCGelTestDriver driver || Scribe.mode != LoadSaveMode.PostLoadInit) return true;
        var callback = gelLoadSetup; gelLoadSetup = null; callback?.Invoke(driver); return false;
    }

    private static void GelFourthLifecycleTests(Harmony harmony)
    {
        // 人格通用采集会遍历其他特化标签；只提供未携带的中性定义，不替代采集／恢复算法。
        foreach (string name in new[] { "SSC_Hediff_Bus", "SSC_Hediff_Bus_Final", "SSC_Hediff_Cow", "SSC_Hediff_Cow_Final" })
        {
            var field = AccessTools.Field(typeof(SSCDefOf), name);
            if (field.GetValue(null) == null) field.SetValue(null, AddGelDef(new HediffDef { defName = name, hediffClass = typeof(Hediff) }));
        }
        foreach (string pet in new[] { "PetCat", "PetDog", "PetRabbit", "PetFox" })
        foreach (string suffix in new[] { "", "_Final" })
            if (DefDatabase<HediffDef>.GetNamedSilentFail("SSC_Hediff_" + pet + suffix) == null)
                AddGelDef(new HediffDef { defName = "SSC_Hediff_" + pet + suffix, hediffClass = typeof(Hediff) });
        DefDatabase<RecipeDef>.Add(new RecipeDef_PSTag { defName = "GelBodyMedicineCaptureFixture", hediffToAdd = gelEffect });
        var engine = new[] { AccessTools.Method(typeof(Pawn_NeedsTracker), nameof(Pawn_NeedsTracker.AddOrRemoveNeedsAsAppropriate)),
            AccessTools.Method(typeof(Pawn), nameof(Pawn.Notify_DisabledWorkTypesChanged)) }
            .Concat(AccessTools.GetDeclaredMethods(typeof(Messages)).Where(m => m.Name == nameof(Messages.Message) &&
                m.GetParameters().FirstOrDefault()?.ParameterType == typeof(string))).ToArray();
        foreach (var method in engine) harmony.Patch(method, prefix: new HarmonyMethod(typeof(Program), nameof(Skip)));
        try
        {
        Check("gel actual personality capture and processing omit body medicine and scene allowance", () =>
        {
            var p = GelConsumer(); var need = GelUseNeed(p); GelMiddleDose(p); var d = GelUseDriver(p); GelFire(d);
            var original = SSCCorruptionGelEffectUtility.Find(p); original.Severity = .45f;
            var raw = new CompPersonalityStore(); raw.StorePawnData(p); var processed = new CompPersonalityStore(); processed.CopyFrom(raw);
            Require(!raw.hediffTags.ContainsKey(gelEffect) && !processed.hediffTags.ContainsKey(gelEffect));
            Near(0, processed.corruptionLevel); Near(0, processed.highestCorruptionLevel);
            Require(ReferenceEquals(original, SSCCorruptionGelEffectUtility.Find(p))); Near(.45f, original.Severity);
            for (int i = 0; i < 5; i++) GelFire(d);
            d.Cleanup(JobCondition.Succeeded); Near(.05f, need.CurLevel);
        });
        Check("gel actual clone birth cleanup removes copied medicine and inventory while maturation keeps its own", () =>
        {
            var source = GelPawn(); var clone = GelPawn(); GelToggle(source, true); GelToggle(clone, true);
            // 原生克隆仅保留SSC状态；夹具器官也用该前缀，避免新生清理把测试器官当作普通疾病删除。
            var organ = new HediffDef_SexPart { defName = "SSC_GelCloneAnus", hediffClass = typeof(Hediff), genitalFamily = GenitalFamily.Anus };
            AddGelDef(organ); source.health.AddHediff(organ, human.race.body.corePart); clone.health.AddHediff(organ, human.race.body.corePart);
            GelTick(GelComp(source), 60000); GelTick(GelComp(clone), 60000);
            GelMiddleDose(source); GelMiddleDose(clone);
            AccessTools.Method(typeof(RabbitCloneUtility), "PrepareFreshRabbitCloneBody").Invoke(null, new object[] { source, clone });
            Require(SSCCorruptionGelEffectUtility.Find(clone) == null);
            SSCCorruptionGelProductionUtility.EnsureProducer(clone); Require(!GelComp(clone).ProductionEnabled); Near(0, (float)GelComp(clone).BatchProgress);
            GelMiddleDose(clone); var own = SSCCorruptionGelEffectUtility.Find(clone); own.Severity = .45f;
            var link = new HediffComp_RabbitCloneLink(); RabbitCloneUtility.MatureRabbitClone(clone, source, link);
            Require(link.mature && ReferenceEquals(own, SSCCorruptionGelEffectUtility.Find(clone))); Near(.45f, own.Severity);
            Require(!GelComp(clone).ProductionEnabled); Near(0, (float)GelComp(clone).BatchProgress);
        });
        Check("gel full personality insertion keeps host medicine and does not reset its current task allowance", () =>
        {
            var source = GelConsumer(); GelUseNeed(source); GelMiddleDose(source); var sourceDriver = GelUseDriver(source);
            GelFire(sourceDriver); sourceDriver.Cleanup(JobCondition.Succeeded);
            var raw = new CompPersonalityStore(); raw.StorePawnData(source);
            var processed = new CompPersonalityStore(); processed.CopyFrom(raw);
            // 旧档／外部载荷即使强塞药效标签，真实恢复入口也须忽略它。
            processed.hediffTags[gelEffect] = 1;
            var host = GelConsumer(); var need = GelUseNeed(host); GelMiddleDose(host); var d = GelUseDriver(host);
            for (int i = 0; i < 4; i++) GelFire(d);
            var own = SSCCorruptionGelEffectUtility.Find(host); own.Severity = .45f;
            Require(ExcretionUtility.InheritEverything(host, processed), string.Join('\n', errors));
            Require(ReferenceEquals(own, SSCCorruptionGelEffectUtility.Find(host))); Near(.45f, own.Severity);
            Near(.01f, need.CurLevel); Near(.01f, need.HighestCorruptionLevel);
            GelFire(d); d.Cleanup(JobCondition.Succeeded); Near(.01f, need.CurLevel);
            Require(!SSCPersonalityRuntimeUtility.IsMutating(host));
        });
        }
        finally { foreach (var method in engine) harmony.Unpatch(method, AccessTools.Method(typeof(Program), nameof(Skip))); }
    }
}
