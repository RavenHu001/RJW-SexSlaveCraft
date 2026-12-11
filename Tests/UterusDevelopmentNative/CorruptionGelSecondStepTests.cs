// AI 辅助生成：实际属性/需求/高潮/原生Scribe；只隔离声效等整场副作用，不仿写事件或催熟算法。
using System.Reflection;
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
    private static JobDef gelJob;
    private static Action gelOrgasmCallback;

    private static void GelSecondStepTests(string repo, Harmony harmony)
    {
        gelJob = new JobDef { defName = "GelSceneFixture", driverClass = typeof(SSCGelTestDriver) };
        DefDatabase<JobDef>.Add(gelJob);
        foreach (var type in new[] { typeof(SSCCorruptionGelOrgasmPatch), typeof(SSCCorruptionGelSceneSavePatch),
            typeof(SSCCorruptionGelSceneEndPatch), typeof(SSCCorruptionGelAbilityLifecycle),
            typeof(SSCCorruptionGelHealthLifecycle), typeof(SSCCorruptionGelMutationLifecycle),
            typeof(SSCCorruptionGelHealthAdded), typeof(SSCCorruptionGelHealthRemoved),
            typeof(SSCCorruptionGelSpawnLifecycle), typeof(SSCCorruptionGelDespawnLifecycle) })
            harmony.CreateClassProcessor(type).Patch();
        // 共存实际原始推进观察器；本分区不假造计时样本，也不改变它的排序契约。
        string game = Path.GetDirectoryName(typeof(Pawn).Assembly.Location);
        System.Runtime.Loader.AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(game, "Mods/RJW_动画_2.0核心框架/1.6/Assemblies/Rimworld-Animations.dll"));
        System.Runtime.Loader.AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(game, "Mods/RJW_动画_UAP终极动画包/Assemblies/UAP_Animations.dll"));
        SSCOrgasmProgressPatches.Install();
        Require(SSCOrgasmProgressPatches.RecoveryReady, SSCOrgasmProgressPatches.Describe());
        // 本机原版此Stat默认不可缓存；显式覆盖可缓存配置，沿原生API检验实际失效通知。
        var work = DefDatabase<StatDef>.GetNamed("WorkSpeedGlobal"); bool previousCacheable = work.cacheable;
        work.cacheable = true; work.Worker.SetCacheability(false);
        // 实际Orgasm继续执行计数与Setup；只隔离声效、满足度等宿主没有的完整世界服务。
        var sideEffects = new[] { AccessTools.Method(typeof(JobDriver_Sex), "PlayCumSound"),
            AccessTools.Method(typeof(JobDriver_Sex), "PlayOrgasmVoice"), AccessTools.Method(typeof(JobDriver_Sex), "CalculateSatisfactionPerTick"),
            AccessTools.Method(typeof(SexUtility), "SatisfyPersonal") };
        foreach (var method in sideEffects) harmony.Patch(method, prefix: new HarmonyMethod(typeof(Program), nameof(Skip)));
        harmony.Patch(sideEffects[0], prefix: new HarmonyMethod(typeof(Program), nameof(GelOrgasmSideEffect)));
        var deliver = AccessTools.Method(typeof(HediffComp_SSCCorruptionGelProduction), "TryDeliverProduct");
        harmony.Patch(deliver, prefix: new HarmonyMethod(typeof(Program), nameof(GelDeliveryBoundary)));
        try
        {
            Check("gel producing cost clears actual stat cache at toggle, location and full-batch transitions", () =>
            {
                var p = GelPawn(); var comp = GelComp(p);
                Near(1, GelWork(p));
                var workCache = (System.Collections.IDictionary)AccessTools.Field(typeof(StatWorker), "temporaryStatCache")
                    .GetValue(DefDatabase<StatDef>.GetNamed("WorkSpeedGlobal").Worker);
                Require(workCache?.Contains(p) == true, "work-speed check must populate the real temporary stat cache");
                GelToggle(p, true); Near(.9f, GelWork(p)); Near(1.86f, SSCNaturalDecayStats.CorruptionFactorFor(p));
                GelToggle(p, false); Near(1, GelWork(p)); Near(.93f, SSCNaturalDecayStats.CorruptionFactorFor(p));
                GelToggle(p, true); gelLocation = false; GelTick(comp, 1); Near(1, GelWork(p)); Near(.93f, SSCNaturalDecayStats.CorruptionFactorFor(p));
                gelLocation = true; GelTick(comp, 1); Near(.9f, GelWork(p));
                gelAccept = false; GelTick(comp, 120000); Near(1, GelWork(p)); Near(.93f, SSCNaturalDecayStats.CorruptionFactorFor(p));
                // 完成品交付不能被之后的零生产速率阻断；代价仍因无法继续积累而暂停。
                float rate = comp.Props.progressPerDay;
                try
                {
                    comp.Props.progressPerDay = 0; gelAccept = true; GelTick(comp, 250);
                    Near(0, (float)comp.BatchProgress); Near(1, GelWork(p)); Near(.93f, SSCNaturalDecayStats.CorruptionFactorFor(p));
                }
                finally { comp.Props.progressPerDay = rate; }
                GelTick(comp, 1); Near(.9f, GelWork(p)); Near(1.86f, SSCNaturalDecayStats.CorruptionFactorFor(p));
            });
            Check("gel health and mutation lifecycle immediately suspend and restore work cost", () =>
            {
                var p = GelPawn(); GelToggle(p, true); Near(.9f, GelWork(p));
                var organ = p.health.hediffSet.hediffs.First(h => h.def == gelOrgan);
                p.health.RemoveHediff(organ); Near(1, GelWork(p));
                p.health.AddHediff(gelOrgan, human.race.body.corePart); Near(.9f, GelWork(p));
                p.GetComp<CompSexSlaveTraining>().pawnIdentity = PawnIdentity.Unset;
                SSCAbilityToggleUtility.SyncMarkers(p); Near(1, GelWork(p));
                p.GetComp<CompSexSlaveTraining>().pawnIdentity = PawnIdentity.Slave;
                SSCAbilityToggleUtility.SyncMarkers(p); Near(.9f, GelWork(p));
                Require(SSCPersonalityRuntimeUtility.TryBeginMutation(p, out var mutation)); Near(1, GelWork(p));
                mutation.Dispose(); Near(.9f, GelWork(p));
                p.health.RemoveHediff(GelComp(p).parent); Near(1, GelWork(p));
            });
            GelDecayTests(repo, harmony);
            Check("gel actual Orgasm counts only actor success and first eligible scene event", () =>
            {
                var d = GelDriver(); var comp = GelComp(d.pawn); var partner = GelPawn(); GelToggle(partner, true);
                // 必须接上真实Partner及SexProps，不能用未关联的第三人冒充伴侣归属边界。
                d.PartnerPawn = partner; d.Sexprops.partner = partner; d.job.targetA = partner;
                Require(ReferenceEquals(d.Partner, partner));
                d.sex_ticks = 100; d.Orgasm(); Equal(0, d.orgasms); Near(0, (float)comp.BatchProgress);
                GelFire(d); Equal(1, d.orgasms); Near(.1f, (float)comp.BatchProgress); Near(0, (float)GelComp(partner).BatchProgress);
                GelFire(d); Equal(2, d.orgasms); Near(.1f, (float)comp.BatchProgress);
                GelToggle(d.pawn, false); GelToggle(d.pawn, true); GelFire(d); Near(.1f, (float)comp.BatchProgress);
            });
            Check("gel first eligible full-batch orgasm consumes chance without banking after delivery", () =>
            {
                var d = GelDriver(); var comp = GelComp(d.pawn); gelAccept = false; GelTick(comp, 120000);
                GelFire(d); Near(1, (float)comp.BatchProgress);
                gelAccept = true; GelTick(comp, 250); Near(0, (float)comp.BatchProgress);
                GelFire(d); Near(0, (float)comp.BatchProgress);
                var next = GelDriver(d.pawn); GelFire(next); Near(.1f, (float)comp.BatchProgress);
            });
            Check("gel ineligible orgasm does not consume chance and boost caps at one batch", () =>
            {
                var d = GelDriver(); var comp = GelComp(d.pawn); GelToggle(d.pawn, false); GelFire(d);
                GelToggle(d.pawn, true); gelLocation = false; GelFire(d); Near(0, (float)comp.BatchProgress);
                gelLocation = true; GelTick(comp, 114000); Near(.95f, (float)comp.BatchProgress);
                GelFire(d); Near(1, (float)comp.BatchProgress); Near(1, GelWork(d.pawn));
                GelFire(d); Near(1, (float)comp.BatchProgress);
            });
            Check("gel claimed scene survives producer replacement and cannot claim on new body owner", () =>
            {
                var d = GelDriver(); GelFire(d); d.pawn.health.RemoveHediff(GelComp(d.pawn).parent);
                SSCCorruptionGelProductionUtility.EnsureProducer(d.pawn); GelToggle(d.pawn, true); GelFire(d);
                Near(0, (float)GelComp(d.pawn).BatchProgress);
            });
            Check("gel actual orgasm callbacks cannot reward replaced owner or personality", () =>
            {
                var d = GelDriver(); var old = GelComp(d.pawn);
                gelOrgasmCallback = () => { d.pawn.health.RemoveHediff(old.parent); SSCCorruptionGelProductionUtility.EnsureProducer(d.pawn); GelToggle(d.pawn, true); };
                GelFire(d); Near(0, (float)old.BatchProgress); Near(0, (float)GelComp(d.pawn).BatchProgress);
                gelOrgasmCallback = () => { Require(SSCPersonalityRuntimeUtility.TryBeginMutation(d.pawn, out var scope)); scope.Dispose(); };
                GelFire(d); Near(0, (float)GelComp(d.pawn).BatchProgress);
                GelFire(d); Near(.1f, (float)GelComp(d.pawn).BatchProgress);
            });
            Check("gel nested and exceptional real Orgasm callbacks do not duplicate or prematurely claim", () =>
            {
                var d = GelDriver(); gelOrgasmCallback = () => GelFire(d); GelFire(d);
                Equal(2, d.orgasms); Near(.1f, (float)GelComp(d.pawn).BatchProgress);
                var failed = GelDriver(); gelOrgasmCallback = () => throw new InvalidOperationException("gel scene fixture exception");
                bool threw = false; try { GelFire(failed); } catch (InvalidOperationException) { threw = true; }
                Require(threw); Near(0, (float)GelComp(failed.pawn).BatchProgress);
                GelFire(failed); Near(.1f, (float)GelComp(failed.pawn).BatchProgress);
            });
            Check("gel Cleanup blocks first late orgasm even when scene has no prior state", () =>
            {
                var d = GelDriver(); var cleanup = AccessTools.Method(typeof(JobDriver), nameof(JobDriver.Cleanup));
                harmony.Patch(cleanup, prefix: new HarmonyMethod(typeof(Program), nameof(GelCleanupBoundary)) { priority = Priority.Last });
                try { d.Cleanup(JobCondition.Succeeded); GelFire(d); Near(0, (float)GelComp(d.pawn).BatchProgress); }
                finally { harmony.Unpatch(cleanup, AccessTools.Method(typeof(Program), nameof(GelCleanupBoundary))); }
            });
            GelSceneSaveTests(harmony);
        }
        finally
        {
            gelOrgasmCallback = null; gelAccept = gelLocation = true;
            work.cacheable = previousCacheable; work.Worker.DeleteStatCache(); work.Worker.SetCacheability(work.immutable);
            foreach (var method in sideEffects) harmony.Unpatch(method, AccessTools.Method(typeof(Program), nameof(Skip)));
            harmony.Unpatch(sideEffects[0], AccessTools.Method(typeof(Program), nameof(GelOrgasmSideEffect)));
            harmony.Unpatch(deliver, AccessTools.Method(typeof(Program), nameof(GelDeliveryBoundary)));
        }
    }

    private static float GelWork(Pawn p) => DefDatabase<StatDef>.GetNamed("WorkSpeedGlobal").Worker.GetValue(p, cacheStaleAfterTicks: 600);
    private static SSCGelTestDriver GelDriver(Pawn pawn = null)
    {
        pawn ??= GelPawn(); GelToggle(pawn, true); pawn.jobs ??= new Pawn_JobTracker(pawn);
        var driver = new SSCGelTestDriver { pawn = pawn, job = new Job { def = gelJob, loadID = ++nextId },
            Sexprops = new SexProps(pawn, pawn) { usedCondom = true }, orgasmstick = 1, sex_ticks = 100 };
        pawn.jobs.curDriver = driver; pawn.jobs.curJob = driver.job; return driver;
    }
    private static void GelFire(JobDriver_Sex driver) { driver.sex_ticks = 0; driver.Orgasm(); }
    private static void GelOrgasmSideEffect() { var callback = gelOrgasmCallback; gelOrgasmCallback = null; callback?.Invoke(); }
    private static bool GelCleanupBoundary(JobDriver __instance) { GelFire((JobDriver_Sex)__instance); return false; }

    private static void GelDecayTests(string repo, Harmony harmony)
    {
        Check("gel native NeedInterval multiplies natural decay and preserves global off, zero and old scoring", () =>
        {
            var previous = SSCMod.settings;
            try
            {
                SSCMod.settings = new SSCSettings { corruptionDecayPerDay = .2f };
                var xml = new XmlDocument();
                xml.Load(Path.Combine(repo, "1.7/Defs/NeedDefs/NeedDefs.xml"));
                var corruptionNode = xml.SelectSingleNode("/Defs/NeedDef[defName='Corruption']");
                NeedDef LoadCorruptionDef()
                {
                    var needDef = DirectXmlToObject.ObjectFromXml<NeedDef>(corruptionNode, false);
                    needDef.ResolveReferences();
                    return needDef;
                }

                var originalDef = LoadCorruptionDef();
                var p = GelPawn(); var need = new GelTestCorruption(p) { def = originalDef };
                var list = p.needs.AllNeeds; list.Add(need);
                need.SetCorruption(.1f); need.NeedInterval(); float normal = .1f - need.CurLevel;
                Require(normal > 0);
                p.TryGetComp<CompSexSlaveTraining>().lastTrainingScore = 100f;
                var sexNeed = new Need_Sex(p) { def = new NeedDef { needClass = typeof(Need_Sex) } };
                list.Add(sexNeed);
                sexNeed.CurLevel = .5f;
                need.SetCorruption(.1f); need.NeedInterval();
                Require(Math.Abs(normal - (.1f - need.CurLevel)) < .0000001f,
                    "a stored training score and 50% Sex need must use the same decay as an untrained pawn without Sex need");
                foreach (var (sexLevel, decayFactor) in new[] { (.3f, .9f), (.299f, .7f), (.1f, .7f), (.099f, .5f) })
                {
                    sexNeed.CurLevel = sexLevel;
                    need.SetCorruption(.1f);
                    need.NeedInterval();
                    Require(Math.Abs(normal * decayFactor - (.1f - need.CurLevel)) < .0000001f,
                        $"Sex need at {sexLevel:P1} must reduce decay to {decayFactor:P0}");
                }

                var firstTier = corruptionNode.SelectSingleNode("modExtensions/li/sexNeedTiers/li[1]");
                firstTier["belowSexNeed"].InnerText = "0.20";
                firstTier["multiplier"].InnerText = "0.60";
                need.def = LoadCorruptionDef();
                sexNeed.CurLevel = .15f;
                need.SetCorruption(.1f); need.NeedInterval();
                Require(Math.Abs(normal * .6f - (.1f - need.CurLevel)) < .0000001f,
                    "the edited XML threshold and multiplier must affect actual decay");

                firstTier["belowSexNeed"].InnerText = "0.40";
                need.def = LoadCorruptionDef();
                Require(need.def.GetModExtension<SSCCorruptionDecayExtension>().ConfigErrors().Any(),
                    "out-of-order thresholds must report a configuration error");
                need.SetCorruption(.1f); need.NeedInterval();
                Require(Math.Abs(normal - (.1f - need.CurLevel)) < .0000001f,
                    "invalid sex need tiers must fall back to unmodified decay");

                need.def = originalDef;
                sexNeed.CurLevel = .5f;
                GelToggle(p, true); need.SetCorruption(.1f); need.NeedInterval();
                Require(Math.Abs(normal * 2 - (.1f - need.CurLevel)) < 0.0000001f, "active decay must double the baseline");
                SSCMod.settings.enableCorruptionDecay = false; need.SetCorruption(.1f); need.NeedInterval(); Near(.1f, need.CurLevel);
                SSCMod.settings.enableCorruptionDecay = true; SSCMod.settings.corruptionDecayPerDay = 0; need.NeedInterval(); Near(.1f, need.CurLevel);
                SSCMod.settings.corruptionDecayPerDay = .2f; SSCMod.settings.useOldScoring = true; need.NeedInterval(); Near(.1f, need.CurLevel);
                Require(GelComp(p).ProductionEnabled && GelComp(p).IsProducing);
            }
            finally { SSCMod.settings = previous; }
        });
        Check("decay adds individual hand and foot offsets before opinion and sex need multipliers", () =>
        {
            var previous = SSCMod.settings;
            // 只固定社交系统的好感输入，实际锁链、档位和需求扣减走生产路径。
            var opinion = AccessTools.Method(typeof(Pawn_RelationsTracker), nameof(Pawn_RelationsTracker.OpinionOf));
            var prefix = AccessTools.Method(typeof(Program), nameof(DecayOpinionBoundary));
            harmony.Patch(opinion, prefix: new HarmonyMethod(prefix));
            try
            {
                SSCMod.settings = new SSCSettings();
                var p = GelPawn();
                var xml = new XmlDocument();
                xml.Load(Path.Combine(repo, "1.7/Defs/NeedDefs/NeedDefs.xml"));
                var def = DirectXmlToObject.ObjectFromXml<NeedDef>(xml.SelectSingleNode("/Defs/NeedDef[defName='Corruption']"), false);
                def.ResolveReferences();
                var config = def.GetModExtension<SSCCorruptionDecayExtension>();
                Near(1f, config.GetMasterOpinionMultiplier(9));
                Near(.9f, config.GetMasterOpinionMultiplier(10));
                Near(.5f, config.GetMasterOpinionMultiplier(90));
                var need = new GelTestCorruption(p) { def = def };
                p.needs.AllNeeds.Add(need);
                Hediff AddPart(string name, float severity)
                {
                    var part = DefDatabase<HediffDef>.GetNamed("SSC_Exp_" + name);
                    var record = new Hediff { def = part, pawn = p, Severity = severity };
                    p.health.hediffSet.hediffs.Add(record);
                    return record;
                }
                // 已有一个满档部位。两只手和两只脚的不同阶段各自生效，升档只替换该条记录的偏移。
                var hand = AddPart("Hand", .1f);
                Near(.928f, SSCNaturalDecayStats.CorruptionFactorFor(p));
                hand.Severity = .3f;
                AddPart("Hand", 1f);
                AddPart("Foot", 1f);
                var foot = AddPart("Foot", .7f);
                Near(.84f, SSCNaturalDecayStats.CorruptionFactorFor(p));
                hand.Severity = foot.Severity = 1f;
                AddPart("Oral", 1f);
                AddPart("Genitals", 1f);
                AddPart("Breast", 1f);
                Near(.60f, SSCNaturalDecayStats.CorruptionFactorFor(p));
                p.needs.AllNeeds.Add(new Need_Sex(p) { def = new NeedDef { needClass = typeof(Need_Sex) }, CurLevel = .2f });
                p.relations = new Pawn_RelationsTracker(p);
                var master = NewPawn();
                master.relations = new Pawn_RelationsTracker(master);
                decayOpinionPair = (p.relations, master);
                p.health.hediffSet.hediffs.Add(new Hediff_ChainOfSexSlave
                    { pawn = p, def = SSCDefOf.ChainOfSexSlave, comps = new(), target = master });
                var stat = DefDatabase<StatDef>.GetNamed(SSCNaturalDecayStats.CorruptionDefName);
                float factor = SSCNaturalDecayStats.CorruptionFactorFor(p);
                Near(.252f, factor);
                var req = StatRequest.For(p);
                Equal(25.2f.ToString("F1") + "%", new StatDrawEntry(stat.category, stat, factor, req).ValueString);
                var report = stat.Worker.GetExplanationUnfinalized(req, ToStringNumberSense.Absolute);
                Equal(4, report.Split((-3f).ToString("F1") + "%").Length - 1);
                Equal(4, report.Split((-7f).ToString("F1") + "%").Length - 1);
                // 原版最终报告还要访问宿主未载入的剧本。直接取 XML 注册的 StatPart 生成的两行明细。
                var factors = stat.parts.OfType<StatPart_SSCCorruptionDecay>().Single().ExplanationPart(req);
                Require(factors != null && factors.Contains($"×{.7f:0.00}") && factors.Contains($"×{.6f:0.00}"),
                    "both sex need and bound master opinion must appear in the stat breakdown");
                need.SetCorruption(.1f);
                need.NeedInterval();
                Require(Math.Abs(.000063f - (.1f - need.CurLevel)) < .0000001f);
            }
            finally
            {
                decayOpinionPair = default;
                harmony.Unpatch(opinion, prefix);
                SSCMod.settings = previous;
            }
        });
        Check("gel native decay keeps existing protection floor and historical corruption", () =>
        {
            var previous = SSCMod.settings;
            try
            {
                SSCMod.settings = new SSCSettings(); var p = GelPawn(); GelToggle(p, true);
                var floorDef = new HediffDef { defName = "GelFloor" + ++nextId, hediffClass = typeof(HediffWithComps), initialSeverity = 1,
                    comps = new() { new HediffCompProperties_CorruptionModifier { decayMultiplier = 1, minCorruptionLevel = .1f } } };
                DefDatabase<HediffDef>.Add(floorDef); p.health.AddHediff(floorDef);
                var need = new GelTestCorruption(p); p.needs.AllNeeds.Add(need); need.SetCorruption(.1f); need.NeedInterval();
                Near(.1f, need.CurLevel); Near(.1f, need.HighestCorruptionLevel);
            }
            finally { SSCMod.settings = previous; }
        });
    }

    // 只有这名角色对绑定主人的好感是 85，交换两人或取错目标都应失去该档减免。
    private static (Pawn_RelationsTracker viewer, Pawn master) decayOpinionPair;
    private static bool DecayOpinionBoundary(Pawn_RelationsTracker __instance, Pawn __0, ref int __result)
    {
        __result = __instance == decayOpinionPair.viewer && __0 == decayOpinionPair.master ? 85 : 0;
        return false;
    }

    private static void GelSceneSaveTests(Harmony harmony)
    {
        var baseExpose = AccessTools.Method(typeof(JobDriver), nameof(JobDriver.ExposeData));
        bool alreadySkipped = Harmony.GetPatchInfo(baseExpose)?.Prefixes.Any(p => p.PatchMethod == AccessTools.Method(typeof(Program), nameof(Skip))) == true;
        if (!alreadySkipped) harmony.Patch(baseExpose, prefix: new HarmonyMethod(typeof(Program), nameof(Skip)));
        var typeLookup = AccessTools.Method(typeof(GenTypes), nameof(GenTypes.GetTypeInAnyAssembly));
        // 同一映射已由早期真实存档分区安装时只借用，不在结束后撤掉原边界。
        bool hadRjwTypeBoundary = Harmony.GetPatchInfo(typeLookup)?.Prefixes.Any(p => p.PatchMethod == AccessTools.Method(typeof(Program), nameof(RjwScribeTypeBoundary))) == true;
        if (!hadRjwTypeBoundary) harmony.Patch(typeLookup, prefix: new HarmonyMethod(typeof(Program), nameof(RjwScribeTypeBoundary)));
        try
        {
            Check("gel native RJW Scribe restores claimed scene onto new driver without repeat boost", () =>
            {
                var d = GelDriver(); GelFire(d); string path = GelSave(d);
                Require(XDocument.Load(path).Descendants("sscCorruptionGelScene").Any());
                var restored = GelLoad(path, d.pawn); Require(!ReferenceEquals(d, restored));
                GelFire(restored); Near(.1f, (float)GelComp(d.pawn).BatchProgress);
                restored = GelLoad(GelSave(restored), d.pawn); GelFire(restored); Near(.1f, (float)GelComp(d.pawn).BatchProgress);
            });
            Check("gel Scribe old missing scene allows first claim while mismatched saved job fails closed", () =>
            {
                var d = GelDriver(); GelFire(d); string path = GelSave(d);
                Edit(path, xml => xml.Descendants("jobId").Single().Value = "-99");
                GelFire(GelLoad(path, d.pawn)); Near(.1f, (float)GelComp(d.pawn).BatchProgress);
                Edit(path, xml => xml.Descendants("sscCorruptionGelScene").Remove());
                var old = GelLoad(path, d.pawn); GelFire(old); Near(.2f, (float)GelComp(d.pawn).BatchProgress);
                GelFire(old); Near(.2f, (float)GelComp(d.pawn).BatchProgress);
                var ended = GelDriver(d.pawn); ended.Cleanup(JobCondition.InterruptForced);
                GelFire(GelLoad(GelSave(ended), d.pawn)); Near(.2f, (float)GelComp(d.pawn).BatchProgress);
            });
        }
        finally
        {
            if (!alreadySkipped) harmony.Unpatch(baseExpose, AccessTools.Method(typeof(Program), nameof(Skip)));
            if (!hadRjwTypeBoundary) harmony.Unpatch(typeLookup, AccessTools.Method(typeof(Program), nameof(RjwScribeTypeBoundary)));
        }
    }
    private static string GelSave(JobDriver_Sex driver)
    {
        var node = new GelSceneFixture(driver); string path = Path.Combine(saveDirectory, "gel-scene-" + ++nextId + ".xml");
        Scribe.saver.InitSaving(path, "GelScene"); Scribe_Deep.Look(ref node, "scene"); Scribe.saver.FinalizeSaving(); return path;
    }
    private static JobDriver_Sex GelLoad(string path, Pawn pawn, params Pawn[] participants)
    {
        GelSceneFixture node = null; Scribe.loader.InitLoading(path);
        var directory = (LoadedObjectDirectory)AccessTools.Field(typeof(CrossRefHandler), "loadedObjectDirectory").GetValue(Scribe.loader.crossRefs);
        directory.RegisterLoaded(pawn);
        foreach (Pawn participant in participants) directory.RegisterLoaded(participant);
        Scribe_Deep.Look(ref node, "scene", pawn); Scribe.loader.FinalizeLoading(); return node.Driver;
    }
}

