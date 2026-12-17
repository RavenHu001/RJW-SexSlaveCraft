using System.Xml;
using HarmonyLib;
using RimWorld;
using SexSlaveCraft;
using UnityEngine;
using Verse;

internal static partial class Program
{
    private static readonly Faction hypnosisTestColony = new()
    {
        def = new FactionDef { defName = "HypnosisTestColony", isPlayer = true }
    };

    private static void LoadPrisonerStats(string repo)
    {
        if (DefDatabase<StatCategoryDef>.GetNamedSilentFail("PawnSocial") == null)
            DefDatabase<StatCategoryDef>.Add(new StatCategoryDef { defName = "PawnSocial" });
        var xml = new XmlDocument();
        xml.Load(Path.Combine(repo, "1.7/Defs/StatDefs/SSC_PrisonerStats.xml"));
        foreach (XmlNode node in xml.DocumentElement.SelectNodes("StatDef"))
            DefDatabase<StatDef>.Add(DirectXmlToObject.ObjectFromXml<StatDef>(node, false));
    }

    private static void HypnosisWardenTests(string repo)
    {
        var boundaries = new Harmony("ssc.tests.hypnosis.warden.boundaries");
        var interactions = new Harmony("ssc.tests.hypnosis.warden.interactions");
        var loss = DefDatabase<StatDef>.GetNamed(WillReductionUtility.LossFactorDefName);
        var recruit = AccessTools.DeclaredMethod(typeof(InteractionWorker_RecruitAttempt), nameof(InteractionWorker_RecruitAttempt.Interacted));
        var enslave = AccessTools.DeclaredMethod(typeof(InteractionWorker_EnslaveAttempt), nameof(InteractionWorker_EnslaveAttempt.Interacted));
        var originalStages = gelEffect.stages;
        HediffDef temporaryOwnerless = null;
        bool originalIdeology = ModsConfig.IdeologyActive;
        var originalNegotiation = StatDefOf.NegotiationAbility;
        var originalConversion = StatDefOf.ConversionPower;
        var originalCertainty = StatDefOf.CertaintyLossFactor;
        var originalSuppression = StatDefOf.SlaveSuppressionFallRate;
        var originalTerror = StatDefOf.Terror;
        var originalRecruitmentInspiration = InspirationDefOf.Inspired_Recruitment;
        bool originalInstantRecruit = DebugSettings.instantRecruit;
        var suppressionPatch = new XmlDocument();
        suppressionPatch.Load(Path.Combine(repo, "1.7/Patches/SSC_SlaveSuppressionOffset.xml"));
        var hediffXml = new XmlDocument();
        hediffXml.Load(Path.Combine(repo, "1.7/Defs/HediffDefs/SSC_CorruptionGelEffect.xml"));
        try
        {
            // Keep the interaction and need updates native. Supply mood and map/display inputs from the isolated host.
            foreach (var type in new[] { typeof(MoteMaker), typeof(Messages) })
                foreach (var method in AccessTools.GetDeclaredMethods(type).Where(m => m.Name is "ThrowText" or "Message"))
                    boundaries.Patch(method, prefix: new HarmonyMethod(typeof(Program), nameof(Skip)));
            boundaries.Patch(AccessTools.PropertyGetter(typeof(Pawn), nameof(Pawn.DrawPos)),
                prefix: new HarmonyMethod(typeof(Program), nameof(HypnosisTestDrawPos)));
            boundaries.Patch(AccessTools.PropertyGetter(typeof(Need_Mood), "CurInstantLevel"),
                prefix: new HarmonyMethod(typeof(Program), nameof(HypnosisTestMood)));
            boundaries.Patch(AccessTools.PropertyGetter(typeof(Need), "IsFrozen"),
                prefix: new HarmonyMethod(typeof(Program), nameof(Skip)));
            boundaries.Patch(AccessTools.PropertyGetter(typeof(Faction), nameof(Faction.OfPlayer)),
                prefix: new HarmonyMethod(typeof(Program), nameof(HypnosisTestPlayer)));
            boundaries.Patch(AccessTools.Method(typeof(ModLister), "AllModsActiveNoSuffix", new[] { typeof(IEnumerable<string>) }),
                prefix: new HarmonyMethod(typeof(Program), nameof(HypnosisTestIdeologyActive)));
            StatDefOf.NegotiationAbility = GelIngestionStat("NegotiationAbility", 1f);
            InspirationDefOf.Inspired_Recruitment ??= new InspirationDef { defName = "Inspired_Recruitment" };
            DebugSettings.instantRecruit = false;

            Check("hypnosis without Ideology scales native resistance with the shared stat", () =>
            {
                SetStatic(typeof(ModsConfig), "ideologyActive", false);
                interactions.CreateClassProcessor(typeof(Harmony_PrisonerWillAndResistance)).Patch();
                Require(Harmony.GetPatchInfo(recruit)?.Transpilers.Any(p => p.owner == interactions.Id) == true);
                Require(Harmony.GetPatchInfo(enslave)?.Transpilers.Any(p => p.owner == interactions.Id) != true);
                var withoutIdeology = DirectXmlToObject.ObjectFromXml<HediffDef>(hediffXml.DocumentElement["HediffDef"], false);
                var withoutDlc = ReadOwnerlessDef(repo);
                DirectXmlCrossRefLoader.ResolveAllWantedCrossReferences(FailMode.LogErrors);
                Require(withoutDlc.stages.All(s => s.statFactors.Any(m => m.stat == loss)
                    && s.statFactors.All(m => m.stat.defName != "CertaintyLossFactor")
                    && s.statOffsets?.Any(m => m.stat.defName == "RoyalFavorValue") != true));
                gelEffect.stages = withoutIdeology.stages;
                gelEffect.ResolveReferences();
                Require(gelEffect.stages.All(s => s.statFactors.All(m => m.stat.defName != "CertaintyLossFactor")
                    && s.statOffsets?.Any(m => m.stat.defName == "SlaveSuppressionOffset") != true));
                var withoutSuppression = new XmlDocument();
                withoutSuppression.LoadXml("<Defs/>");
                Require(DirectXmlToObject.ObjectFromXml<PatchOperationConditional>(suppressionPatch.DocumentElement["Operation"], false)
                    .Apply(withoutSuppression));
                Require(!withoutSuppression.DocumentElement.HasChildNodes);

                var warden = GelConsumer();
                var prisoner = HypnosisTestPrisoner();
                Near(1f, prisoner.GetStatValue(loss));
                float vanillaDrop = HypnosisTestResistanceDrop(warden, prisoner);
                Require(vanillaDrop > 0f);
                GelDose(prisoner);
                Near(vanillaDrop * 1.5f, HypnosisTestResistanceDrop(warden, prisoner));
                AttachToggleTraining(prisoner).pawnIdentity = PawnIdentity.Slave;
                prisoner.health.AddHediff(SSCDefOf.ChainOfSexSlave);
                Near(1.05f, GelWork(prisoner));
                Near(1.5f, prisoner.GetStatValue(loss));
                // 先有进度再施加催眠，验证偏移和产胶乘数的实际合成顺序。
                var producer = GelPawn();
                producer.health.AddHediff(SSCDefOf.ChainOfSexSlave);
                GelToggle(producer, true);
                Require(SSCHypnosisUtility.TryApply(producer, .75f));
                Near(1.15f * .90f, GelWork(producer));
                prisoner.guest = new Pawn_GuestTracker(prisoner);
                Near(vanillaDrop, HypnosisTestResistanceDrop(warden, prisoner));
            });
            interactions.UnpatchAll(interactions.Id);

            // MayRequire 在解析 XML 时生效。切换 DLC 后同时重载催眠和无主阶段，
            // 让监管、SSC 意志扣减和文化转化用例都使用同一组启用 Ideology 的定义。
            SetStatic(typeof(ModsConfig), "ideologyActive", true);
            StatDefOf.CertaintyLossFactor = GelIngestionStat("CertaintyLossFactor", 1f);
            var suppressionOffset = GelIngestionStat("SlaveSuppressionOffset", 0f);
            gelEffect.stages = DirectXmlToObject.ObjectFromXml<HediffDef>(hediffXml.DocumentElement["HediffDef"], false).stages;
            temporaryOwnerless = AddGelDef(ReadOwnerlessDef(repo));
            DirectXmlCrossRefLoader.ResolveAllWantedCrossReferences(FailMode.LogErrors);
            gelEffect.ResolveReferences();
            Require(errors.Count == 0, string.Join('\n', errors));

            Check("hypnosis will and resistance use the live target stat before native clamping", () =>
            {
                interactions.CreateClassProcessor(typeof(Harmony_PrisonerWillAndResistance)).Patch();
                Require(Harmony.GetPatchInfo(enslave)?.Transpilers.Any(p => p.owner == interactions.Id) == true);
                var warden = GelConsumer();
                GelDose(warden);
                var prisoner = HypnosisTestPrisoner();
                float vanillaResistanceDrop = HypnosisTestResistanceDrop(warden, prisoner);
                GelMiddleDose(prisoner);
                Near(vanillaResistanceDrop * 2f, HypnosisTestResistanceDrop(warden, prisoner));

                AttachToggleTraining(prisoner).pawnIdentity = PawnIdentity.Slave;
                prisoner.health.AddHediff(temporaryOwnerless);
                prisoner.guest.will = 5f;
                new InteractionWorker_EnslaveAttempt().Interacted(warden, prisoner, new(), out _, out _, out _, out _);
                Near(2.5f, prisoner.guest.will);

                prisoner.guest.resistance = vanillaResistanceDrop * 1.5f;
                new InteractionWorker_RecruitAttempt().Interacted(warden, prisoner, new(), out _, out _, out _, out _);
                Near(0f, prisoner.guest.resistance);
                var record = (ResistanceInteractionData)AccessTools.Field(typeof(Pawn_GuestTracker), "lastResistanceInteractionData").GetValue(prisoner.guest);
                Near(vanillaResistanceDrop * 2.5f, record.resistanceReduction);

                SSCCorruptionGelEffectUtility.Find(prisoner).Severity = .35f;
                prisoner.guest.will = 5f;
                new InteractionWorker_EnslaveAttempt().Interacted(warden, prisoner, new(), out _, out _, out _, out _);
                Near(3.125f, prisoner.guest.will);

                prisoner.health.RemoveHediff(SSCCorruptionGelEffectUtility.Find(prisoner));
                Near(vanillaResistanceDrop * 1.25f, HypnosisTestResistanceDrop(warden, prisoner));
                prisoner.guest.will = 5f;
                new InteractionWorker_EnslaveAttempt().Interacted(warden, prisoner, new(), out _, out _, out _, out _);
                Near(3.75f, prisoner.guest.will);
            });

            Check("SSC will loss uses the current prisoner stage once after the ritual modifier", () =>
            {
                var trainer = GelConsumer();
                var prisoner = HypnosisTestPrisoner();
                var comp = AttachToggleTraining(prisoner);
                comp.pawnIdentity = PawnIdentity.Slave;
                comp.ritualPhase = 2;
                Require(SSCHypnosisUtility.TryApply(prisoner, .8f));
                prisoner.guest.resistance = 12f;
                void Train(float remaining, bool ritual = false)
                {
                    prisoner.guest.will = 40f;
                    WillReductionUtility.ApplyWillReductionByCorruptionBand(trainer, prisoner, .08f, ritual);
                    Near(remaining, prisoner.guest.will);
                    Near(12f, prisoner.guest.resistance);
                }
                // 固定 40 点意志和 8% 理论增量，基础扣减 10.8。三阶催眠先给 ×2.5，
                // 一阶无主与催眠合成 ×3.125，第二阶段仪式额外乘 1.10。
                Train(13f);
                var progress = prisoner.health.AddHediff(temporaryOwnerless);
                Train(6.25f);
                Train(2.875f, ritual: true);
                progress.Severity = .9f;
                Near(5f, prisoner.GetStatValue(loss));
                Train(0f);
                prisoner.guest = new Pawn_GuestTracker(prisoner);
                Near(5f, prisoner.GetStatValue(loss));
                Near(1f, WillReductionUtility.GetPrisonerLossFactor(prisoner));
            });

            Check("a zero prisoner loss factor prevents SSC will loss", () =>
            {
                var prisoner = HypnosisTestPrisoner();
                prisoner.health.AddHediff(new HediffDef
                {
                    defName = "WardenTestZeroLoss", hediffClass = typeof(Hediff),
                    stages = new() { new HediffStage { statFactors = new() { new StatModifier { stat = loss, value = 0f } } } }
                });
                prisoner.guest.will = 5f;
                WillReductionUtility.ApplyWillReductionByCorruptionBand(GelConsumer(), prisoner, .08f, false);
                Near(5f, prisoner.guest.will);
            });

            Check("hypnosis restored from legacy time affects native conversion and suppression at the current stage", () =>
            {
                StatDefOf.ConversionPower = GelIngestionStat("ConversionPower", 1f);
                StatDefOf.Terror = GelIngestionStat("Terror", 0f);
                var gameRoot = Path.GetDirectoryName(typeof(StatDef).Assembly.Location);
                var vanillaStats = new XmlDocument();
                vanillaStats.Load(Path.Combine(gameRoot, "Data/Ideology/Defs/StatDefs/Stats_Pawns_Social.xml"));
                var operation = DirectXmlToObject.ObjectFromXml<PatchOperationConditional>(suppressionPatch.DocumentElement["Operation"], false);
                Require(operation.Apply(vanillaStats));
                StatDefOf.SlaveSuppressionFallRate = DirectXmlToObject.ObjectFromXml<StatDef>(
                    vanillaStats.SelectSingleNode("/Defs/StatDef[defName='SlaveSuppressionFallRate']"), false);
                DirectXmlCrossRefLoader.ResolveAllWantedCrossReferences(FailMode.LogErrors);

                var warden = GelConsumer();
                var oldPawn = GelConsumer();
                GelDose(oldPawn);
                var restored = Load(SaveWithLegacyGelTimer(oldPawn, 48000), GelConsumer());
                var effect = SSCCorruptionGelEffectUtility.Find(restored);
                Near(.80f, effect.Severity);
                var need = new Need_Suppression(restored) { def = new NeedDef { defName = "Suppression" } };
                restored.needs.AllNeeds.Add(need);
                need.CurLevel = .8f;

                float baselineCertainty = InteractionWorker_ConvertIdeoAttempt.CertaintyReduction(warden, GelConsumer());
                Require(baselineCertainty > 0f);
                Near(baselineCertainty * 2.5f, InteractionWorker_ConvertIdeoAttempt.CertaintyReduction(warden, restored));
                // 同一个催眠实例在未成形、无主和失去进度时切换，验证游戏实际读取的属性和信息页。
                AttachToggleTraining(restored).pawnIdentity = PawnIdentity.Slave;
                SSCAbilityToggleUtility.SyncMarkers(restored);
                Near(1f, GelWork(restored));
                var progress = restored.health.AddHediff(temporaryOwnerless);
                Near(1.15f, GelWork(restored));
                Near(baselineCertainty * 1.5f, InteractionWorker_ConvertIdeoAttempt.CertaintyReduction(warden, restored));
                Require(effect.CurStage.capMods.All(m => m.capacity.defName != "Consciousness"));
                // 原版实例信息会先检查出血资格，属性偏移行只携带格式化后的名称和值。
                var flesh = AccessTools.Field(typeof(RaceProperties), "fleshType");
                var originalFlesh = flesh.GetValue(human.race);
                var work = DefDatabase<StatDef>.GetNamed("WorkSpeedGlobal");
                var unlabeled = effect.CurStage.statOffsets.Concat(effect.CurStage.statFactors)
                    .Select(m => m.stat).Where(s => s.label == null).Distinct().ToList();
                try
                {
                    flesh.SetValue(human.race, new FleshTypeDef { defName = "Normal", isOrganic = true });
                    foreach (var stat in unlabeled) stat.label = stat.defName;
                    string offset = work.Worker.ValueToString(.15f, false, ToStringNumberSense.Offset);
                    Require(effect.SpecialDisplayStats(StatRequest.For(restored))
                        .Any(row => row.LabelCap == work.LabelCap && row.ValueString == offset));
                }
                finally
                {
                    foreach (var stat in unlabeled) stat.label = null;
                    flesh.SetValue(human.race, originalFlesh);
                }
                effect.Severity = .4f;
                Near(1.10f, GelWork(restored));
                restored.health.RemoveHediff(progress);
                Near(1f, GelWork(restored));
                Near(.4f, effect.Severity);
                Require(ReferenceEquals(effect.CurStage, gelEffect.stages[1]));
                effect.Severity = .8f;
                var fallRate = StatDefOf.SlaveSuppressionFallRate;
                Near(.05f, restored.GetStatValue(fallRate));
                need.NeedInterval();
                Require(MathF.Abs(need.CurLevel - (.8f - .0025f * .05f)) < .000001f);

                var apparelXml = new XmlDocument();
                apparelXml.Load(Path.Combine(repo, "1.7/Defs/ThingsDefs/SSC_CorruptionCrystalNecklace.xml"));
                var offsetNode = apparelXml.SelectSingleNode("/Defs/ThingDef/equippedStatOffsets/SlaveSuppressionOffset");
                Equal("Ludeon.RimWorld.Ideology", offsetNode.Attributes["MayRequire"].Value);
                var necklaceDef = Bare<ThingDef>();
                necklaceDef.equippedStatOffsets = new List<StatModifier>
                {
                    DirectXmlToObject.ObjectFromXml<StatModifier>(offsetNode, false)
                };
                DirectXmlCrossRefLoader.ResolveAllWantedCrossReferences(FailMode.LogErrors);
                restored.apparel = new Pawn_ApparelTracker(restored);
                var necklace = new Apparel { def = necklaceDef };
                restored.apparel.WornApparel.Add(necklace);
                Near(0f, restored.GetStatValue(fallRate));
                need.CurLevel = .8f;
                need.NeedInterval();
                Equal(.8f, need.CurLevel);
                restored.apparel.WornApparel.Remove(necklace);

                need.CurLevel = .2f;
                need.NeedInterval();
                Equal(.2f, need.CurLevel);

                need.CurLevel = .8f;
                effect.Severity = .55f;
                Near(.10f, restored.GetStatValue(fallRate));

                effect.Severity = .35f;
                Near(baselineCertainty * 1.5f, InteractionWorker_ConvertIdeoAttempt.CertaintyReduction(warden, restored));
                Near(.15f, restored.GetStatValue(fallRate));

                var other = restored.health.AddHediff(new HediffDef
                {
                    defName = "WardenTestSuppressionOffset", label = "test offset", hediffClass = typeof(Hediff),
                    stages = new() { new HediffStage { statOffsets = new() { new StatModifier { stat = suppressionOffset, value = .04f } } } }
                });
                Near(.11f, restored.GetStatValue(fallRate));

                restored.health.RemoveHediff(effect);
                Near(.16f, restored.GetStatValue(fallRate));
                restored.health.RemoveHediff(other);
                Near(.20f, restored.GetStatValue(fallRate));
                Near(baselineCertainty, InteractionWorker_ConvertIdeoAttempt.CertaintyReduction(warden, restored));
            });
        }
        finally
        {
            interactions.UnpatchAll(interactions.Id);
            boundaries.UnpatchAll(boundaries.Id);
            SetStatic(typeof(ModsConfig), "ideologyActive", originalIdeology);
            gelEffect.stages = originalStages;
            // 印记分区会按自己的 DLC 组合重新载入四阶定义。
            if (temporaryOwnerless != null)
                AccessTools.DeclaredMethod(typeof(DefDatabase<HediffDef>), "Remove").Invoke(null, new object[] { temporaryOwnerless });
            StatDefOf.NegotiationAbility = originalNegotiation;
            StatDefOf.ConversionPower = originalConversion;
            StatDefOf.CertaintyLossFactor = originalCertainty;
            StatDefOf.SlaveSuppressionFallRate = originalSuppression;
            StatDefOf.Terror = originalTerror;
            InspirationDefOf.Inspired_Recruitment = originalRecruitmentInspiration;
            DebugSettings.instantRecruit = originalInstantRecruit;
        }
    }

