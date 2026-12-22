// 实际摄入、属性、思绪、原版衰减及健康 Scribe。
using System.Reflection;
using System.Xml;
using System.Xml.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using SexSlaveCraft;
using Verse;
using Verse.AI;

internal static partial class Program
{
    private static HediffDef gelEffect;
    private static ThoughtDef gelEffectMood;
    private static Action<Pawn> gelEffectOnMake, gelEffectOnAdded;
    private static Action<Pawn> gelBeforeDoer;
    private static HediffDef gelIngestionObserver;

    private static void GelThirdStepTests(string repo, Harmony harmony)
    {
        // 宿主只登记本批使用的属性，值与分档仍由正式 Hediff XML 读入。
        foreach (string statName in new[] { "Vulnerability", "SexFrequency", "SexSatisfaction", SSCOrgasmFrequencyUtility.DefName })
            GelIngestionStat(statName, 1);
        LoadPrisonerStats(repo);
        if (DefDatabase<PawnCapacityDef>.GetNamedSilentFail("Consciousness") == null)
            DefDatabase<PawnCapacityDef>.Add(new PawnCapacityDef { defName = "Consciousness" });
        var xml = new XmlDocument(); xml.Load(Path.Combine(repo, "1.7/Defs/HediffDefs/SSC_CorruptionGelEffect.xml"));
        gelEffect = DirectXmlToObject.ObjectFromXml<HediffDef>(xml.DocumentElement.SelectSingleNode("HediffDef"), false);
        gelEffectMood = DirectXmlToObject.ObjectFromXml<ThoughtDef>(xml.DocumentElement.SelectSingleNode("ThoughtDef"), false);
        DefDatabase<HediffDef>.Add(gelEffect); DefDatabase<ThoughtDef>.Add(gelEffectMood);
        // 读取实际物品XML；ResourceBase的引擎基础字段沿现有商品夹具，摄入及药品组件不另写参数。
        DefDatabase<EffecterDef>.Add(new EffecterDef { defName = "EatVegetarian" });
        DefDatabase<SoundDef>.Add(new SoundDef { defName = "Meal_Eat" });
        xml.Load(Path.Combine(repo, "1.7/Defs/ThingsDefs/SSC_CorruptionGel.xml"));
        var authored = xml.DocumentElement.SelectSingleNode("ThingDef");
        var product = DefDatabase<ThingDef>.GetNamed("SSC_CorruptionGel");
        product.ingestible = DirectXmlToObject.ObjectFromXml<IngestibleProperties>(authored.SelectSingleNode("ingestible"), false);
        product.comps = DirectXmlToObject.ObjectFromXml<List<CompProperties>>(authored.SelectSingleNode("comps"), false);
        product.thingClass = typeof(ThingWithComps); product.ingestible.parent = product;
        DirectXmlCrossRefLoader.ResolveAllWantedCrossReferences(FailMode.LogErrors);
        gelEffect.ResolveReferences();
        Require(errors.Count == 0, string.Join('\n', errors));
        // 无营养、无固定食物中毒风险的原生基础属性；不替代IngestedCalculateAmounts或扣份逻辑。
        StatDefOf.Nutrition = GelIngestionStat("Nutrition", 0);
        StatDefOf.FoodPoisonChanceFixedHuman = GelIngestionStat("FoodPoisonChanceFixedHuman", 0);
        var oldStoryteller = Current.Game.storyteller;
        Current.Game.storyteller = Bare<Storyteller>(); Current.Game.storyteller.difficulty = new Difficulty();
        var maker = AccessTools.Method(typeof(HediffMaker), nameof(HediffMaker.MakeHediff));
        var addition = AccessTools.Method(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.AddHediff),
            new[] { typeof(Hediff), typeof(BodyPartRecord), typeof(DamageInfo?), typeof(DamageWorker.DamageResult) });
        harmony.Patch(maker, postfix: new HarmonyMethod(typeof(Program), nameof(GelEffectMakeCallback)));
        harmony.Patch(addition, postfix: new HarmonyMethod(typeof(Program), nameof(GelEffectAddedCallback)) { priority = Priority.Last });
        var ingestionNotify = AccessTools.Method(typeof(Hediff), nameof(Hediff.Notify_IngestedThing));
        harmony.Patch(ingestionNotify, prefix: new HarmonyMethod(typeof(Program), nameof(GelBeforeDoerCallback)));
        gelIngestionObserver = AddGelDef(new HediffDef { defName = "GelIngestionObserver", hediffClass = typeof(Hediff), initialSeverity = 1 });
        harmony.CreateClassProcessor(typeof(SSCCorruptionGelIngestedPatch)).Patch();
        // 原版扣份、分堆、Doer和非成瘾PrePost继续执行；声音、历史事件、原世界预约服务属于宿主边界。
        var reservations = AccessTools.Method(typeof(Thing), "RemoveAllReservationsAndDesignationsOnThis");
        var drugPost = AccessTools.Method(typeof(CompDrug), nameof(CompDrug.PostIngested));
        harmony.Patch(reservations, prefix: new HarmonyMethod(typeof(Program), nameof(Skip)));
        harmony.Patch(drugPost, prefix: new HarmonyMethod(typeof(Program), nameof(Skip)));
        try
        {
            Check("gel native ingestion consumes one item for an ordinary pawn without granting needs", () =>
            {
                var p = GelConsumer(); var item = ThingMaker.MakeThing(product); item.stackCount = 3;
                Equal(0, p.needs.AllNeeds.Count); Require(p.TryGetComp<CompSexSlaveTraining>() == null);
                item.Ingested(p, 1f); Equal(2, item.stackCount);
                var effect = SSCCorruptionGelEffectUtility.Find(p); Require(effect != null);
                Near(.35f, effect.Severity); Equal(0, effect.CurStageIndex); Equal(0, p.needs.AllNeeds.Count);
                Near(1.5f, SSCOrgasmFrequencyUtility.GetMultiplier(p));
                var decay = effect.TryGetComp<HediffComp_SeverityPerDay>();
                Near(-1f, decay.SeverityChangePerDay());
                Near(8.4f, effect.Severity / -decay.SeverityChangePerDay() * 24f);
            });
            Check("gel and the shared hypnosis entry stack on one owner with the native severity cap", () =>
            {
                var p = GelConsumer(); GelDose(p);
                var effect = SSCCorruptionGelEffectUtility.Find(p);
                var incoming = HediffMaker.MakeHediff(gelEffect, p); incoming.Severity = .35f;
                p.health.AddHediff(incoming);
                Near(.70f, effect.Severity); Equal(1, effect.CurStageIndex);
                Require(SSCHypnosisUtility.TryApply(p, .35f));
                Require(ReferenceEquals(effect, SSCCorruptionGelEffectUtility.Find(p)));
                Near(1f, effect.Severity); Equal(2, effect.CurStageIndex);
                Equal(1, p.health.hediffSet.hediffs.Count(h => h.def == gelEffect));
                Near(2.5f, SSCOrgasmFrequencyUtility.GetMultiplier(p)); Near(.50f, effect.PainFactor);
            });
            Check("gel with an invalid configured effect consumes a dose without applying shared hypnosis", () =>
            {
                var p = GelConsumer(); var item = ThingMaker.MakeThing(product); item.stackCount = 2;
                var outcome = product.ingestible.outcomeDoers.OfType<IngestionOutcomeDoer_SSCCorruptionGel>().Single();
                HediffDef originalEffect = outcome.effect;
                outcome.effect = gelIngestionObserver;
                try { item.Ingested(p, 1f); }
                finally { outcome.effect = originalEffect; }
                Equal(1, item.stackCount);
                Require(SSCCorruptionGelEffectUtility.Find(p) == null);
            });
            Check("gel pre-Doer health replacement cannot receive an old ingestion dose", () =>
            {
                var p = GelConsumer(); p.health.AddHediff(gelIngestionObserver);
                var oldHealth = p.health; var item = ThingMaker.MakeThing(product); item.stackCount = 3;
                gelBeforeDoer = pawn => pawn.health = new Pawn_HealthTracker(pawn);
                try { item.Ingested(p, 1f); }
                finally { gelBeforeDoer = null; }
                Require(!ReferenceEquals(oldHealth, p.health)); Equal(2, item.stackCount);
                Require(SSCCorruptionGelEffectUtility.Find(p) == null, "old dose must not bind to the replacement health tracker");
                item.Ingested(p, 1f); Require(SSCCorruptionGelEffectUtility.Find(p) != null);
            });
            Check("gel pre-Doer personality replacement cannot renew the old body's dose", () =>
            {
                var p = GelConsumer(); GelDose(p);
                var effect = SSCCorruptionGelEffectUtility.Find(p); effect.Severity = .10f;
                p.health.AddHediff(gelIngestionObserver); var item = ThingMaker.MakeThing(product); item.stackCount = 3;
                gelBeforeDoer = pawn => { Require(SSCPersonalityRuntimeUtility.TryBeginMutation(pawn, out var mutation)); mutation.Dispose(); };
                try { item.Ingested(p, 1f); }
                finally { gelBeforeDoer = null; }
                Equal(2, item.stackCount); Require(ReferenceEquals(effect, SSCCorruptionGelEffectUtility.Find(p)));
                Near(.10f, effect.Severity);
                item.Ingested(p, 1f); Near(.45f, effect.Severity);
            });
            Check("gel nested native ingestion restores the outer pawn's original context", () =>
            {
                var outer = GelConsumer(); var inner = GelConsumer(); outer.health.AddHediff(gelIngestionObserver);
                var a = ThingMaker.MakeThing(product); a.stackCount = 3; var b = ThingMaker.MakeThing(product); b.stackCount = 3;
                gelBeforeDoer = _ => b.Ingested(inner, 1f);
                try { a.Ingested(outer, 1f); }
                finally { gelBeforeDoer = null; }
                Equal(2, a.stackCount); Equal(2, b.stackCount);
                Require(SSCCorruptionGelEffectUtility.IsActive(SSCCorruptionGelEffectUtility.Find(outer)));
                Require(SSCCorruptionGelEffectUtility.IsActive(SSCCorruptionGelEffectUtility.Find(inner)));
            });
            Check("gel failed native ingestion releases its context and cannot authorize a late Doer", () =>
            {
                var p = GelConsumer(); p.health.AddHediff(gelIngestionObserver); var item = ThingMaker.MakeThing(product); item.stackCount = 3;
                gelBeforeDoer = _ => throw new InvalidOperationException("gel ingestion fixture failure");
                bool threw = false;
                try { item.Ingested(p, 1f); } catch (InvalidOperationException) { threw = true; }
                finally { gelBeforeDoer = null; }
                Require(threw); Equal(3, item.stackCount);
                product.ingestible.outcomeDoers[0].DoIngestionOutcome(p, item, 1);
                Require(SSCCorruptionGelEffectUtility.Find(p) == null, "failed ingestion must not leave a reusable dose context");
                item.Ingested(p, 1f); Equal(2, item.stackCount); Require(SSCCorruptionGelEffectUtility.Find(p) != null);
            });
            Check("gel native decay crosses a stage and expires with cached thoughts cleared", () =>
            {
                var p = GelConsumer(true); GelDose(p);
                var effect = SSCCorruptionGelEffectUtility.Find(p); effect.Severity = .40f;
                var thoughts = new List<Thought>(); p.needs.mood.thoughts.situational.AppendMoodThoughts(gelEffectMood, thoughts);
                Equal(1, thoughts.Count); Near(14, thoughts[0].MoodOffset());
                var thoughtCache = (System.Collections.IList)AccessTools.Field(typeof(SituationalThoughtHandler), "cachedThoughts").GetValue(p.needs.mood.thoughts.situational);
                Require(thoughtCache.Count > 0, "must populate the real situational thought cache");
                GelDecayOnce(effect); Equal(0, effect.CurStageIndex);
                Equal(0, thoughtCache.Count);
                thoughts.Clear(); p.needs.mood.thoughts.situational.AppendMoodThoughts(gelEffectMood, thoughts);
                Equal(1, thoughts.Count); Near(8, thoughts[0].MoodOffset());
                effect.Severity = .001f;
                GelDecayOnce(effect); Require(effect.ShouldRemove); Require(!GelMoodActive(p));
                Equal(0, thoughtCache.Count);
                SSCCorruptionGelEffectUtility.RefreshBodyState(p);
                Require(SSCCorruptionGelEffectUtility.Find(p) == null);
            });
            Check("natural decay stats combine XML modifiers, necklace lifecycle and production",
                () => WithApparelEnvironment(harmony, () => GelNaturalDecayStatTest(repo)));
            Check("gel masters consume an item without an effect and reject external additions", () =>
            {
                var p = GelConsumer(); AttachToggleTraining(p).pawnIdentity = PawnIdentity.Master;
                var item = ThingMaker.MakeThing(product); item.stackCount = 2; item.Ingested(p, 1f); Equal(1, item.stackCount);
                Require(SSCCorruptionGelEffectUtility.Find(p) == null); p.health.AddHediff(gelEffect);
                Require(SSCCorruptionGelEffectUtility.Find(p) == null); Require(!GelMoodActive(p));
            });
            Check("gel identity selection immediately clears the effect and leaving master does not restore it", () =>
            {
                var p = GelConsumer(true); var training = AttachToggleTraining(p); training.ReplaceMasterQualification(true);
                GelDose(p); Require(GelMoodActive(p));
                Require(SSCIdentityUtility.TrySetIdentity(p, PawnIdentity.Master));
                Require(SSCCorruptionGelEffectUtility.Find(p) == null); Require(!GelMoodActive(p));
                Require(SSCIdentityUtility.TrySetIdentity(p, PawnIdentity.Unset)); Require(SSCCorruptionGelEffectUtility.Find(p) == null);
            });
            Check("gel hollow and personality mutation pause effects while severity continues to decay", () =>
            {
                var p = GelConsumer(); GelDose(p); var effect = SSCCorruptionGelEffectUtility.Find(p);
                Require(SSCPersonalityRuntimeUtility.TryBeginMutation(p, out var mutation));
                try
                {
                    Near(1, SSCOrgasmFrequencyUtility.GetMultiplier(p)); Require(!GelMoodActive(p));
                    GelDecayOnce(effect); Near(.34666667f, effect.Severity);
                }
                finally { mutation.Dispose(); }
                Near(1.5f, SSCOrgasmFrequencyUtility.GetMultiplier(p)); Require(GelMoodActive(p));
                var hollow = DefDatabase<HediffDef>.GetNamedSilentFail("Hediff_SSC_PersonalityExcreted_Done") ??
                    AddGelDef(new HediffDef { defName = "Hediff_SSC_PersonalityExcreted_Done", hediffClass = typeof(Hediff), initialSeverity = 1 });
                var oldHollow = SSCDefOf.SSC_PersonalityExcreted_Done; SSCDefOf.SSC_PersonalityExcreted_Done = hollow;
                try
                {
                    var record = p.health.AddHediff(hollow); Near(1, SSCOrgasmFrequencyUtility.GetMultiplier(p)); Require(!GelMoodActive(p));
                    p.health.RemoveHediff(record); Near(1.5f, SSCOrgasmFrequencyUtility.GetMultiplier(p));
                }
                finally { SSCDefOf.SSC_PersonalityExcreted_Done = oldHollow; }
            });
            Check("gel production work cost and hypnosis stay independent at a full batch", () =>
            {
                var p = GelPawn(); GelToggle(p, true); GelDose(p); Near(.90f, GelWork(p));
                gelAccept = false; GelTick(GelComp(p), 120000);
                Near(1f, GelWork(p)); Require(GelMoodActive(p)); gelAccept = true;
            });
            Check("gel a new owner created during MakeHediff is not adopted by the old dose", () =>
            {
                var p = GelConsumer(); Hediff_SSCCorruptionGelEffect replacement = null;
                gelEffectOnMake = pawn => { Require(SSCCorruptionGelEffectUtility.Apply(pawn, gelEffect, .12f)); replacement = SSCCorruptionGelEffectUtility.Find(pawn); };
                try { Require(!SSCCorruptionGelEffectUtility.Apply(p, gelEffect, .35f)); }
                finally { gelEffectOnMake = null; }
                Require(ReferenceEquals(replacement, SSCCorruptionGelEffectUtility.Find(p))); Near(.12f, replacement.Severity);
            });
            Check("gel health add callbacks cannot transfer a dose to another owner or personality", () =>
            {
                var p = GelConsumer(); Hediff_SSCCorruptionGelEffect replacement = null;
                gelEffectOnAdded = pawn =>
                {
                    pawn.health.RemoveHediff(SSCCorruptionGelEffectUtility.Find(pawn));
                    Require(SSCCorruptionGelEffectUtility.Apply(pawn, gelEffect, .12f));
                    replacement = SSCCorruptionGelEffectUtility.Find(pawn);
                };
                try { Require(!SSCCorruptionGelEffectUtility.Apply(p, gelEffect, .35f)); }
                finally { gelEffectOnAdded = null; }
                Require(ReferenceEquals(replacement, SSCCorruptionGelEffectUtility.Find(p))); Near(.12f, replacement.Severity);
                SSCPersonalityRuntimeUtility.MutationScope mutation = null;
                var other = GelConsumer(); gelEffectOnAdded = pawn => Require(SSCPersonalityRuntimeUtility.TryBeginMutation(pawn, out mutation));
                try { Require(!SSCCorruptionGelEffectUtility.Apply(other, gelEffect, .35f)); Require(SSCCorruptionGelEffectUtility.Find(other) == null); }
                finally { gelEffectOnAdded = null; mutation?.Dispose(); }
            });
            Check("gel old timer converts once to severity and survives native re-save", () =>
            {
                var p = GelConsumer(); GelDose(p);
                var restored = Load(SaveWithLegacyGelTimer(p, 30000), GelConsumer());
                var effect = SSCCorruptionGelEffectUtility.Find(restored);
                Near(.50f, effect.Severity); Equal(1, effect.CurStageIndex);
                Near(-1f, effect.TryGetComp<HediffComp_SeverityPerDay>().SeverityChangePerDay());
                string migrated = Save(restored);
                Require(!XDocument.Load(migrated).Descendants("ticksToDisappear").Any());
                restored = Load(migrated, GelConsumer()); Near(.50f, SSCCorruptionGelEffectUtility.Find(restored).Severity);
                // 模拟完整加载后的原生协调入口，主人旧档不能保留孤立药效。
                AttachToggleTraining(restored).pawnIdentity = PawnIdentity.Master; SSCAbilityToggleUtility.SyncMarkers(restored);
                Require(SSCCorruptionGelEffectUtility.Find(restored) == null);
                var expired = Load(SaveWithLegacyGelTimer(p, null), GelConsumer());
                Require(!GelMoodActive(expired)); SSCCorruptionGelEffectUtility.RefreshBodyState(expired);
                Require(SSCCorruptionGelEffectUtility.Find(expired) == null);
            });
            Check("gel clone and personality filters reject source medicine without removing the clone's own dose", () =>
            {
                Require(!(bool)AccessTools.Method(typeof(RabbitCloneUtility), "ShouldKeepSscHediff").Invoke(null, new object[] { gelEffect }));
                var stored = new CompPersonalityStore(); stored.hediffTags[gelEffect] = 1; var copy = new CompPersonalityStore(); copy.CopyFrom(stored);
                Require(!copy.hediffTags.ContainsKey(gelEffect)); var source = GelConsumer(); var clone = GelConsumer();
                GelDose(source); GelDose(clone);
                var own = SSCCorruptionGelEffectUtility.Find(clone); own.Severity = .12f;
                AccessTools.Method(typeof(RabbitCloneUtility), "CopySscHediffsFromSource").Invoke(null, new object[] { source, clone });
                Require(ReferenceEquals(own, SSCCorruptionGelEffectUtility.Find(clone))); Near(.12f, own.Severity);
            });
            HypnosisBookTests(repo, harmony);
            HypnosisWardenTests(repo);
            GelFourthStepTests(repo, harmony);
            MeditationDecorationTests(repo, harmony);
            ConversionProjectTests(repo);
            BeautyTraitTests();
        }
        finally
        {
            gelEffectOnMake = gelEffectOnAdded = null; gelAccept = true;
            gelBeforeDoer = null;
            Current.Game.storyteller = oldStoryteller;
            harmony.Unpatch(maker, AccessTools.Method(typeof(Program), nameof(GelEffectMakeCallback)));
            harmony.Unpatch(addition, AccessTools.Method(typeof(Program), nameof(GelEffectAddedCallback)));
            harmony.Unpatch(ingestionNotify, AccessTools.Method(typeof(Program), nameof(GelBeforeDoerCallback)));
            harmony.Unpatch(reservations, AccessTools.Method(typeof(Program), nameof(Skip)));
            harmony.Unpatch(drugPost, AccessTools.Method(typeof(Program), nameof(Skip)));
        }
    }

    private static Pawn GelConsumer(bool mood = false)
    {
        var p = NewPawn(); p.ageTracker = new Pawn_AgeTracker(p);
        AccessTools.Field(typeof(Pawn_AgeTracker), "ageBiologicalTicksInt").SetValue(p.ageTracker, 25L * GenDate.TicksPerYear);
        AccessTools.Field(typeof(Pawn_AgeTracker), "cachedLifeStageIndex").SetValue(p.ageTracker, 0);
        p.story = new Pawn_StoryTracker(p); p.mindState = new Pawn_MindState(p); p.carryTracker = new Pawn_CarryTracker(p);
        if (mood)
        {
            if (DefDatabase<NeedDef>.GetNamedSilentFail("Mood") == null)
                DefDatabase<NeedDef>.Add(new NeedDef { defName = "Mood", needClass = typeof(Need_Mood) });
            p.needs.mood = new Need_Mood(p) { def = DefDatabase<NeedDef>.GetNamed("Mood") };
            p.needs.AllNeeds.Add(p.needs.mood);
        }
        return p;
    }
    private static bool GelMoodActive(Pawn p) => gelEffectMood.Worker.CurrentState(p).Active;

    private static void GelDecayOnce(Hediff_SSCCorruptionGelEffect effect)
    {
        int tick = Find.TickManager.TicksGame;
        try
        {
            while (!effect.pawn.IsHashIntervalTick(200, 1))
                SetPartnerTick(Find.TickManager.TicksGame + 1);
            effect.PostTickInterval(1);
        }
        finally { SetPartnerTick(tick); }
    }

    private static void WithApparelEnvironment(Harmony harmony, Action run)
    {
        var previousSettings = SSCMod.settings;
        var mapsField = AccessTools.Field(typeof(Game), "maps");
        var previousMaps = mapsField.GetValue(Current.Game);
        var previousWorld = Current.Game.World;
        var apparelRendering = AccessTools.Method(typeof(Pawn_ApparelTracker), nameof(Pawn_ApparelTracker.Notify_ApparelChanged));
        var skip = AccessTools.Method(typeof(Program), nameof(Skip));
        try
        {
            // Scribe 需要阵营管理器。穿脱走原版通知，仅略过图形刷新。
            mapsField.SetValue(Current.Game, new List<Map>());
            Current.Game.World = Bare<World>();
            Current.Game.World.factionManager = new FactionManager();
            harmony.Patch(apparelRendering, prefix: new HarmonyMethod(skip));
            SSCMod.settings = new SSCSettings { corruptionDecayPerDay = .2f };
            run();
        }
        finally
        {
            harmony.Unpatch(apparelRendering, skip);
            mapsField.SetValue(Current.Game, previousMaps);
            Current.Game.World = previousWorld;
            SSCMod.settings = previousSettings;
        }
    }

    private static void GelNaturalDecayStatTest(string repo)
    {
        ThingDef savedNecklaceDef = null;
        try
        {
            var pawn = GelPawn();
            AccessTools.Field(typeof(Pawn_AgeTracker), "ageBiologicalTicksInt").SetValue(pawn.ageTracker, 25L * GenDate.TicksPerYear);
            var corruptionStat = DefDatabase<StatDef>.GetNamed(SSCNaturalDecayStats.CorruptionDefName);
            var hypnosisStat = DefDatabase<StatDef>.GetNamed(SSCNaturalDecayStats.HypnosisDefName);
            var req = StatRequest.For(pawn);
            Require(!corruptionStat.Worker.ShouldShowFor(req) && !hypnosisStat.Worker.ShouldShowFor(req));
            var need = new GelTestCorruption(pawn);
            pawn.needs.AllNeeds.Add(need);
            foreach (var stat in new[] { corruptionStat, hypnosisStat })
            {
                var entry = new StatDrawEntry(stat.category, stat, stat.Worker.GetValue(req), req);
                Require(stat.Worker.ShouldShowFor(req) && entry.ShouldDisplay(pawn), stat.defName);
            }

            const float baseline = .2f / 400;
            Require(SSCHypnosisUtility.TryApply(pawn, .35f));
            var effect = SSCCorruptionGelEffectUtility.Find(pawn);
            var decay = effect.TryGetComp<HediffComp_SeverityPerDay>();
            Near(-1f, decay.SeverityChangePerDay());

            var xml = new XmlDocument();

            xml.LoadXml($"""
                <HediffDef>
                  <defName>GelNaturalDecayFixture{++nextId}</defName>
                  <hediffClass>Hediff</hediffClass>
                  <initialSeverity>1</initialSeverity>
                  <stages>
                    <li>
                      <statOffsets>
                        <SSC_CorruptionDecayFactor>-0.2</SSC_CorruptionDecayFactor>
                        <SSC_HypnosisDecayFactor>-0.2</SSC_HypnosisDecayFactor>
                      </statOffsets>
                      <statFactors>
                        <SSC_CorruptionDecayFactor>0.5</SSC_CorruptionDecayFactor>
                        <SSC_HypnosisDecayFactor>0.5</SSC_HypnosisDecayFactor>
                      </statFactors>
                    </li>
                  </stages>
                </HediffDef>
                """);
            var modifierDef = AddGelDef(DirectXmlToObject.ObjectFromXml<HediffDef>(xml.DocumentElement, false));
            DirectXmlCrossRefLoader.ResolveAllWantedCrossReferences(FailMode.LogErrors);
            Require(errors.Count == 0, string.Join('\n', errors));
            var modifier = pawn.health.AddHediff(modifierDef);
            GelToggle(pawn, true);
            Require(GelComp(pawn).IsProducing);
            ExpectDecayLoss(need, baseline * .8f);
            Near(-.4f, decay.SeverityChangePerDay());
            Equal("21" + "LetterHour".Translate().ToString(), decay.CompLabelInBracketsExtra.ToString());
            GelDecayOnce(effect);
            Near(.35f - .4f / 300f, effect.Severity);

            xml.Load(Path.Combine(repo, "1.7/Defs/HediffDefs/SSC_CorruptionCrystalNecklaceEffect.xml"));
            var necklaceEffect = AddGelDef(DirectXmlToObject.ObjectFromXml<HediffDef>(xml.DocumentElement["HediffDef"], false));
            var necklaceMood = DirectXmlToObject.ObjectFromXml<ThoughtDef>(xml.DocumentElement["ThoughtDef"], false);
            xml.Load(Path.Combine(repo, "1.7/Defs/ThingsDefs/SSC_CorruptionCrystalNecklace.xml"));
            var necklaceProps = DirectXmlToObject.ObjectFromXml<CompProperties>(
                xml.DocumentElement.SelectSingleNode("ThingDef/comps/li"), false);
            DirectXmlCrossRefLoader.ResolveAllWantedCrossReferences(FailMode.LogErrors);
            Require(errors.Count == 0, string.Join('\n', errors));

            var necklace = DecayTestApparel(necklaceProps);
            savedNecklaceDef = necklace.def;
            DefDatabase<ThingDef>.Add(savedNecklaceDef);
            var infoRows = necklaceProps.SpecialDisplayStats(StatRequest.For(necklace)).ToList();
            Equal(2, infoRows.Count);
            Require(infoRows.All(row => row.ShouldDisplay(necklace) && row.ValueString == $"×{.5f:0.00}"));

            pawn.apparel = new Pawn_ApparelTracker(pawn);
            pawn.story = new Pawn_StoryTracker(pawn);
            var situationalThoughts = new SituationalThoughtHandler(pawn);
            var moodThoughts = new List<Thought>();
            var holder = pawn.apparel.GetDirectlyHeldThings();
            var master = GelConsumer();
            AttachToggleTraining(master).pawnIdentity = PawnIdentity.Master;
            master.apparel = new Pawn_ApparelTracker(master);
            var masterHolder = master.apparel.GetDirectlyHeldThings();
            Require(masterHolder.TryAdd(necklace, false));
            CompSSCApparelHediff.RefreshEligibility(master);
            Require(!master.health.hediffSet.HasHediff(necklaceEffect));
            masterHolder.Remove(necklace);
            Require(holder.TryAdd(necklace, false));
            var wornEffect = pawn.health.hediffSet.GetFirstHediffOfDef(necklaceEffect);
            Require(wornEffect?.TryGetComp<HediffComp_RemoveIfApparelDropped>()?.wornApparel == necklace);
            Equal(null, wornEffect.Part);
            Require(wornEffect.Visible && !wornEffect.ShouldRemove);
            situationalThoughts.AppendMoodThoughts(necklaceMood, moodThoughts);
            Near(2f, moodThoughts.Single().MoodOffset());
            ExpectDecayLoss(need, baseline * .4f);
            Near(-.2f, decay.SeverityChangePerDay());

            // 本体仍戴着项链，分身从身体复制和成熟继承两条路径都不能取得穿戴状态。
            var clone = GelConsumer();
            AccessTools.Method(typeof(GameComponent_PawnDuplicator), "CopyHediffs").Invoke(null, new object[] { pawn, clone });
            Require(!clone.health.hediffSet.HasHediff(necklaceEffect));
            AccessTools.Method(typeof(RabbitCloneUtility), "CopySscHediffsFromSource").Invoke(null, new object[] { pawn, clone });
            Require(!clone.health.hediffSet.HasHediff(necklaceEffect));

            var secondApparel = DecayTestApparel(new CompProperties_SSCApparelStatFactors
            {
                equippedStatFactors = new List<StatModifier>
                {
                    new StatModifier { stat = corruptionStat, value = .8f }
                }
            });
            pawn.apparel.WornApparel.Add(secondApparel);
            ExpectDecayLoss(need, baseline * .32f);
            Near(-.2f, decay.SeverityChangePerDay());
            pawn.apparel.WornApparel.Remove(secondApparel);
            VerifyNecklaceSave(pawn, necklaceEffect);
            holder.Remove(necklace);
            Require(!pawn.health.hediffSet.HasHediff(necklaceEffect));
            // 复查此前已缓存这条心情的同一个思想容器。
            moodThoughts.Clear();
            situationalThoughts.AppendMoodThoughts(necklaceMood, moodThoughts);
            Equal(0, moodThoughts.Count);
            var replacement = DecayTestApparel(necklaceProps);
            Require(holder.TryAdd(replacement, false));
            Require(pawn.health.hediffSet.GetFirstHediffOfDef(necklaceEffect)
                ?.TryGetComp<HediffComp_RemoveIfApparelDropped>()?.wornApparel == replacement);
            holder.Remove(replacement);
            Near(-.4f, decay.SeverityChangePerDay());

            foreach (var factor in modifier.CurStage.statFactors) factor.value = 0f;
            ExpectDecayLoss(need, 0f);
            float pausedSeverity = effect.Severity;
            GelDecayOnce(effect);
            Near(pausedSeverity, effect.Severity);
            Require(!effect.ShouldRemove);

            pawn.health.RemoveHediff(modifier);
            ExpectDecayLoss(need, baseline * 2f);
            Near(-1f, decay.SeverityChangePerDay());
            GelDecayOnce(effect);
            Near(pausedSeverity - 1f / 300f, effect.Severity);
        }
        finally
        {
            if (savedNecklaceDef != null)
                AccessTools.DeclaredMethod(typeof(DefDatabase<ThingDef>), "Remove").Invoke(null, new object[] { savedNecklaceDef });
        }
    }

    private static Apparel DecayTestApparel(params CompProperties[] props)
    {
        var def = Bare<ThingDef>();
        def.defName = "SSC_DecayApparelFixture" + ++nextId + "Item";
        def.thingClass = typeof(Apparel);
        def.category = ThingCategory.Item;
        def.apparel = new ApparelProperties { layers = new List<ApparelLayerDef> { new ApparelLayerDef() } };
        def.comps = props.ToList();
        var apparel = new Apparel { def = def, thingIDNumber = ++nextId, stackCount = 1 };
        apparel.InitializeComps();
        return apparel;
    }

    private static Pawn RoundTripApparel(Pawn pawn, HediffDef effect)
    {
        string path = Path.Combine(saveDirectory, "apparel-" + ++nextId + ".xml");
        var fixture = new DecayApparelSaveFixture(pawn);
        Scribe.saver.InitSaving(path, "ApparelFixture");
        Scribe_Deep.Look(ref fixture, "body");
        Scribe.saver.FinalizeSaving();

        DecayApparelSaveFixture loaded = null;
        var body = GelPawn();
        Scribe.loader.InitLoading(path);
        Scribe_Deep.Look(ref loaded, "body", body);
        Scribe.loader.FinalizeLoading();
        var wearer = loaded.Pawn;
        var linkedEffect = wearer.health.hediffSet.hediffs.Single(item => item.def == effect);
        var garment = wearer.apparel.WornApparel.Single();
        Require(linkedEffect.TryGetComp<HediffComp_RemoveIfApparelDropped>().wornApparel == garment);
        return wearer;
    }

    private static void VerifyNecklaceSave(Pawn pawn, HediffDef effect)
    {
        var wearer = RoundTripApparel(pawn, effect);
        var garment = wearer.apparel.WornApparel.Single();
        // 读档后产胶与项链相抵，测试偏移和乘数仍有效。
        Require(GelComp(wearer).IsProducing);
        Near(.4f, SSCNaturalDecayStats.CorruptionFactorFor(wearer));
        Near(.2f, SSCNaturalDecayStats.HypnosisFactorFor(wearer));
        wearer.apparel.GetDirectlyHeldThings().Remove(garment);
        Require(!wearer.health.hediffSet.HasHediff(effect));
    }

    private sealed class DecayApparelSaveFixture : IExposable
    {
        public Pawn Pawn;
        public DecayApparelSaveFixture(Pawn pawn) => Pawn = pawn;

        public void ExposeData()
        {
            Pawn.health.hediffSet.ExposeData();
            Scribe_Deep.Look(ref Pawn.apparel, "apparel", Pawn);
        }
    }

    private static string SaveWithLegacyGelTimer(Pawn pawn, int? remaining)
    {
        string path = Save(pawn);
        Edit(path, xml =>
        {
            var hediff = xml.Descendants("hediffs").Elements("li")
                .Single(node => (string)node.Element("def") == SSCCorruptionGelEffectUtility.EffectDefName);
            hediff.Element("severity").Value = "1";
            hediff.Element("severityPerDay").Remove();
            hediff.Add(new XElement("disappearsAfterTicks", 60000));
            if (remaining.HasValue) hediff.Add(new XElement("ticksToDisappear", remaining.Value));
        });
        return path;
    }
    private static StatDef GelIngestionStat(string name, float value)
    {
        var stat = DefDatabase<StatDef>.GetNamedSilentFail(name);
        if (stat == null) { stat = new StatDef { defName = name, defaultBaseValue = value }; DefDatabase<StatDef>.Add(stat); }
        return stat;
    }
    private static void GelEffectMakeCallback(HediffDef def, Pawn pawn)
    {
        if (def != gelEffect) return; var callback = gelEffectOnMake; gelEffectOnMake = null; callback?.Invoke(pawn);
    }
    private static void GelEffectAddedCallback(Hediff hediff)
    {
        if (hediff.def != gelEffect) return; var callback = gelEffectOnAdded; gelEffectOnAdded = null; callback?.Invoke(hediff.pawn);
    }
    private static void GelBeforeDoerCallback(Hediff __instance)
    {
        if (__instance.def != gelIngestionObserver) return;
        var callback = gelBeforeDoer; gelBeforeDoer = null; callback?.Invoke(__instance.pawn);
    }
}