// 只排除睡眠／冻结这个外部世界输入；NeedInterval、修正收集、底线和历史记录全部执行生产代码。
public sealed class GelTestCorruption : SexSlaveCraft.Need_Corruption
{
    public GelTestCorruption(Pawn pawn) : base(pawn) { }
    protected override bool IsFrozen => false;
}
public sealed class SSCGelTestDriver : JobDriver_Sex
{
    protected override void SetupOrgasmTicks() { sex_ticks = orgasmStartTick = 100; }
    protected override IEnumerable<Toil> MakeNewToils() { yield return new Toil(); }
}
public sealed class GelSceneFixture : IExposable
{
    internal JobDriver_Sex Driver;
    private Job job;
    private readonly Pawn pawn;
    public GelSceneFixture(Pawn pawn) { this.pawn = pawn; }
    public GelSceneFixture(JobDriver_Sex driver) { Driver = driver; job = driver.job; pawn = driver.pawn; }
    public void ExposeData()
    {
        Scribe_Deep.Look(ref job, "job"); Scribe_Deep.Look(ref Driver, "driver");
        if (Scribe.mode == LoadSaveMode.LoadingVars)
        {
            Driver.pawn = pawn; Driver.job = job; pawn.jobs.curDriver = Driver; pawn.jobs.curJob = job;
        }
    }
}
