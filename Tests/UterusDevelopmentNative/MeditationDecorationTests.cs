// AI 辅助生成：原版 Toil 和 Hediff 回调中的装饰挂载边界及批次净值。
using System.Xml;
using HarmonyLib;
using RimWorld;
using SexSlaveCraft;
using Verse;
using Verse.AI;

internal static partial class Program
{
    private static void MeditationDecorationTests(string repo, Harmony harmony)
    {
        var xml = new XmlDocument();
        xml.Load(Path.Combine(repo, "1.7/Defs/HediffDefs/SSC_CorruptionCrystalMeditationDecoration.xml"));
        var facility = DirectXmlToObject.ObjectFromXml<HediffDef>(xml.DocumentElement.SelectSingleNode("HediffDef"), false);
        DefDatabase<HediffDef>.Add(facility);
        xml.Load(Path.Combine(repo, "1.7/Defs/HediffDefs/SSC_CorruptionCrystalLamp.xml"));
        var lamp = AddGelDef(DirectXmlToObject.ObjectFromXml<HediffDef>(xml.DocumentElement["HediffDef"], false));
        CrystalLampTests(repo, lamp);
        CrystalCollarTests(repo, harmony, facility, lamp);

        Check("long intervals count staggered batches, skip the first decay and write corruption once", () =>
        {
            var pawn = GelConsumer();
            var need = GelUseNeed(pawn);
            pawn.health.AddHediff(facility);
            // 同样从零开始的十次常规结算作为对照，先于写入次数的计数器运行。
            var reference = GelConsumer();
            var referenceNeed = GelUseNeed(reference);
            reference.health.AddHediff(facility);
            for (int i = 0; i < 10; i++)
                TickMeditationHediffs(reference, batchesLater: i, delta: 200);
            var write = AccessTools.Method(typeof(Need_Corruption), nameof(Need_Corruption.SetCorruption));
            var count = AccessTools.Method(typeof(Program), nameof(CountCrystalWrites));
            crystalWrites = 0;
            harmony.Patch(write, postfix: new HarmonyMethod(count));
            try
            {
                // 10 批包含首次施加，只有后 9 批衰减。下一次合并继续扣足 10 批。
                TickMeditationHediffs(pawn, delta: 2000);
                var effect = SSCCorruptionGelEffectUtility.Find(pawn);
                Near(.066f, effect.Severity);
                Near(.016f, need.CurLevel);
                Near(SSCCorruptionGelEffectUtility.Find(reference).Severity, effect.Severity);
                Near(referenceNeed.CurLevel, need.CurLevel);
                Equal(1, crystalWrites);
                TickMeditationHediffs(pawn, batchesLater: 10, delta: 2000);
                Near(.066f + .096f - 10f / 300f, effect.Severity);
                Near(.032f, need.CurLevel);
                Equal(2, crystalWrites);

                // 401 tick 覆盖两个完整周期，仅当末 tick 正落在结算点时多一批。
                TickMeditationHediffs(pawn, justBeforeSettlement: true, batchesLater: 13, delta: 401);
                Near(.0352f, need.CurLevel);
                TickMeditationHediffs(pawn, batchesLater: 16, delta: 401);
                Near(.04f, need.CurLevel);
                // 到下个结算点前一 tick 的短回调不重复计算刚好落在起点的那批。
                TickMeditationHediffs(pawn, justBeforeSettlement: true, batchesLater: 17, delta: 199);
                Near(.04f, need.CurLevel);
                pawn.health.RemoveHediff(pawn.health.hediffSet.GetFirstHediffOfDef(facility));
                float before = effect.Severity;
                TickMeditationHediffs(pawn, batchesLater: 26, delta: 2000);
                Near(before - 10f / 300f, effect.Severity);
            }
            finally { harmony.Unpatch(write, count); }
        });

        Check("meditation decoration pays at the next native settlement and stops after removal", () =>
        {
            var pawn = GelConsumer();
            var need = GelUseNeed(pawn);
            var marker = pawn.health.AddHediff(facility);
            TickMeditationHediffs(pawn, justBeforeSettlement: true);
            Require(SSCCorruptionGelEffectUtility.Find(pawn) == null);
            Near(0f, need.CurLevel);

            TickMeditationHediffs(pawn);
            var hypnosis = SSCCorruptionGelEffectUtility.Find(pawn);
            Require(hypnosis != null);
            Near(.0096f, hypnosis.Severity);
            Near(.0016f, need.CurLevel);

            pawn.health.RemoveHediff(marker);
            TickMeditationHediffs(pawn);
            Near(.00626667f, hypnosis.Severity);
            Near(.0016f, need.CurLevel);
        });

        Check("meditation dose and decay share a single severity write in either hediff order", () =>
        {
            var facilityFirst = GelConsumer();
            var need = GelUseNeed(facilityFirst);
            facilityFirst.health.AddHediff(facility);
            Require(SSCHypnosisUtility.TryApply(facilityFirst, .999f));
            TickMeditationHediffs(facilityFirst);
            Near(1f, SSCCorruptionGelEffectUtility.Find(facilityFirst).Severity);
            Near(.0016f, need.CurLevel);

            var hypnosisFirst = GelConsumer();
            Require(SSCHypnosisUtility.TryApply(hypnosisFirst, .001f));
            hypnosisFirst.health.AddHediff(facility);
            TickMeditationHediffs(hypnosisFirst);
            Near(.00726667f, SSCCorruptionGelEffectUtility.Find(hypnosisFirst).Severity);
        });

        Check("crystal facilities combine distinct sources once on initial and continuing hypnosis", () =>
        {
            var pawn = GelConsumer();
            var need = GelUseNeed(pawn);
            var marker = pawn.health.AddHediff(facility);
            pawn.health.AddHediff(lamp);
            // 模拟外部留下的同 Def 重复记录，不能按灯数发放。
            pawn.health.hediffSet.hediffs.Add(HediffMaker.MakeHediff(lamp, pawn));
            var write = AccessTools.Method(typeof(Need_Corruption), nameof(Need_Corruption.SetCorruption));
            var count = AccessTools.Method(typeof(Program), nameof(CountCrystalWrites));
            crystalWrites = 0;
            harmony.Patch(write, postfix: new HarmonyMethod(count));
            try
            {
                TickMeditationHediffs(pawn);
                var hypnosis = SSCCorruptionGelEffectUtility.Find(pawn);
                Near(.0144f, hypnosis.Severity);
                Near(.0024f, need.CurLevel);
                Require(crystalWrites == 1);

                TickMeditationHediffs(pawn, batchesLater: 1);
                Near(.02546667f, hypnosis.Severity);
                Near(.0048f, need.CurLevel);
                Require(crystalWrites == 2);

                pawn.health.RemoveHediff(marker);
                TickMeditationHediffs(pawn, batchesLater: 2);
                Near(.02693333f, hypnosis.Severity);
                Near(.0056f, need.CurLevel);
                Require(crystalWrites == 3);
            }
            finally { harmony.Unpatch(write, count); }
        });

        Check("meditation decoration stops the batch when the initial hypnosis callback replaces the personality", () =>
        {
            var pawn = GelConsumer();
            var need = GelUseNeed(pawn);
            pawn.health.AddHediff(facility);
            var firstLamp = pawn.health.AddHediff(lamp);
            pawn.health.hediffSet.hediffs.Add(HediffMaker.MakeHediff(lamp, pawn));
            SSCPersonalityRuntimeUtility.MutationScope mutation = null;
            gelEffectOnAdded = target =>
            {
                Require(SSCPersonalityRuntimeUtility.TryBeginMutation(target, out mutation));
                // 通知移除了同 Def 的首条记录。替换结束后，快照中幸存的副本也不能向新人格补发。
                using (mutation)
                    target.health.RemoveHediff(firstLamp);
            };
            try
            {
                TickMeditationHediffs(pawn);
                Require(mutation != null);
                Require(SSCCorruptionGelEffectUtility.Find(pawn) == null);
                Near(0f, need.CurLevel);
            }
            finally
            {
                gelEffectOnAdded = null;
            }
        });

        Check("meditation decoration's facility marker is excluded from clone and personality transfer", () =>
        {
            var original = GelConsumer();
            original.health.AddHediff(facility);
            original.health.AddHediff(lamp);
            var clone = GelConsumer();
            var copyHediffs = AccessTools.Method(typeof(RabbitCloneUtility), "CopySscHediffsFromSource");
            copyHediffs.Invoke(null, new object[] { original, clone });
            Require(clone.health.hediffSet.GetFirstHediffOfDef(facility) == null);
            Require(clone.health.hediffSet.GetFirstHediffOfDef(lamp) == null);

            var source = new CompPersonalityStore();
            source.hediffTags[facility] = 1;
            source.hediffTags[lamp] = 1;
            var duplicate = new CompPersonalityStore();
            duplicate.CopyFrom(source);
            Require(!duplicate.hediffTags.ContainsKey(facility));
            Require(!duplicate.hediffTags.ContainsKey(lamp));
        });

        Check("overlapping meditation decorations light independently and share one marker per pawn", () =>
        {
            // 复用原版 ThingGrid。直接模拟生成／离图后的格网状态，避开图形和区块初始化。
            var decoration = Bare<ThingDef>();
            decoration.defName = "SSC_CorruptionCrystalMeditationDecoration";
            decoration.size = IntVec2.One;
            decoration.comps = new List<CompProperties> { new CompProperties_SSCMeditationDecoration() };
            DefDatabase<ThingDef>.Add(decoration);
            try
            {
                var map = Bare<Map>();
                map.info = new MapInfo { Size = new IntVec3(20, 1, 20) };
                map.cellIndices = new CellIndices(map);
                map.thingGrid = new ThingGrid(map);
                var coverage = new MapComponent_SSCMeditationDecorations(map);
                var pawn = GelConsumer();
                pawn.Position = new IntVec3(10, 0, 10);
                var driver = new JobDriver_Meditate { pawn = pawn };
                var first = MeditationOrnamentAt(decoration, new IntVec3(13, 0, 12));
                var second = MeditationOrnamentAt(decoration, new IntVec3(9, 0, 10));
                var outside = MeditationOrnamentAt(decoration, new IntVec3(14, 0, 10));
                var firstLight = first.GetComp<CompSSCMeditationDecoration>();
                var secondLight = second.GetComp<CompSSCMeditationDecoration>();
                map.thingGrid.Register(outside);
                coverage.Begin(driver);
                Require(pawn.health.hediffSet.GetFirstHediffOfDef(facility) == null);
                Require(!outside.GetComp<CompSSCMeditationDecoration>().HasEligibleMeditator);

                map.thingGrid.Register(first);
                coverage.RefreshNearby(first.Position);
                var marker = pawn.health.hediffSet.GetFirstHediffOfDef(facility);
                Require(marker != null && firstLight.HasEligibleMeditator);
                map.thingGrid.Register(second);
                coverage.RefreshNearby(second.Position);
                Require(firstLight.HasEligibleMeditator && secondLight.HasEligibleMeditator);
                map.thingGrid.Deregister(first, doEvenIfDespawned: true);
                coverage.RefreshNearby(first.Position);
                Require(ReferenceEquals(marker, pawn.health.hediffSet.GetFirstHediffOfDef(facility)));
                Require(!firstLight.HasEligibleMeditator && secondLight.HasEligibleMeditator);

                map.thingGrid.Deregister(second, doEvenIfDespawned: true);
                coverage.RefreshNearby(second.Position);
                Require(pawn.health.hediffSet.GetFirstHediffOfDef(facility) == null && !secondLight.HasEligibleMeditator);

                map.thingGrid.Register(second);
                coverage.RefreshNearby(second.Position);
                coverage.End(new JobDriver_Meditate { pawn = pawn });
                Require(pawn.health.hediffSet.GetFirstHediffOfDef(facility) != null);
                coverage.End(driver);
                Require(pawn.health.hediffSet.GetFirstHediffOfDef(facility) == null && !secondLight.HasEligibleMeditator);
            }
            finally
            {
                AccessTools.Method(typeof(DefDatabase<ThingDef>), "Remove").Invoke(null, new object[] { decoration });
            }
        });

        Check("meditation identity changes count only eligible pawns and update lights immediately", () =>
        {
            var decoration = Bare<ThingDef>();
            decoration.defName = "SSC_CorruptionCrystalMeditationDecoration";
            decoration.size = IntVec2.One;
            decoration.comps = new List<CompProperties> { new CompProperties_SSCMeditationDecoration() };
            DefDatabase<ThingDef>.Add(decoration);

            var map = Bare<Map>();
            map.info = new MapInfo { Size = new IntVec3(20, 1, 20) };
            map.cellIndices = new CellIndices(map);
            map.thingGrid = new ThingGrid(map);
            var coverage = new MapComponent_SSCMeditationDecorations(map);
            map.components = new List<MapComponent> { coverage };
            var ornament = MeditationOrnamentAt(decoration, new IntVec3(10, 0, 10));
            var light = ornament.GetComp<CompSSCMeditationDecoration>();
            map.thingGrid.Register(ornament);
            var subject = GelConsumer(true);
            var other = GelConsumer();
            subject.Position = new IntVec3(11, 0, 10);
            other.Position = new IntVec3(9, 0, 10);
            AttachToggleTraining(subject).ReplaceMasterQualification(true);
            Require(SSCIdentityUtility.TrySetIdentity(subject, PawnIdentity.Master));
            subject.jobs ??= new Pawn_JobTracker(subject);
            var driver = new JobDriver_Meditate { pawn = subject };
            var otherDriver = new JobDriver_Meditate { pawn = other };
            subject.jobs.curDriver = driver;
            var mapsField = AccessTools.Field(typeof(Game), "maps");
            object previousMaps = mapsField.GetValue(Current.Game);
            var mapIndex = AccessTools.Field(typeof(Thing), "mapIndexOrState");
            try
            {
                mapsField.SetValue(Current.Game, new List<Map> { map });
                mapIndex.SetValue(subject, (sbyte)0);
                coverage.Begin(driver);
                Require(!light.HasEligibleMeditator && subject.health.hediffSet.GetFirstHediffOfDef(facility) == null);
                Require(SSCIdentityUtility.TrySetIdentity(subject, PawnIdentity.Unset));
                Require(light.HasEligibleMeditator && subject.health.hediffSet.GetFirstHediffOfDef(facility) != null);

                Require(SSCPersonalityRuntimeUtility.TryBeginMutation(subject, out var mutation));
                using (mutation)
                    Require(!light.HasEligibleMeditator && subject.health.hediffSet.GetFirstHediffOfDef(facility) == null);
                Require(light.HasEligibleMeditator && subject.health.hediffSet.GetFirstHediffOfDef(facility) != null);

                coverage.Begin(otherDriver);
                Require(SSCIdentityUtility.TrySetIdentity(subject, PawnIdentity.Master));
                Require(light.HasEligibleMeditator && subject.health.hediffSet.GetFirstHediffOfDef(facility) == null);
                coverage.End(otherDriver);
                Require(!light.HasEligibleMeditator);
                coverage.End(driver);
            }
            finally
            {
                mapIndex.SetValue(subject, (sbyte)-1);
                mapsField.SetValue(Current.Game, previousMaps);
                AccessTools.Method(typeof(DefDatabase<ThingDef>), "Remove").Invoke(null, new object[] { decoration });
            }
        });

        Check("meditation glow fades for 20 and 30 ticks and reverses from the visible brightness", () =>
        {
            var light = new CompSSCMeditationDecoration();
            int originalTick = Find.TickManager.TicksGame;
            const int start = 10000;
            try
            {
                SetPartnerTick(start);
                light.ChangeEligibleMeditatorCount(1);
                Near(0f, light.GlowBrightnessAt(start));
                Near(.5f, light.GlowBrightnessAt(start + 10));

                SetPartnerTick(start + 10);
                light.ChangeEligibleMeditatorCount(1);
                SetPartnerTick(start + 20);
                Near(1f, light.GlowBrightnessAt(start + 20));
                light.ChangeEligibleMeditatorCount(-1);
                Near(1f, light.GlowBrightnessAt(start + 35));
                light.ChangeEligibleMeditatorCount(-1);
                Near(0f, light.GlowBrightnessAt(start + 50));

                SetPartnerTick(start + 35);
                Near(.5f, light.GlowBrightnessAt(start + 35));
                light.ChangeEligibleMeditatorCount(1);
                Near(.5f, light.GlowBrightnessAt(start + 35));
                Near(.75f, light.GlowBrightnessAt(start + 45));
                Near(1f, light.GlowBrightnessAt(start + 55));

                var restored = new CompSSCMeditationDecoration();
                restored.ChangeEligibleMeditatorCount(1, animateGlow: false);
                Near(1f, restored.GlowBrightnessAt(start + 35));
            }
            finally { SetPartnerTick(originalTick); }
        });

        Check("meditation decoration hooks the meditation toil and skips travel for both native drivers", () =>
        {
            harmony.CreateClassProcessor(typeof(SSCMeditationToilPatch)).Patch();
            var setup = AccessTools.Method(typeof(JobDriver), "SetupToils");
            var toilsField = AccessTools.Field(typeof(JobDriver), "toils");
            var indexField = AccessTools.Field(typeof(JobDriver), "curToilIndex");
            foreach (JobDriver_Meditate driver in new JobDriver_Meditate[] { new JobDriver_Meditate(), new JobDriver_Reign() })
            {
                var pawn = GelConsumer();
                pawn.jobs = new Pawn_JobTracker(pawn);
                driver.pawn = pawn;
                driver.job = new Job { def = new JobDef { defName = "TestMeditation", joyDuration = 120 } };
                pawn.jobs.curJob = driver.job;
                pawn.jobs.curDriver = driver;
                setup.Invoke(driver, null);

                var toils = (List<Toil>)toilsField.GetValue(driver);
                Require(toils.Count >= 2);
                indexField.SetValue(driver, 0);
                Require(!SSCMeditationToilPatch.IsMeditating(driver));
                indexField.SetValue(driver, toils.Count - 1);
                Require(SSCMeditationToilPatch.IsMeditating(driver));
                Require(toils[^1].preInitActions?.Count > 0 && toils[^1].finishActions?.Count > 0);
            }
        });
    }

    private static Building MeditationOrnamentAt(ThingDef def, IntVec3 position)
    {
        var building = new Building { def = def, Position = position };
        building.InitializeComps();
        return building;
    }

    private static int crystalWrites;
    private static void CountCrystalWrites() => crystalWrites++;

    private static void TickMeditationHediffs(Pawn pawn, bool justBeforeSettlement = false, int batchesLater = 0, int delta = 1)
    {
        int originalTick = Find.TickManager.TicksGame;
        try
        {
            while (!pawn.IsHashIntervalTick(200, 1))
                SetPartnerTick(Find.TickManager.TicksGame + 1);
            SetPartnerTick(Find.TickManager.TicksGame + batchesLater * 200);
            if (justBeforeSettlement)
                SetPartnerTick(Find.TickManager.TicksGame - 1);

            // 保留原版健康遍历的快照语义。宿主只执行 Hediff 回调，地图及原版免疫模块留给实机验证。
            foreach (Hediff hediff in pawn.health.hediffSet.hediffs.ToArray())
                hediff.PostTickInterval(delta);
        }
        finally { SetPartnerTick(originalTick); }
    }
}