    private static Pawn HypnosisTestPrisoner()
    {
        var prisoner = GelConsumer(mood: true);
        prisoner.kindDef = new PawnKindDef { defName = "HypnosisTestPrisoner", race = human };
        prisoner.guest = new Pawn_GuestTracker(prisoner);
        AccessTools.Field(typeof(Pawn_GuestTracker), "guestStatusInt").SetValue(prisoner.guest, GuestStatus.Prisoner);
        AccessTools.Field(typeof(Pawn_GuestTracker), "hostFactionInt").SetValue(prisoner.guest, hypnosisTestColony);
        return prisoner;
    }

    private static float HypnosisTestResistanceDrop(Pawn warden, Pawn prisoner)
    {
        Require(!prisoner.AnimalOrWildMan() && !DebugSettings.instantRecruit &&
            warden.InspirationDef != InspirationDefOf.Inspired_Recruitment,
            "The warden fixture must use the ordinary resistance branch.");
        prisoner.guest.resistance = 20f;
        new InteractionWorker_RecruitAttempt().Interacted(warden, prisoner, new(), out _, out _, out _, out _);
        return 20f - prisoner.guest.resistance;
    }

    private static bool HypnosisTestDrawPos(ref Vector3 __result)
    {
        __result = Vector3.zero;
        return false;
    }

    private static bool HypnosisTestMood(ref float __result)
    {
        __result = .6f;
        return false;
    }

    private static bool HypnosisTestPlayer(ref Faction __result)
    {
        __result = hypnosisTestColony;
        return false;
    }

    private static bool HypnosisTestIdeologyActive(IEnumerable<string> __0, ref bool __result)
    {
        if (!__0.SequenceEqual(new[] { "ludeon.rimworld.ideology" }, StringComparer.OrdinalIgnoreCase)) return true;
        __result = ModsConfig.IdeologyActive;
        return false;
    }
}
