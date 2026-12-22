using System.Reflection.Emit;
using System.Xml;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using SexSlaveCraft;
using Verse;
using Matrix4x4 = UnityEngine.Matrix4x4;
using Vector3 = UnityEngine.Vector3;

internal static partial class Program
{
    // 沿用凝胶分区的原生角色、身份和需求。隔离研究进度、殖民地和世界，直接读取项目 XML。
    private static void ConversionProjectTests(string repo)
    {
        var scope = new Harmony("ssc.tests.crystal.conversion");
        var game = Current.Game;
        var oldLetters = game.letterStack;
        var oldNegative = LetterDefOf.NegativeEvent;
        var oldNeutral = LetterDefOf.NeutralEvent;
        var oldLanguage = LanguageDatabase.activeLanguage;
        var oldDefault = LanguageDatabase.defaultLanguage;
        var previousResearch = game.researchManager;
        var previousQuests = game.questManager;
        var previousWorld = game.World;
        var maps = AccessTools.Field(typeof(Game), "maps");
        var previousMaps = maps.GetValue(game);
        var difficulty = game.storyteller.difficulty;
        bool previousLoyalty = difficulty.unwaveringPrisoners;
        try
        {
            scope.Patch(AccessTools.PropertyGetter(typeof(Faction), nameof(Faction.OfPlayer)),
                prefix: new HarmonyMethod(typeof(Program), nameof(HypnosisTestPlayer)));
            scope.Patch(AccessTools.PropertyGetter(typeof(Faction), nameof(Faction.OfPlayerSilentFail)),
                prefix: new HarmonyMethod(typeof(Program), nameof(HypnosisTestPlayer)));
            scope.Patch(AccessTools.Method(typeof(PawnUtility), nameof(PawnUtility.EverBeenColonistOrTameAnimal)),
                prefix: new HarmonyMethod(typeof(Program), nameof(Skip)));
            game.World = Bare<World>();
            game.World.worldPawns = new WorldPawns();
            maps.SetValue(game, new List<Map> { Bare<Map>() });
            game.researchManager = new ResearchManager();
            // 原版入舱资格通过 IsQuestLodger 查任务派系。测试地图没有访客任务。
            game.questManager = new QuestManager();
            difficulty.unwaveringPrisoners = true;
            var research = new ResearchProjectDef { defName = "SSC_RES_CorruptionCrystalPrecisionControl", baseCost = 2500 };
            DefDatabase<ResearchProjectDef>.Add(research);
            var reshaping = new ResearchProjectDef { defName = "SSC_RES_ConversionBodyReshaping", baseCost = 3000 };
            DefDatabase<ResearchProjectDef>.Add(reshaping);
            var mind = new ResearchProjectDef { defName = "SSC_RES_ConversionMindReshaping", baseCost = 3000 };
            DefDatabase<ResearchProjectDef>.Add(mind);
            var shaping = new ResearchProjectDef { defName = "SSC_RES_BeautyTraitShaping", baseCost = 4000 };
            DefDatabase<ResearchProjectDef>.Add(shaping);
            var xml = new XmlDocument();
            // 只截住原版投递边界，逐项校验、实际效果读取和信件生成全部走生产路径。
            game.letterStack = new LetterStack();
            LetterDefOf.NegativeEvent ??= new LetterDef { defName = "NegativeEvent" };
            LetterDefOf.NeutralEvent ??= new LetterDef { defName = "NeutralEvent" };
            xml.Load(Path.Combine(repo, "1.7/Defs/LetterDefs/SSC_ConversionPod.xml"));
            // 独立宿主不启动 DLC。模拟已启用 Biotech 后的节点，再由原版解析继承关系。
            var letterNode = xml.DocumentElement["LetterDef"];
            Require(letterNode.GetAttribute("MayRequire") == "Ludeon.RimWorld.Biotech");
            letterNode.RemoveAttribute("MayRequire");
            var core = new XmlDocument();
            core.Load(Path.Combine(Path.GetDirectoryName(typeof(LetterDef).Assembly.Location),
                "Data/Core/Defs/Misc/LetterDefs/StandardLetters.xml"));
            if (DefDatabase<SoundDef>.GetNamedSilentFail("LetterArrive_Good") == null)
                DefDatabase<SoundDef>.Add(new SoundDef { defName = "LetterArrive_Good" });
            LetterDef complete;
            XmlInheritance.Clear();
            try
            {
                XmlInheritance.TryRegister(core.SelectSingleNode("/Defs/LetterDef[@Name='PositiveEvent']"), null);
                XmlInheritance.TryRegister(letterNode, null);
                XmlInheritance.Resolve();
                complete = DirectXmlToObject.ObjectFromXml<LetterDef>(letterNode, true);
            }
            finally { XmlInheritance.Clear(); }
            DefDatabase<LetterDef>.Add(complete);
            scope.Patch(AccessTools.GetDeclaredMethods(typeof(LetterStack))
                .Single(m => m.Name == nameof(LetterStack.ReceiveLetter) && m.GetParameters().Length == 10),
                prefix: new HarmonyMethod(typeof(Program), nameof(CaptureConversionLetter)) { priority = Priority.First });
            LoadBodyManagementLanguage(repo, "English");
            foreach (string file in new[] { "SSC_ConversionPod.xml", "SSCConversionProjects.xml" })
            {
                xml.Load(Path.Combine(repo, "1.7/Languages/English/Keyed", file));
                foreach (XmlElement node in xml.DocumentElement.SelectNodes("*"))
                    LanguageDatabase.activeLanguage.keyedReplacements[node.Name] = new LoadedLanguage.KeyedReplacement
                        { key = node.Name, value = node.InnerText.Replace("\\n", "\n") };
            }
            xml.Load(Path.Combine(repo, "1.7/Defs/SSCConversionProjects.xml"));
            foreach (XmlNode node in xml.DocumentElement.SelectNodes("SexSlaveCraft.SSCConversionProjectDef"))
                DefDatabase<SSCConversionProjectDef>.Add(DirectXmlToObject.ObjectFromXml<SSCConversionProjectDef>(node, false));
            foreach (string capacity in new[] { "Moving", "Manipulation" })
                if (DefDatabase<PawnCapacityDef>.GetNamedSilentFail(capacity) == null)
                    DefDatabase<PawnCapacityDef>.Add(new PawnCapacityDef { defName = capacity });
            GelIngestionStat("GlobalLearningFactor", 1f);
            GelIngestionStat("MentalBreakThreshold", .35f);
            xml.Load(Path.Combine(repo, "1.7/Defs/HediffDefs/SSC_ConversionAftereffect.xml"));
            var recoveryDef = AddGelDef(DirectXmlToObject.ObjectFromXml<HediffDef>(xml.DocumentElement["HediffDef"], false));
            DirectXmlCrossRefLoader.ResolveAllWantedCrossReferences(FailMode.LogErrors);
            foreach (var def in DefDatabase<SSCConversionProjectDef>.AllDefsListForReading)
            {
                def.ResolveReferences();
                Require(def.ConfigurationError() == null, def.defName + " " + def.ConfigurationError());
            }
            Require(errors.Count == 0, string.Join('\n', errors));
            SSCConversionSelection Select(string name, int tier = 0)
                => new(DefDatabase<SSCConversionProjectDef>.GetNamed("SSC_Conversion_" + name), tier);
            var will = Select("Will");
            var resistance = Select("Resistance");
            var loyalty = Select("Loyalty");
            var induction = Select("Corruption", 2);
            var progress = (Dictionary<ResearchProjectDef, float>)AccessTools.Field(typeof(ResearchManager), "progress")
                .GetValue(game.researchManager);
            // 将角色登记为已回到测试地图，保留真实的 Spawned 和 Suspended 判定。
            // 找落点、容器弹出及事件通知由建筑阶段验证，不在项目测试里替代实际写入。
            static void Release(Pawn p)
            {
                AccessTools.Field(typeof(Thing), "mapIndexOrState").SetValue(p, (sbyte)0);
                Require(p.Spawned && !p.Suspended, "Expected an active pawn on the test map.");
            }

            // 直接设置原版身份，避免完整俘获／转奴流程重新随机生成意志和抵抗。
            static Pawn Member(GuestStatus status)
            {
                var p = HypnosisTestPrisoner();
                // 已生成的奴隶在原版 IsColonist 查询中还会检查当前任务是否正离开地图。
                p.jobs = new Verse.AI.Pawn_JobTracker(p);
                if (status != GuestStatus.Prisoner)
                {
                    AccessTools.Field(typeof(Thing), "factionInt").SetValue(p, hypnosisTestColony);
                    AccessTools.Field(typeof(Pawn_GuestTracker), "guestStatusInt").SetValue(p.guest, status);
                    AccessTools.Field(typeof(Pawn_GuestTracker), "hostFactionInt").SetValue(p.guest, null);
                }
                return p;
            }

            Check("conversion quotes distinct corruption tiers and applies the actual capped increase only after release", () =>
            {
                var p = Member(GuestStatus.Prisoner);
                var need = GelUseNeed(p);
                need.SetCorruption(.65f);
                progress.Remove(research);
                Require(!SSCConversionUtility.TryQuote(p, new[] { induction }, out _, out string key) && key == "SSC_Conversion_Research");
                progress[research] = research.baseCost;
                var options = SSCConversionUtility.GetOptions(p, induction.Project).ToArray();
                Near(.9f, options[0].Preview.After);
                Require(options[2].ReasonKey != null && options[3].ReasonKey != null);
                // 绕过菜单直接提交同样要拒绝冗余档位。
                Require(!SSCConversionUtility.TryQuote(p, new[] { options[2].Selection }, out _, out _));
                Require(!SSCConversionUtility.TryQuote(p, new[] { induction, options[0].Selection }, out _, out _));
                Require(SSCConversionUtility.TryQuote(p, new[] { induction }, out var quote, out _));
                Near(1f, quote.Items.Single().After);
                Require(quote.PnaCost == 10 && quote.WorkTicks == 6 * GenDate.TicksPerHour &&
                        quote.Aftereffect == SSCConversionAftereffect.Mild);
                Require(!SSCConversionUtility.ApplyProjects(p, quote));
                Near(.65f, need.CurLevel);
                Release(p);
                Require(SSCConversionUtility.ApplyProjects(p, quote));
                Near(1f, need.CurLevel);
                Require(!SSCConversionUtility.TryQuote(p, new[] { induction }, out _, out _));
            });

            progress[research] = research.baseCost;
            Check("conversion keeps the original personality throughout quoting and release", () =>
            {
                var p = Member(GuestStatus.Prisoner);
                p.guest.will = 4f;
                p.guest.resistance = 7f;
                Require(SSCConversionUtility.TryQuote(p, new[] { will }, out var original, out _));

                // 模拟取得后一个选项时发生人格更换。角色、各项数值和跟踪器均不变，
                // 只有原人格凭据失效，不能用第二项读取后取得的新凭据承接第一项的选择。
                IEnumerable<SSCConversionSelection> ChangingSelection()
                {
                    yield return will;
                    Require(SSCPersonalityRuntimeUtility.TryBeginMutation(p, out var mutation));
                    mutation.Dispose();
                    yield return resistance;
                }

                Require(!SSCConversionUtility.TryQuote(p, ChangingSelection(), out var mixed, out _) && mixed == null,
                    "A mixed-personality quote must be rejected.");
                Release(p);
                Require(!SSCConversionUtility.ApplyProjects(p, original));
                Require(p.guest.will == 4f && p.guest.resistance == 7f);
            });

            // 最小地图只隔离容器通知、供电图标和落点搜索。仍由生产舱体扣料、推进和结算。
            foreach (string method in new[] { "NotifyAdded", "NotifyRemoved" })
                scope.Patch(AccessTools.Method(typeof(ThingOwner), method, new[] { typeof(Thing) }),
                    prefix: new HarmonyMethod(typeof(Program), nameof(Skip)));
            scope.Patch(AccessTools.Method(typeof(CompPowerTrader), "UpdateOverlays"),
                prefix: new HarmonyMethod(typeof(Program), nameof(Skip)));
            // CompRefuelable 初次使用时会创建燃料条材质。宿主不加载着色器，保留真实库存和用尽信号。
            scope.Patch(AccessTools.Method(typeof(SolidColorMaterials), "SimpleSolidColorMaterial",
                new[] { typeof(UnityEngine.Color), typeof(bool) }), prefix: new HarmonyMethod(typeof(Program), nameof(Skip)));
            scope.Patch(AccessTools.Method(typeof(ThingOwner), "TryDrop", new[] {
                typeof(Thing), typeof(IntVec3), typeof(Map), typeof(ThingPlaceMode), typeof(Thing).MakeByRefType(),
                typeof(Action<Thing, int>), typeof(Predicate<IntVec3>), typeof(bool) }),
                prefix: new HarmonyMethod(typeof(Program), nameof(ConversionDrop)));
            scope.Patch(AccessTools.Method(typeof(Messages), nameof(Messages.Message),
                new[] { typeof(string), typeof(LookTargets), typeof(MessageTypeDef), typeof(bool) }),
                prefix: new HarmonyMethod(typeof(Program), nameof(Skip)));

            static Building_SSCConversionPod TestPod()
            {
                var pod = new Building_SSCConversionPod { def = Bare<ThingDef>() };
                pod.def.hasInteractionCell = true;
                AccessTools.Field(typeof(Thing), "factionInt").SetValue(pod, Faction.OfPlayer);
                AccessTools.Field(typeof(Thing), "mapIndexOrState").SetValue(pod, (sbyte)0);
                return pod;
            }

            var specialization = Select("Specialization");
            Check("conversion specialization respects research and whitelist, persists the paid direction and keeps other progress", () =>
            {
                var p = Member(GuestStatus.Prisoner);
                var comp = AttachToggleTraining(p);
                comp.pawnIdentity = PawnIdentity.Slave;
                var pod = TestPod();
                Require(pod.innerContainer.TryAdd(p));
                var selection = new[] { specialization };
                Require(!SSCConversionUtility.TryQuote(p, selection, out _, out var key) && key == "SSC_Conversion_Research");
                progress[mind] = float.MaxValue;
                Require(!SSCConversionUtility.TryQuote(p, selection, out _, out key) && key == "SSC_Conversion_NoSpecialization");
                comp.SetSpecialization(SexSlaveSpecializationType.Bus);
                comp.AddSpecializationProgress(.25f);
                comp.SetSpecialization(SexSlaveSpecializationType.Combatant);
                comp.AddSpecializationProgress(.45f);
                var allowed = specialization.Project.allowedSpecializations;
                try
                {
                    specialization.Project.allowedSpecializations = new() { SexSlaveSpecializationType.Bus };
                    Require(!SSCConversionUtility.TryQuote(p, selection, out _, out key) && key == "SSC_Conversion_SpecializationUnsupported");
                    specialization.Project.allowedSpecializations.Add(SexSlaveSpecializationType.Bus);
                    Require(!SSCConversionUtility.TryQuote(p, selection, out _, out key) && key == "SSC_Conversion_Invalid");
                }
                finally { specialization.Project.allowedSpecializations = allowed; }
                var draft = new SSCConversionDraft(pod, p);
                draft.Change(specialization.Project, 0);
                Require(draft.Matches(pod, p) && draft.Quote.PnaCost == 40, draft.ReasonKey);
                Near(.45f, comp.specializationProgress);
                var plan = ReloadConversion(new SSCConversionPlan(p, draft.Quote), p);
                Require(plan.Bind(p) && plan.Quote.Items.Single().Specialization == SexSlaveSpecializationType.Combatant);
                pod.innerContainer.Remove(p);
                Release(p);
                Require(plan.Advance(true, finishNow: true));
                conversionLetters.Clear();
                plan.Settle(p);
                Near(1f, comp.specializationProgress);
                Require(conversionLetters.Count == 1 && !CombatantSpecializationUtility.HasFinalState(p));
                comp.SetSpecialization(SexSlaveSpecializationType.Bus);
                Near(.25f, comp.specializationProgress);
                comp.SetSpecialization(SexSlaveSpecializationType.Combatant);
                Near(1f, comp.specializationProgress);
            });
            progress[mind] = float.MaxValue;
            Check("conversion reads officer marker progress without maintaining or charging for finished training", () =>
            {
                var oldChain = SSCDefOf.ChainOfSexSlave;
                var oldOfficer = SSCDefOf.SSC_Hediff_TrainerOfficer;
                try
                {
                    var p = Member(GuestStatus.Guest);
                    var comp = AttachToggleTraining(p);
                    comp.pawnIdentity = PawnIdentity.Slave;
                    comp.specializationType = SexSlaveSpecializationType.TrainerOfficer;
                    // 直接放入旧标记，避免测试准备阶段触发挂链维护，提前抹平进度差异。
                    SSCDefOf.ChainOfSexSlave = new HediffDef
                    {
                        defName = "Hediff_ChainOfSexSlave", hediffClass = typeof(Hediff_ChainOfSexSlave), maxSeverity = 1f,
                        stages = new[] { 0f, .1f, .3f, .5f, .9f }.Select(min => new HediffStage { minSeverity = min }).ToList()
                    };
                    p.health.hediffSet.hediffs.Add(new Hediff_ChainOfSexSlave
                        { def = SSCDefOf.ChainOfSexSlave, pawn = p, target = Member(GuestStatus.Guest), Severity = .95f });
                    SSCDefOf.SSC_Hediff_TrainerOfficer = new HediffDef
                        { defName = "SSC_Hediff_TrainerOfficer", hediffClass = typeof(Hediff), maxSeverity = 1f };
                    var marker = new Hediff { def = SSCDefOf.SSC_Hediff_TrainerOfficer, pawn = p, Severity = .01f };
                    p.health.hediffSet.hediffs.Add(marker);
                    var selection = new[] { specialization };
                    Require(SSCConversionUtility.TryQuote(p, selection, out var initial, out var key), key);
                    Near(0f, initial.Items.Single().Before);
                    comp.specializationProgress = .45f;
                    marker.Severity = 1f;
                    Require(!SSCConversionUtility.TryQuote(p, selection, out _, out key) && key == "SSC_Conversion_SpecializationComplete");
                    Near(.45f, comp.specializationProgress);
                    marker.Severity = .8f;
                    Require(SSCConversionUtility.TryQuote(p, selection, out var paid, out key), key);
                    Near(.8f, paid.Items.Single().Before);
                    Near(.45f, comp.specializationProgress);
                    TrainerSpecializationLifecycle.Maintain(p);
                    Near(.8f, comp.specializationProgress);
                    Release(p);
                    Require(SSCConversionUtility.ApplyProjects(p, paid));
                    Near(1f, marker.Severity);
                }
                finally
                {
                    SSCDefOf.ChainOfSexSlave = oldChain;
                    SSCDefOf.SSC_Hediff_TrainerOfficer = oldOfficer;
                }
            });
            Check("conversion letter keeps the completed specialization across later direction and training component changes", () =>
            {
                var p = Member(GuestStatus.Prisoner);
                var comp = AttachToggleTraining(p);
                comp.pawnIdentity = PawnIdentity.Slave;
                comp.specializationType = SexSlaveSpecializationType.Combatant;
                comp.specializationProgress = .45f;
                Require(SSCConversionUtility.TryQuote(p, new[] { specialization }, out var quote, out var key), key);
                Release(p);
                var results = new List<SSCConversionResult>();
                Require(SSCConversionUtility.ApplyProjects(p, quote, results));
                Near(1f, comp.specializationProgress);

                // 模拟项目执行后、催眠和后遗症回调期间的变化。两次只重建通知，不重做项目。
                void CheckLetter()
                {
                    conversionLetters.Clear();
                    SSCConversionLetter.Send(p, results, null, quote.PnaCost, quote.WorkTicks, quote.WorkTicks);
                    var letter = conversionLetters.Single();
                    Require(letter.def == complete && letter.body.Contains("45% → 100%"), letter.body);
                    conversionLetters.Clear();
                }
                comp.SetSpecialization(SexSlaveSpecializationType.Bus);
                CheckLetter();
                var replacement = AttachToggleTraining(p);
                replacement.pawnIdentity = PawnIdentity.Slave;
                replacement.specializationType = SexSlaveSpecializationType.Combatant;
                replacement.specializationProgress = .07f;
                CheckLetter();
                Near(.07f, replacement.specializationProgress);
            });
            Check("conversion reads legacy pet progress without writing, then completes ordinary fox training once", () =>
            {
                var p = Member(GuestStatus.Prisoner);
                var comp = AttachToggleTraining(p);
                comp.pawnIdentity = PawnIdentity.Slave;
                comp.specializationType = SexSlaveSpecializationType.PetFox;
                comp.foxResearchPointRemainder = .75d;
                var def = PetSpecializationUtility.GetBaseHediffDef(comp.specializationType) ??
                    AddGelDef(new HediffDef { defName = "SSC_Hediff_PetFox", hediffClass = typeof(Hediff), maxSeverity = 1f });
                var ordinary = p.health.AddHediff(def);
                ordinary.Severity = .8f;
                var selection = new[] { specialization };
                Require(SSCConversionUtility.TryQuote(p, selection, out var paid, out var key), key);
                Near(.8f, paid.Items.Single().Before);
                Near(0f, comp.specializationProgress);
                Release(p);
                ordinary.Severity = 1f;
                Require(!SSCConversionUtility.ApplyProjects(p, paid) && comp.foxResearchPointRemainder == .75d);
                ordinary.Severity = .8f;
                Require(SSCConversionUtility.ApplyProjects(p, paid));
                Near(1f, comp.specializationProgress);
                Near(1f, ordinary.Severity);
                Require(comp.foxResearchPointRemainder == 0d && !SSCConversionUtility.ApplyProjects(p, paid));
            });
            Check("conversion refuses equal-progress direction and tracker swaps without dropping other paid rows", () =>
            {
                var p = Member(GuestStatus.Prisoner);
                var comp = AttachToggleTraining(p);
                comp.pawnIdentity = PawnIdentity.Slave;
                comp.specializationType = SexSlaveSpecializationType.Combatant;
                comp.specializationProgress = CompSexSlaveTraining.SpecializationCompletionProgress;
                Require(!SSCConversionUtility.TryQuote(p, new[] { specialization }, out _, out var key) &&
                    key == "SSC_Conversion_SpecializationComplete");
                comp.specializationProgress = .45f;
                var pod = TestPod();
                p.guest.will = 4;
                Require(pod.innerContainer.TryAdd(p));
                var draft = new SSCConversionDraft(pod, p);
                draft.Change(specialization.Project, 0);
                draft.Change(will.Project, 0);
                Require(draft.Matches(pod, p), draft.ReasonKey);
                var quote = draft.Quote;
                comp.specializationType = SexSlaveSpecializationType.Bus;
                Require(!draft.Matches(pod, p));
                pod.innerContainer.Remove(p);
                Release(p);
                Require(SSCConversionUtility.ApplyProjects(p, quote) && p.guest.will == 0);
                Near(.45f, comp.specializationProgress);
                comp.specializationType = SexSlaveSpecializationType.Combatant;
                Require(SSCConversionUtility.TryQuote(p, new[] { specialization }, out var paid, out key), key);
                var plan = new SSCConversionPlan(p, paid);
                var replacement = AttachToggleTraining(p);
                replacement.pawnIdentity = PawnIdentity.Slave;
                replacement.specializationType = comp.specializationType;
                replacement.specializationProgress = comp.specializationProgress;
                plan = ReloadConversion(plan, p);
                Require(plan.Bind(p) && !SSCConversionUtility.ApplyProjects(p, plan.Quote));
                Near(.45f, replacement.specializationProgress);
            });

            // 与完整宿主共用 RJW 部位绑定，独立运行时只补齐此处使用的研究和健康定义。
            LoadRitualPartLookupDefs();
            var training = SSCDefOf.SSC_BodyPartTraining;
            var organs = SSCDefOf.SSC_RES_UterusDevelopment;
            var originalBody = human.race.body;
            var originalStomach = SSCDefOf.Stomach;
            var originalMoving = BodyPartTagDefOf.MovingLimbCore;
            var originalMissing = HediffDefOf.MissingBodyPart;
            var originalFullProcess = SSCDefOf.SSC_FullGelatinizationTemporary;
            var originalFullBody = SSCDefOf.SSC_FullGelatinizedBody;
            var flesh = AccessTools.Field(typeof(RaceProperties), "fleshType");
            var originalFlesh = flesh.GetValue(human.race);
            // 同胃部专项，独立宿主不加载 RJW 全套器官 Def。只在其静态初始化期间隔离无关缺件日志。
            HashSet<BodyPartDef> mouths;
            bootstrap = true;
            try { mouths = (HashSet<BodyPartDef>)AccessTools.Field(typeof(rjw.Genital_Helper), "mouthBPs").GetValue(null); }
            finally { bootstrap = false; }
            var mouth = new BodyPartDef { defName = "PodJaw", label = "jaw", hitPoints = 15,
                tags = new() { BodyPartTagDefOf.EatingSource } };
            mouths.Add(mouth);
            try
            {
                SSCDefOf.SSC_BodyPartTraining ??= new ResearchProjectDef { defName = "SSC_RES_BodyPartTraining", baseCost = 800 };
                SSCDefOf.SSC_RES_UterusDevelopment ??= new ResearchProjectDef { defName = "SSC_RES_UterusDevelopment", baseCost = 2000 };
                progress[SSCDefOf.SSC_BodyPartTraining] = float.MaxValue;
                SSCDefOf.Stomach ??= new BodyPartDef { defName = "Stomach", label = "stomach", hitPoints = 10 };
                var body = new BodyDef { defName = "PodBody", corePart = new BodyPartRecord { def = BodyPartDefOf.Torso } };
                foreach (var part in new[] { BodyPartDefOf.Hand, BodyPartDefOf.Hand, mouth, SSCDefOf.Stomach })
                    body.corePart.parts.Add(new BodyPartRecord { def = part });
                BodyPartTagDefOf.MovingLimbCore ??= new BodyPartTagDef { defName = "MovingLimbCore" };
                HediffDefOf.MissingBodyPart ??= new HediffDef { defName = "MissingBodyPart", label = "missing",
                    hediffClass = typeof(Hediff_MissingPart), initialSeverity = 1, isBad = true };
                var arm = new BodyPartDef { defName = "PodArm", label = "arm", hitPoints = 30,
                    tags = new() { BodyPartTagDefOf.ManipulationLimbCore } };
                var leg = new BodyPartDef { defName = "PodLeg", label = "leg", hitPoints = 30,
                    tags = new() { BodyPartTagDefOf.MovingLimbCore } };
                var limbs = new[] { arm, arm, leg, leg }.Select(d => new BodyPartRecord { def = d }).ToArray();
                body.corePart.parts.AddRange(limbs);
                body.ResolveReferences();
                DefDatabase<BodyDef>.Add(body);
                human.race.body = body;
                var corpses = Bare<ThingCategoryDef>();
                corpses.defName = "CorpsesHumanlike";
                flesh.SetValue(human.race, new FleshTypeDef { defName = "Normal", isOrganic = true, corpseCategory = corpses });
                foreach (string name in new[] { "Hand", "Oral", "Breast" })
                    if (DefDatabase<HediffDef>.GetNamedSilentFail("SSC_Exp_" + name) == null)
                        AddGelDef(new HediffDef { defName = "SSC_Exp_" + name, hediffClass = typeof(Hediff), maxSeverity = 1 });
                Check("conversion retains original limbs and organs across a mixed draft, payment and reload", () =>
                {
                    var p = Member(GuestStatus.Prisoner);
                    var pod = TestPod();
                    p.guest.will = 4;
                    var hands = Select("Extremities");
                    var hand = DefDatabase<HediffDef>.GetNamed("SSC_Exp_Hand");
                    var left = p.health.AddHediff(hand, body.corePart.parts[0]);
                    left.Severity = .35f;
                    var breast = SupplyOrgan(p, rjw.GenitalFamily.Breasts, 1);
                    SupplyOrgan(p, rjw.GenitalFamily.Anus, 1);
                    Require(pod.innerContainer.TryAdd(p));
                    Require(!SSCConversionUtility.TryQuote(p, new[] { hands }, out _, out var key) && key == "SSC_Conversion_Research");
                    progress[reshaping] = float.MaxValue;
                    var draft = new SSCConversionDraft(pod, p);
                    foreach (var entry in new[] { hands, will, Select("Upper"), Select("Lower") })
                        draft.Change(entry.Project, 0);
                    Require(draft.Matches(pod, p) && draft.Quote.PnaCost == 55 && draft.Quote.Items.Count == 4, draft.ReasonKey);
                    Near(.35f, left.Severity);
                    var plan = new SSCConversionPlan(p, draft.Quote);
                    p.health.hediffSet.hediffs.Remove(breast);
                    SupplyOrgan(p, rjw.GenitalFamily.Breasts, 1);
                    Require(!draft.Matches(pod, p), "Same price must not authorize a replacement organ");
                    // 心智页撤选会触发整单重算，不能重新授权身体页上未重新确认的器官。
                    draft.Change(will.Project, null);
                    Require(!draft.Matches(pod, p) && draft.ReasonKey == "SSC_Pod_Changed",
                        "Editing the other tab must not accept a replacement organ");
                    draft.Change(Select("Upper").Project, null);
                    Require(draft.Matches(pod, p) && draft.Quote.PnaCost == 35, "Removing the stale row must restore a valid draft");
                    plan = ReloadConversion(plan, p);
                    Require(plan.Bind(p));
                    pod.innerContainer.Remove(p);
                    Release(p);
                    conversionLetters.Clear();
                    Require(plan.Advance(true, finishNow: true));
                    plan.Settle(p);
                    Require(p.guest.will == 0 && left.Severity == 1f &&
                        p.health.hediffSet.hediffs.Count(h => h.def == hand && h.Severity == 1f) == 2);
                    Require(p.health.hediffSet.hediffs.Any(h => h.def.defName == "SSC_Exp_Oral" && h.Severity == 1f));
                    Require(p.health.hediffSet.hediffs.Any(h => h.def.defName == "SSC_Exp_Anus" && h.Severity == 1f));
                    Require(p.health.hediffSet.hediffs.All(h => h.def.defName != "SSC_Exp_Breast"));
                    Require(conversionLetters.Count == 1, string.Join('\n', errors));
                    var letter = conversionLetters.Single();
                    Require(letter.def == complete && letter.body.Contains("35% → 100%") &&
                        letter.body.Contains("SSC_Pod_LetterChanged".Translate()), letter.body);
                });

                progress[reshaping] = float.MaxValue;
                var partialGel = new ResearchProjectDef { defName = "SSC_RES_GelatinizationPartial", baseCost = 2000 };
                DefDatabase<ResearchProjectDef>.Add(partialGel);
                var gelatinize = Select("LimbGelatinization");
                var gelArm = AddGelDef(new HediffDef { defName = "Hediff_GelatinizedArm", label = "gel arm",
                    hediffClass = typeof(Hediff_GelatinizedArm) });
                var gelLeg = AddGelDef(new HediffDef { defName = "Hediff_GelatinizedLeg", label = "gel leg",
                    hediffClass = typeof(Hediff_GelatinizedLeg) });
                var temporary = new HediffDef { defName = "Hediff_GelatinizationTemporary",
                    hediffClass = typeof(Hediff_GelatinizationTemporary), initialSeverity = .1f };
                // 只挂全身标记，不附带手术的空壳前置，独立验证转化舱没有按全身状态拦截。
                SSCDefOf.SSC_FullGelatinizationTemporary = new HediffDef { defName = "SSC_FullGelatinizationTemporary",
                    hediffClass = typeof(Hediff) };
                SSCDefOf.SSC_FullGelatinizedBody = new HediffDef { defName = "SSC_FullGelatinizedBody",
                    hediffClass = typeof(Hediff) };
                Check("conversion completes local adaptation with hand training and preserves ongoing full gelatinization across reload", () =>
                {
                    var p = Member(GuestStatus.Prisoner);
                    var full = p.health.AddHediff(SSCDefOf.SSC_FullGelatinizationTemporary);
                    var local = p.health.AddHediff(temporary, limbs[0]);
                    var selection = new[] { gelatinize, Select("Extremities") };
                    Require(!SSCConversionUtility.TryQuote(p, selection, out _, out var key) && key == "SSC_Pod_LimbResearch", key);
                    progress[partialGel] = float.MaxValue;
                    Require(SSCConversionUtility.TryQuote(p, selection, out var quote, out key), key);
                    Require(quote.PnaCost == 55 && quote.WorkTicks == 10 * GenDate.TicksPerHour &&
                        quote.RecoveryTicks == 18 * GenDate.TicksPerHour && GelatinizationProcessUtility.IsActive(local));
                    var plan = ReloadConversion(new SSCConversionPlan(p, quote), p);
                    Require(plan.Bind(p) && plan.Quote.PnaCost == 55);
                    local.Severity = .8f;
                    Release(p);
                    conversionLetters.Clear();
                    Require(plan.Advance(true, finishNow: true));
                    plan.Settle(p);
                    var health = p.health.hediffSet.hediffs;
                    Require(!GelatinizationProcessUtility.TryComplete(local) && health.Contains(full));
                    Require(limbs.All(part => health.Count(h => h.Part == part && h.def == (part.def == arm ? gelArm : gelLeg)) == 1));
                    Require(health.Count(h => h.def.defName == "SSC_Exp_Hand" && h.Severity == 1f) == 2);
                    Require(conversionLetters.Single().body.Contains(gelLeg.LabelCap.ToString()));
                });
                progress[partialGel] = float.MaxValue;
                Check("conversion prices only eligible limbs and never finishes a substituted local process", () =>
                {
                    var p = Member(GuestStatus.Prisoner);
                    var full = p.health.AddHediff(SSCDefOf.SSC_FullGelatinizedBody);
                    p.health.AddHediff(gelArm, limbs[0]);
                    var process = p.health.AddHediff(temporary, limbs[1]);
                    var prosthetic = new Hediff_AddedPart { pawn = p, Part = limbs[2],
                        def = new HediffDef { defName = "PodProsthetic", addedPartProps = new AddedBodyPartProps() } };
                    p.health.hediffSet.hediffs.Add(prosthetic);
                    var pod = TestPod();
                    Require(pod.innerContainer.TryAdd(p));
                    var draft = new SSCConversionDraft(pod, p);
                    draft.Change(gelatinize.Project, 0);
                    Require(draft.Matches(pod, p) && draft.Quote.PnaCost == 20, draft.ReasonKey);
                    var quote = draft.Quote;
                    p.health.RemoveHediff(process);
                    var replacement = p.health.AddHediff(temporary, limbs[1]);
                    Require(!draft.Matches(pod, p));
                    // 另一条腿在付款后恢复资格，不能顶替已经失效的原目标。
                    p.health.RemoveHediff(prosthetic);
                    pod.innerContainer.Remove(p);
                    Release(p);
                    Require(SSCConversionUtility.ApplyProjects(p, quote));
                    var health = p.health.hediffSet.hediffs;
                    Require(health.Contains(full) && health.Contains(replacement));
                    Require(health.Single(h => h.def == gelArm).Part == limbs[0] &&
                        health.Single(h => h.def == gelLeg).Part == limbs[3]);
                });
                Check("conversion rejects broken gel results before payment and preserves affected processes after payment", () =>
                {
                    var p = Member(GuestStatus.Prisoner);
                    var local = p.health.AddHediff(temporary, limbs[0]);
                    p.health.AddHediff(HediffDefOf.MissingBodyPart, limbs[1]);
                    var selection = new[] { gelatinize };
                    Require(SSCConversionUtility.TryQuote(p, selection, out var quote, out var key), key);
                    Require(quote.PnaCost == 30 && quote.Items.Single().Targets.All(t => t.Part != limbs[1]));
                    Release(p);
                    try
                    {
                        gelArm.hediffClass = typeof(Hediff);
                        Require(!SSCConversionUtility.TryQuote(p, selection, out _, out key) && key == "SSC_Conversion_Invalid");
                        Require(SSCConversionUtility.ApplyProjects(p, quote) && GelatinizationProcessUtility.IsActive(local));
                        Require(p.health.hediffSet.hediffs.Count(h => h.def == gelLeg) == 2 &&
                            !p.health.hediffSet.PartIsMissing(limbs[0]));
                    }
                    finally { gelArm.hediffClass = typeof(Hediff_GelatinizedArm); }
                    Require(SSCConversionUtility.TryQuote(p, selection, out var remaining, out key) && remaining.PnaCost == 10);
                    Require(SSCConversionUtility.ApplyProjects(p, remaining));
                    Require(p.health.hediffSet.PartIsMissing(limbs[1]));
                    Require(!SSCConversionUtility.TryQuote(p, selection, out _, out key) && key == "SSC_Pod_NoLimbs");
                    Require(SSCConversionUtility.TryQuote(p, new[] { Select("Extremities") }, out var hands, out key) &&
                        SSCConversionUtility.ApplyProjects(p, hands));
                });
                Check("conversion starts only the eligible organ and completes the original record in place", () =>
                {
                    var p = Member(GuestStatus.Prisoner);
                    p.gender = Gender.Female;
                    AttachToggleTraining(p).pawnIdentity = PawnIdentity.Slave;
                    if (DefDatabase<HediffDef>.GetNamedSilentFail(SSCUterusDevelopmentUtility.DefName) == null)
                        AddGelDef(new HediffDef { defName = SSCUterusDevelopmentUtility.DefName,
                            hediffClass = typeof(Hediff_SSCUterusDevelopment), maxSeverity = 1 });
                    SupplyOrgan(p, rjw.GenitalFamily.Vagina, 1);
                    var uterus = Start(p, .4f);
                    AccessTools.Field(typeof(Hediff_SSCUterusDevelopment), "offspringImprintEnabled").SetValue(uterus, true);
                    var pregnancy = p.health.AddHediff(HediffDefOf.PregnantHuman);
                    if (DefDatabase<HediffDef>.GetNamedSilentFail(SSCStomachDevelopmentUtility.DefName) == null)
                        AddGelDef(new HediffDef { defName = SSCStomachDevelopmentUtility.DefName,
                            hediffClass = typeof(Hediff_SSCStomachDevelopment), maxSeverity = 1 });
                    var selection = new[] { Select("Organs") };
                    Require(!SSCConversionUtility.TryQuote(p, selection, out _, out var key) && key == "SSC_Pod_OrganResearch");
                    progress[SSCDefOf.SSC_RES_UterusDevelopment] = float.MaxValue;
                    Require(SSCConversionUtility.TryQuote(p, selection, out var quote, out key), key);
                    Require(quote.Items.Single().Targets.Count == 1 && SSCStomachDevelopmentUtility.Find(p) == null);
                    Release(p);
                    Require(SSCConversionUtility.ApplyProjects(p, quote));
                    var record = SSCStomachDevelopmentUtility.Find(p);
                    Require(record.IsComplete && !SSCConversionUtility.TryQuote(p, selection, out _, out _));
                    Near(.4f, uterus.Severity);
                    p.health.RemoveHediff(pregnancy);
                    Require(SSCConversionUtility.TryQuote(p, selection, out quote, out key), key);
                    Require(SSCConversionUtility.ApplyProjects(p, quote) && uterus.IsComplete &&
                        SSCUterusDevelopmentUtility.Find(p) == uterus && uterus.OffspringImprintEnabled && !uterus.FertilityEnabled);
                });

                Check("conversion rejects an organ swapped during development creation and still completes its neighbors", () =>
                {
                    var p = Member(GuestStatus.Prisoner);
                    var original = SupplyOrgan(p, rjw.GenitalFamily.Breasts, 1);
                    Require(SSCConversionUtility.TryQuote(p, new[] { Select("Upper") }, out var paid, out var key), key);
                    Release(p);
                    var exp = DefDatabase<HediffDef>.GetNamed("SSC_Exp_Breast");
                    var originalClass = exp.hediffClass;
                    var originalComps = exp.comps;
                    Hediff replacement = null;
                    var results = new List<SSCConversionResult>();
                    try
                    {
                        // 宿主的简化经验 Def 默认没有组件。按正式定义启用组件，在新记录入表前替换同部位器官。
                        exp.hediffClass = typeof(HediffWithComps);
                        exp.comps = new() { new HediffCompProperties { compClass = typeof(PodHediffCallback) } };
                        PodHediffCallback.OnMake = _ =>
                        {
                            p.health.hediffSet.hediffs.Remove(original);
                            replacement = SupplyOrgan(p, rjw.GenitalFamily.Breasts, 1);
                        };
                        Require(SSCConversionUtility.ApplyProjects(p, paid, results));
                    }
                    finally
                    {
                        PodHediffCallback.OnMake = null;
                        exp.hediffClass = originalClass;
                        exp.comps = originalComps;
                    }
                    Require(replacement != null && replacement.Part == original.Part && p.health.hediffSet.hediffs.Contains(replacement));
                    Require(results.Single(r => r.Target.DefName == exp.defName).SkipReason == "SSC_Pod_LetterChanged");
                    Require(p.health.hediffSet.hediffs.All(h => h.def != exp));
                    Require(p.health.hediffSet.hediffs.Any(h => h.def.defName == "SSC_Exp_Oral" && h.Severity == 1f));
                });

                Check("conversion rechecks the original process after making the permanent limb", () =>
                {
                    var p = Member(GuestStatus.Prisoner);
                    var local = p.health.AddHediff(temporary, limbs[0]);
                    Require(SSCConversionUtility.TryQuote(p, new[] { gelatinize }, out var quote, out var key), key);
                    Release(p);
                    // 模拟其他模组在永久结果的 PostMake 中替换同一部位的适应过程。
                    // 新过程不能被结束，旁边正常的手臂仍应完成。回调中只记结果，避免原版吞掉断言异常。
                    Hediff replacement = null;
                    bool wasActive = false;
                    var originalComps = gelArm.comps;
                    try
                    {
                        gelArm.comps = new() { new HediffCompProperties { compClass = typeof(PodHediffCallback) } };
                        PodHediffCallback.OnMake = created =>
                        {
                            if (created.Part != limbs[0]) return;
                            wasActive = GelatinizationProcessUtility.IsActive(local);
                            if (wasActive) p.health.RemoveHediff(local);
                            replacement = p.health.AddHediff(temporary, limbs[0]);
                        };
                        Require(SSCConversionUtility.ApplyProjects(p, quote));
                    }
                    finally
                    {
                        PodHediffCallback.OnMake = null;
                        gelArm.comps = originalComps;
                    }
                    Require(wasActive && GelatinizationProcessUtility.IsActive(replacement));
                    Require(p.health.hediffSet.hediffs.Single(h => h.def == gelArm).Part == limbs[1]);
                });
            }
            finally
            {
                mouths.Remove(mouth);
                SSCDefOf.Stomach = originalStomach;
                BodyPartTagDefOf.MovingLimbCore = originalMoving;
                HediffDefOf.MissingBodyPart = originalMissing;
                SSCDefOf.SSC_FullGelatinizationTemporary = originalFullProcess;
                SSCDefOf.SSC_FullGelatinizedBody = originalFullBody;
                human.race.body = originalBody;
                flesh.SetValue(human.race, originalFlesh);
                SSCDefOf.SSC_BodyPartTraining = training;
                SSCDefOf.SSC_RES_UterusDevelopment = organs;
            }

            Check("conversion sleep follows actual containment through blocked release", () =>
            {
                var p = Member(GuestStatus.Prisoner);
                var pod = TestPod();
                var previous = p.RaceProps.alwaysAwake;
                try
                {
                    // 夹具没有完整脑部容量。先给原版 Awake 一个确定的清醒基线，验证真实查询入口。
                    p.RaceProps.alwaysAwake = true;
                    scope.CreateClassProcessor(typeof(SSCConversionPodAwakePatch)).Patch();
                    // 记录刷新发生时的真实归属，防止在指派、尝试弹出或交接完成之前刷新旧表情。
                    var refreshes = new List<bool>();
                    scope.Patch(AccessTools.Method(typeof(PortraitsCache), "SetDirty", new[] { typeof(Pawn) }),
                        prefix: new HarmonyMethod(typeof(Program), nameof(ObserveConversionPortrait)));
                    conversionPortraitObserver = pawn =>
                    {
                        if (pawn == p) refreshes.Add(SSCConversionPodSleepUtility.IsSleeping(pawn));
                    };
                    pod.SelectedPawn = p;
                    Require(p.Awake() && !SSCConversionPodSleepUtility.IsSleeping(p) && refreshes.Count == 0);
                    pod.SelectedPawn = null;
                    Require(pod.innerContainer.TryAdd(p) && p.Suspended && !p.Awake());
                    Require(refreshes is [true]);
                    // 无 GPU 的宿主只放入已取图的归属和设备草稿，验证释放无需下一帧绘制。
                    var image = AccessTools.Field(typeof(Building_SSCConversionPod), "imagePawn");
                    var editor = AccessTools.Field(typeof(Building_SSCConversionPod), "deviceEdit");
                    var settings = new SSCConversionPodDeviceSettings(game);
                    image.SetValue(pod, p);
                    AccessTools.Field(typeof(Building_SSCConversionPod), "deviceSettings").SetValue(pod, settings);
                    AccessTools.Field(typeof(Building_SSCConversionPod), "deviceOwner").SetValue(pod, PodDeviceOwner.Capture(p));
                    var edit = pod.BeginDeviceEdit();
                    long version = pod.OccupancyVersion;
                    blockedConversionPawn = p;
                    Require(!pod.innerContainer.TryDrop(p, default, pod.Map, ThingPlaceMode.Near, out _));
                    Require(!p.Awake() && refreshes is [true]);
                    Require(pod.OccupancyVersion == version && image.GetValue(pod) == p && editor.GetValue(pod) == edit);
                    Require(pod.innerContainer.Remove(p) && p.Awake() && !SSCConversionPodSleepUtility.IsSleeping(p));
                    Require(refreshes is [true, false]);
                    Require(pod.OccupancyVersion != version && image.GetValue(pod) == null && editor.GetValue(pod) == null);
                    edit.Save(false);
                    Require(settings.Revision == 0);
                }
                finally
                {
                    conversionPortraitObserver = null;
                    blockedConversionPawn = null;
                    p.RaceProps.alwaysAwake = previous;
                }
            });

            Check("conversion sleep patches install without FA and reach the vanilla icon without a job", () =>
            {
                // 常规宿主不加载 FA。可选补丁必须能主动跳过，图标仍由原版 DrawIcons 处理。
                scope.CreateClassProcessor(typeof(SSCConversionPodSleepFace)).Patch();
                scope.CreateClassProcessor(typeof(SSCConversionPodSleepIconPatch)).Patch();
                var draw = AccessTools.Method(typeof(ColonistBarColonistDrawer), "DrawIcons");
                var code = PatchProcessor.GetCurrentInstructions(draw);
                var sleep = AccessTools.Method(typeof(SSCConversionPodSleepUtility), nameof(SSCConversionPodSleepUtility.IsSleeping));
                int call = code.FindIndex(i => i.Calls(sleep));
                Require(call > 1 && code[call - 1].opcode == OpCodes.Ldarg_2);
                Require(code.Take(call - 1).Any(i => i.operand is Label jump && code[call - 1].labels.Contains(jump)),
                    "The no-job path must enter the pod check.");
                Require(code[call + 1].opcode == OpCodes.Brtrue && Equals(code[call - 2].operand, code[call + 1].operand));
                int target = code.FindIndex(i => i.labels.Contains((Label)code[call + 1].operand));
                Require(target > call && code[target + 1].LoadsField(AccessTools.Field(typeof(ColonistBarColonistDrawer), "Icon_Sleeping")));
            });

            Check("conversion framing anchors the body across attachments, camera zoom and race scale", ConversionBodyFraming);
            Check("conversion pod devices inherit independently and preserve manual corrections through Scribe", () =>
            {
                var race = Bare<ThingDef>(); // 隔离宿主没有加载着色器，只需要两个稳定的定义名。
                race.defName = "TestRace";
                var a = new PodDeviceOwner(1, race, new BodyTypeDef { defName = "Female" });
                var b = a with { Id = 2 };
                var other = a with { Id = 3, Body = new BodyTypeDef { defName = "Thin" } };
                var prefs = new SSCConversionPodDeviceSettings(game);
                var auto = PodDeviceLayout.Auto;
                // A 单独隐藏并缩小眼罩。B 修改同类默认值时 A 的遮片仍跟随，眼罩保留原修正。
                var visor = new PodDeviceAdjustment(20, -62, true);
                prefs.Save(a, auto with { Visor = visor }, false);
                var shared = new PodDeviceLayout(new(240, 48, false), new(182, -80, true));
                prefs.Save(b, shared, true);
                Require(prefs.Resolve(a) == new PodDeviceLayout(visor, shared.Cover));
                Require(prefs.Resolve(other) == auto);

                string path = Path.Combine(saveDirectory, "pod-devices-" + ++nextId + ".xml");
                Scribe.saver.InitSaving(path, "Devices");
                prefs.ExposeData();
                Scribe.saver.FinalizeSaving();
                var loaded = new SSCConversionPodDeviceSettings(game);
                Scribe.loader.InitLoading(path);
                loaded.ExposeData();
                Scribe.loader.FinalizeLoading();
                Require(loaded.Resolve(a) == new PodDeviceLayout(visor, shared.Cover));
                Require(loaded.Resolve(b) == shared && loaded.Resolve(other) == auto);
                // 个人重置可覆盖已有的同类设置。再次设为同类默认时，撤掉自己的独立修正。
                loaded.Save(a, auto, false);
                Require(loaded.Resolve(a) == auto && loaded.Resolve(b) == shared);
                loaded.Save(a, shared, true);
                loaded.Save(b, auto, true);
                Require(loaded.Resolve(a) == auto && loaded.Resolve(b) == auto);
            });
            Check("conversion devices follow local widths and only lift a cover at the lower edge", () =>
            {
                // 同一张轮廓在不同网格上使用。眼线处收窄，单行离群像素不应放大装置。
                var pixels = new UnityEngine.Color32[100 * 100];
                for (int y = 20; y < 80; y++)
                {
                    int half = y < 40 ? 17 : 12;
                    for (int x = 50 - half; x < 50 + half; x++) pixels[y * 100 + x].a = 255;
                }
                pixels[50 * 100 + 86].a = 255;
                pixels[50].a = 255;
                var contour = new Building_SSCConversionPod.DeviceContour(pixels, 100, 100);
                float z = 0f, width = .3f;
                Require(contour.TryFit(true, 1, 1, -.5f, ref z, ref width));
                float normal = width;
                Require(normal >= .24f && normal < .27f);
                Require(contour.TryFit(true, .8f, 1, -.5f, ref z, ref width));
                Near(.8f * normal, width);
                Near(0, z);
                z = -.29f;
                Require(contour.TryFit(false, 1, 1, -.5f, ref z, ref width));
                Require(width > .17f && width < .20f && z > -.29f && z - width * .246f > -.30f);
                z = -.12f;
                Require(contour.TryFit(false, 1, 1, -.5f, ref z, ref width));
                Near(-.12f, z);
                float saved = width;
                Require(!new Building_SSCConversionPod.DeviceContour(default, 0, 0)
                    .TryFit(false, 1, 1, -.5f, ref z, ref width));
                Near(saved, width);
                Near(-.12f, z);
            });
            Check("conversion occupant floats within the glass on an unscaled, pause-aware clock", () =>
            {
                var clock = new Building_SSCConversionPod.OccupantClock();
                double first = clock.Advance(1, .25f, false);
                Require(first == .25 && clock.Advance(1, .25f, false) == first);
                Require(clock.Advance(2, 3f, true) == first);
                Require(clock.Advance(3, .25f, false) == .5);
                // 移回镜头只推进当前帧，不能按跳过的帧数追赶。
                Require(clock.Advance(603, .25f, false) == .75);

                var fit = Matrix4x4.identity;
                var a = new Building_SSCConversionPod.OccupantMotion(1, fit);
                var b = new Building_SSCConversionPod.OccupantMotion(2, fit);
                Require(a.Period is >= 4f and <= 6f && b.Period is >= 4f and <= 6f && a.Period != b.Period);
                var initial = a.TextureST(first);
                Require(initial.x == 1f && initial.y == 1f && initial.z == 0f);
                Near(initial.w, a.TextureST(first + a.Period).w);
                Near(-initial.w, a.TextureST(first + a.Period * .5).w);
                // 相隔四分之一周期的正弦、余弦分量能还原实际振幅，无需假定随机初相。
                float quarter = a.TextureST(first + a.Period * .25).w;
                Near(3f, MathF.Sqrt(initial.w * initial.w + quarter * quarter) * 256f);
                // 相机偏移后，装置中心与上下边沿仍跟随人物同一采样点。装置占纹理中央 7/8。
                var guide = new Building_SSCConversionPod.DeviceGuide(new Vector3(.1f, 0, -.35f),
                    new UnityEngine.Vector2(.25f, .16f), new Vector3(-.16f, 0, 0), .75f);
                var marker = guide.TextureST(initial.w);
                Near(.5f, (.5f + .26f * .375f) * marker.x + marker.z);
                Near(.9375f, (.5f - .27f * .375f - initial.w) * marker.y + marker.w);
                Near(.0625f, (.5f - .43f * .375f - initial.w) * marker.y + marker.w);
                // 缺少定位点时，画布上给定的位置和大小须在不同取景下保持一致。
                // 调整高度按画布像素换算，与装置缩放和浮动互不相乘。
                var shifted = Matrix4x4.Translate(new Vector3(.08f, 0f, -.03f));
                shifted.m00 = shifted.m22 = 1.5f;
                var fallback = Building_SSCConversionPod.DeviceGuide.FromCanvas(shifted, 176, 18, 15);
                var adjusted = fallback.Adjusted(new PodDeviceAdjustment(250, 67, false), shifted.m22 * 256);
                Near(128, 128 + ((adjusted.Center.x - .5f) * shifted.m00 + shifted.m03) * 256);
                Near(109, 128 - ((adjusted.Center.y - .5f) * shifted.m22 + shifted.m23) * 256);
                Near(45, adjusted.Size.x * shifted.m00 * 256);
                fit.m22 = 1.5f;
                var zoomed = new Building_SSCConversionPod.OccupantMotion(1, fit);
                Near(initial.w, zoomed.TextureST(first).w * fit.m22);

                // 玻璃下沿距画布中心 82 像素。取图仅多出 1 像素时缩小振幅，再上移 2 像素则停用。
                fit.m22 = 166f / 256f;
                var tight = new Building_SSCConversionPod.OccupantMotion(1, fit);
                Require(tight.AmplitudeUV > 0f && tight.AmplitudeUV * 166f < 1f);
                fit.m23 = 2f / 256f;
                Near(0f, new Building_SSCConversionPod.OccupantMotion(1, fit).AmplitudeUV);
                // 取图中心下移到 Y=136，相同的安全余量改由玻璃上沿限制。
                fit.m23 = -8f / 256f;
                Near(tight.AmplitudeUV, new Building_SSCConversionPod.OccupantMotion(1, fit).AmplitudeUV);
            });
            Check("conversion occupant fits the visible bounds only as a fallback", () =>
            {
                // 512 取图与旧版 256 画布覆盖相同视野。用半开区间指定边界，两个孤立点代表附属物。
                const int size = 512;
                static int Alpha(int x, int y) => (y * size + x) * 4 + 3;
                var rgba = new byte[size * size * 4];
                rgba[0] = 255;
                Require(!Building_SSCConversionPod.TryFitOccupant(rgba, out _));
                rgba[Alpha(80, 40)] = 255;
                rgba[Alpha(400 - 1, 200 - 1)] = 255;
                Require(Building_SSCConversionPod.TryFitOccupant(rgba, out var fit));
                // 将边界从 plane10 局部坐标投影回舱体画布，宽度封顶为 78，中心在 (128,127)。
                var corner = fit.MultiplyPoint3x4(new UnityEngine.Vector3(40f / 256 - .5f, 0f, .5f - 20f / 256));
                Near(89f, 128f + corner.x * 256);
                Near(107.5f, 128f - corner.z * 256);
                Near(fit.m00, fit.m22);
                rgba[Alpha(400 - 1, 200 - 1)] = 0;
                rgba[Alpha(160 - 1, 440 - 1)] = 255;
                Require(Building_SSCConversionPod.TryFitOccupant(rgba, out fit));
                Near(124f, fit.m22 * 200);
                rgba[Alpha(160 - 1, 440 - 1)] = 0;
                rgba[Alpha(160 - 1, 120 - 1)] = 255;
                Require(Building_SSCConversionPod.TryFitOccupant(rgba, out fit));
                Near(.8f / .75f, fit.m22);
                Near(.0005f, fit.m13);

                // 右侧多出尾尖时保持人物原点。左侧的反向附属物只有越过玻璃才允许推动人物。
                Array.Clear(rgba);
                rgba[Alpha(222, 170)] = rgba[Alpha(320, 300)] = 255;
                Require(Building_SSCConversionPod.TryFitOccupant(rgba, out fit));
                Near(0f, fit.m03);
                Require(Building_SSCConversionPod.TryFitOccupant(rgba, out fit, .025f));
                Near(-.01f, fit.m03);
                // 模组将相机和身体同向移动等量时，像素回退仍应保持原点。
                Require(Building_SSCConversionPod.TryFitOccupant(rgba, out fit, .025f, .75f, .025f));
                Near(0f, fit.m03);
                Require(Building_SSCConversionPod.TryFitOccupant(rgba, out fit, float.NaN));
                Near(128f, 128f + fit.m03 * 256 + fit.m00 * ((222 + 321) * .25f - 128f));
                rgba[Alpha(176, 249)] = 255;
                Require(Building_SSCConversionPod.TryFitOccupant(rgba, out fit));
                Near(89f, 128f + (fit.m03 + fit.m00 * (176f / size - .5f)) * 256f);
            });

            Check("conversion draft replaces a tier, removes a project and cannot follow another occupant or personality", () =>
            {
                var p = Member(GuestStatus.Prisoner);
                var need = GelUseNeed(p);
                need.SetCorruption(.35f);
                p.guest.will = 4f;
                // 直接登记测试地图与所有权，绕开图形和电网初始化。用真实的 Building_Enterable 容器
                // 区分“等待入舱”和“已经休眠”，无电无料也必须允许试选。
                var pod = TestPod();
                pod.SelectedPawn = p;
                Require(!pod.IsResting(p));
                pod.SelectedPawn = null;
                Require(pod.innerContainer.TryAdd(p), "The container must accept the test occupant.");
                Require(p.Suspended, "A held occupant must be suspended.");
                Require(pod.IsResting(p), "An occupied idle player pod must allow a preview.");
                var draft = new SSCConversionDraft(pod, p);
                draft.Change(will.Project, 0);
                draft.Change(induction.Project, 1);
                draft.Change(induction.Project, 3);
                Require(draft.Count == 2 && draft.Tier(will.Project) == 0 && draft.Quote.PnaCost == 20);
                draft.Change(will.Project, null);
                Require(draft.Count == 1 && draft.Quote.Items.Single().After == 1f &&
                        draft.Quote.PnaCost == 15 && draft.Quote.WorkTicks == 6 * GenDate.TicksPerHour);
                Near(.35f, need.CurLevel);
                Require(p.guest.will == 4f);

                // 两次容器变更之间不查询草稿，模拟同一回调内离舱后立即返回。原报价仍不能扣款。
                Require(draft.Matches(pod, p));
                Require(pod.innerContainer.Remove(p) && pod.innerContainer.TryAdd(p));
                Require(!draft.IsCurrent && !draft.Matches(pod, p) && pod.TryStartConversion(p, draft) == "SSC_Pod_Changed");
                draft.Change(will.Project, 0);
                Require(draft.Quote == null && !pod.Working);
                draft = new SSCConversionDraft(pod, p);
                draft.Change(induction.Project, 3);
                Require(draft.Matches(pod, p));

                var other = Member(GuestStatus.Prisoner);
                other.guest.will = 4f;
                Require(pod.innerContainer.Remove(p) && pod.innerContainer.TryAdd(other));
                draft.Change(will.Project, 0);
                Require(!draft.IsCurrent && draft.Quote == null && draft.Tier(will.Project) == null);
                var next = new SSCConversionDraft(pod, other);
                Require(next.IsCurrent && next.Count == 0);
                Require(SSCPersonalityRuntimeUtility.TryBeginMutation(other, out var mutation));
                mutation.Dispose();
                next.Change(will.Project, 0);
                Require(!next.IsCurrent && next.Quote == null && next.Count == 0);
            });

            Check("conversion rejects a full treatment if the subject becomes a master", () =>
            {
                var p = Member(GuestStatus.Prisoner);
                var training = AttachToggleTraining(p);
                var need = GelUseNeed(p);
                p.guest.Recruitable = false;
                p.guest.will = 3f;
                p.guest.resistance = 8f;
                var all = new[] { Select("Corruption", 4), will, resistance, loyalty };
                Require(SSCConversionUtility.TryQuote(p, all, out var quote, out _));
                Require(quote.PnaCost == 40 && quote.WorkTicks == 18 * GenDate.TicksPerHour &&
                    quote.RecoveryTicks == 30 * GenDate.TicksPerHour && quote.Aftereffect == SSCConversionAftereffect.Severe);
                training.pawnIdentity = PawnIdentity.Master;
                Release(p);
                Require(!SSCConversionUtility.ApplyProjects(p, quote) && !p.guest.Recruitable);
                Require(p.guest.will == 3f && p.guest.resistance == 8f && need.CurLevel == 0f);
            });

            Check("conversion reads hidden resistance and breaks prisoner loyalty without changing will or recruiting", () =>
            {
                var p = Member(GuestStatus.Prisoner);
                p.guest.Recruitable = false;
                p.guest.resistance = 20f;
                p.guest.will = 4f;
                Require(SSCConversionUtility.TryQuote(p, new[] { resistance, loyalty }, out var quote, out _));
                Require(quote.PnaCost == 15 && quote.WorkTicks == 10 * GenDate.TicksPerHour &&
                    quote.RecoveryTicks == 18 * GenDate.TicksPerHour && quote.Aftereffect == SSCConversionAftereffect.Moderate);
                Require(!p.guest.Recruitable && p.guest.resistance == 20f);
                Release(p);
                Require(SSCConversionUtility.ApplyProjects(p, quote));
                Require(p.IsPrisonerOfColony && p.guest.Recruitable && p.guest.will == 4f && p.guest.resistance == 0f);
            });

            Check("conversion removes slave loyalty independently and accepts both initialized slave values", () =>
            {
                var p = Member(GuestStatus.Slave);
                p.guest.Recruitable = false;
                p.guest.will = 2.5f;
                p.guest.resistance = 8f;
                Require(SSCConversionUtility.TryQuote(p, new[] { loyalty }, out var quote, out _));
                Release(p);
                Require(SSCConversionUtility.ApplyProjects(p, quote));
                Require(p.IsSlaveOfColony && p.guest.Recruitable && p.guest.will == 2.5f && p.guest.resistance == 8f);
                Require(SSCConversionUtility.TryQuote(p, new[] { will, resistance }, out var clear, out _));
                Require(SSCConversionUtility.ApplyProjects(p, clear));
                Require(p.guest.will == 0 && p.guest.resistance == 0 && p.IsSlaveOfColony);
            });

            Check("conversion skips only the changed project after payment and leaves unset colonist values alone", () =>
            {
                var p = Member(GuestStatus.Guest);
                Require(p.IsColonist && !SSCConversionUtility.TryQuote(p, new[] { will }, out _, out _));
                Require(p.guest.will == -1f && p.guest.resistance == -1f);
                p.guest.will = 9f;
                p.guest.resistance = 5f;
                Require(SSCConversionUtility.TryQuote(p, new[] { will, resistance }, out var quote, out _));
                Release(p);
                // 抵抗与付款时的值不同，只跳过这一项。
                p.guest.resistance = 3f;
                Require(SSCConversionUtility.ApplyProjects(p, quote));
                Require(p.guest.will == 0 && p.guest.resistance == 3f);
            });

            Check("conversion reload cannot reauthorize an invalidated tracker with identical values", () =>
            {
                var p = Member(GuestStatus.Prisoner);
                var original = GelUseNeed(p);
                p.guest.will = 4f;
                Require(SSCConversionUtility.TryQuote(p, new[] { will, induction }, out var quote, out _));
                var plan = new SSCConversionPlan(p, quote);

                // 身体、人格、恶堕率数值均未变，只有需求实例被外部系统替换。
                // 读档后重新建立运行期引用也不能允许旧项目写到新的需求上。
                Require(p.needs.AllNeeds.Remove(original));
                var replacement = GelUseNeed(p);
                Require(!ReferenceEquals(original, replacement));
                plan = ReloadConversion(plan, p);
                Require(plan.Bind(p) && plan.Quote.PnaCost == 15 && plan.RemainingTicks == 25000);
                Require(plan.Advance(powered: true, finishNow: true));
                Release(p);
                plan.Settle(p);
                Near(0f, replacement.CurLevel);
                Near(1f, SSCCorruptionGelEffectUtility.Find(p).Severity);
                Require(p.guest.will == 0f);
            });

            Check("conversion bubbles vary from four to seven, stay inside glass and skip births during outages", () =>
            {
                var pod = TestPod();
                pod.thingIDNumber = 1;
                int start = Find.TickManager.TicksGame;
                AccessTools.Field(typeof(Building_SSCConversionPod), "startTick").SetValue(pod, start);
                var power = AccessTools.Method(typeof(Building_SSCConversionPod), "UpdateRunningGlow")
                    .CreateDelegate<Action<bool, bool>>(pod);
                var frames = new Building_SSCConversionPod.BubbleFrame[Building_SSCConversionPod.BubbleCapacity];
                var replay = new Building_SSCConversionPod.BubbleFrame[frames.Length];
                try
                {
                    power(true, true);
                    Require(pod.SampleBubbles(start, frames) == 0);
                    // 固定舱编号，使轨迹可复现。跳过启动期，验证数量能到达区间两端。
                    int cut = start + 1024;
                    int min = int.MaxValue, max = 0;
                    bool left = false, middle = false, right = false;
                    // 在同一时间段等距取样，断电与恢复的临界帧在下方单独核对。
                    for (int time = start + 128; time < cut; time += 8)
                    {
                        int visible = pod.SampleBubbles(time, frames);
                        min = Math.Min(min, visible);
                        max = Math.Max(max, visible);
                        foreach (var bubble in frames.AsSpan(0, visible))
                        {
                            Require(bubble.Y is > 79f and < 191f);
                            Require(bubble.Alpha is > 0f and <= 1f && bubble.Diameter is >= 14f and <= 18f);
                            // 弧壁上窄下窄，按气泡平面的上下边分别核对，中心在舱内仍可能露出一角。
                            float radius = bubble.Diameter * .5f;
                            var top = Building_SSCConversionPod.GlassEdgesAt(bubble.Y - radius);
                            var bottom = Building_SSCConversionPod.GlassEdgesAt(bubble.Y + radius);
                            Require(bubble.X - radius > Math.Max(top.Left, bottom.Left) &&
                                bubble.X + radius < Math.Min(top.Right, bottom.Right));
                            // 在舱底就能从中段出泡，不能仅靠沿壁上浮时的摆动掠过中间。
                            if (bubble.Y < 180f) continue;
                            left |= bubble.X < 104f;
                            middle |= Math.Abs(bubble.X - 128f) < 8f;
                            right |= bubble.X > 152f;
                        }
                    }
                    Require(min == 4 && max == 7);
                    Require(left && middle && right);
                    int count = pod.SampleBubbles(cut, frames);
                    // 暂停或移回镜头，同一时刻的轨迹完全一致，不依赖中间画了多少帧。
                    pod.SampleBubbles(cut + 1, replay);
                    Require(pod.SampleBubbles(cut, replay) == count &&
                        frames.AsSpan(0, count).SequenceEqual(replay.AsSpan(0, count)));

                    // 短暂反复断电，复电瞬间仍只有原来在上浮的气泡，不补发断电期间的气泡。
                    foreach (int time in new[] { cut, cut + 26 })
                    {
                        SetPartnerTick(time);
                        power(false, false);
                        SetPartnerTick(time + 24);
                        count = pod.SampleBubbles(time + 24, frames);
                        Require(count > 0);
                        // 断电前的气泡此时已离开舱底。只比较复电前后两帧会漏掉停电期间持续出泡。
                        foreach (var bubble in frames.AsSpan(0, count)) Require(bubble.Y < 180f);
                        power(true, false);
                        Require(pod.SampleBubbles(time + 24, replay) == count &&
                            frames.AsSpan(0, count).SequenceEqual(replay.AsSpan(0, count)));
                    }
                    SetPartnerTick(cut + 52);
                    power(false, false);
                    SetPartnerTick(cut + 82);
                    power(true, false);
                    Require(pod.SampleBubbles(cut + 82, frames) == 0);
                    Require(pod.SampleBubbles(cut + 128, frames) > 0);
                }
                finally { SetPartnerTick(start); }
            });

            Check("conversion pays once, pauses on an empty tank without power, reloads and releases only valid projects", () =>
            {
                conversionLetters.Clear();
                var p = Member(GuestStatus.Prisoner);
                p.guest.will = 8f;
                p.guest.Recruitable = false;
                var pod = TestPod();
                var grid = new PowerNet(Array.Empty<CompPower>()) { hasPowerSource = true };
                var props = new CompProperties_Power { idlePowerDraw = 0f };
                AccessTools.Field(typeof(CompProperties_Power), "basePowerConsumption").SetValue(props, 1500f);
                var trader = new CompPowerTrader { parent = pod, props = props, transNet = grid };
                var source = new CompPowerTrader { PowerOutput = 100 };
                var on = AccessTools.Field(typeof(CompPowerTrader), "powerOnInt");
                on.SetValue(source, true);
                on.SetValue(trader, true);
                grid.transmitters.Add(source);
                grid.powerComps.AddRange(new[] { source, trader });
                // 使用舱体实际容量，原版补料封顶与开工检查应读取同一份配置。
                xml.Load(Path.Combine(repo, "1.7/Defs/ThingsDefs/SSC_ConversionPod.xml"));
                var capacity = xml.SelectSingleNode("/Defs/ThingDef/comps/li[@Class='CompProperties_Refuelable']/fuelCapacity");
                var fuel = new CompRefuelable { parent = pod, props = new CompProperties_Refuelable
                    { fuelCapacity = XmlConvert.ToSingle(capacity.InnerText), factorByDifficulty = false } };
                AccessTools.Field(typeof(ThingWithComps), "comps").SetValue(pod, new List<ThingComp> { trader, fuel });
                Require(pod.innerContainer.TryAdd(p));
                var draft = new SSCConversionDraft(pod, p);
                draft.Change(will.Project, 0);
                draft.Change(loyalty.Project, 0);
                Require(pod.TryStartConversion(p, draft) == "SSC_Pod_NoPower");
                source.PowerOutput = 1500;
                Require(pod.TryStartConversion(p, draft) == "SSC_Pod_NotEnough");
                fuel.Refuel(210f);
                Require(pod.PnaCapacity == 200f && fuel.TargetFuelLevel == 200f && fuel.Fuel == 200f);
                fuel.ConsumeFuel(185f);
                p.guest.will = 7f;
                Require(pod.TryStartConversion(p, draft) == "SSC_Pod_Changed" && fuel.Fuel == 15f);
                p.guest.will = 8f;
                int start = Find.TickManager.TicksGame;
                Near(0f, pod.RunningGlowBrightnessAt(start));
                Require(pod.TryStartConversion(p, draft) == null);
                Require(pod.Working && fuel.Fuel == 0 && trader.PowerOutput == -1500);
                Near(0f, pod.RunningGlowBrightnessAt(start));
                Near(.5f, pod.RunningGlowBrightnessAt(start + 10));
                Near(1f, pod.RunningGlowBrightnessAt(start + 20));
                Require(SSCConversionPodSleepUtility.IsSleeping(p) && !pod.IsResting(p));
                Require(pod.TryStartConversion(p, draft) != null);
                var field = AccessTools.Field(typeof(Building_SSCConversionPod), "plan");
                var plan = (SSCConversionPlan)field.GetValue(pod);
                var tick = AccessTools.Method(typeof(Building_SSCConversionPod), "TickConversion").CreateDelegate<Action>(pod);
                try
                {
                    SetPartnerTick(start + 20);
                    tick();
                    on.SetValue(trader, false);
                    tick();
                    Near(1f, pod.RunningGlowBrightnessAt(start + 20));
                    Near(.5f, pod.RunningGlowBrightnessAt(start + 35));
                    Near(0f, pod.RunningGlowBrightnessAt(start + 50));

                    // 断电过半即复电，计时继续，亮度从半亮衔接，重复通电 tick 不重启渐变。
                    SetPartnerTick(start + 35);
                    on.SetValue(trader, true);
                    tick();
                    Near(.5f, pod.RunningGlowBrightnessAt(start + 35));
                    SetPartnerTick(start + 45);
                    tick();
                    Near(.75f, pod.RunningGlowBrightnessAt(start + 45));
                    Near(1f, pod.RunningGlowBrightnessAt(start + 55));
                    on.SetValue(trader, false);
                    tick();
                    Near(.75f, pod.RunningGlowBrightnessAt(start + 45));
                    Near(0f, pod.RunningGlowBrightnessAt(start + 75));
                }
                finally { SetPartnerTick(start); }
                int remaining = plan.Quote.WorkTicks - 3; // 断电的两次回调不计入工时。
                Require(plan.RemainingTicks == remaining && SSCConversionPodSleepUtility.IsSleeping(p));
                var loaded = ReloadConversion(plan, p);
                Require(loaded.Subject == p && loaded.RemainingTicks == remaining);
                field.SetValue(pod, loaded);
                AccessTools.Field(typeof(Building_SSCConversionPod), "glowTarget").SetValue(pod, null);
                trader.PowerOutput = 0f; // 读档后接线组件重设了空闲功耗。
                Near(0f, pod.RunningGlowBrightnessAt(start));
                tick();
                Require(loaded.Quote.PnaCost == 15 && loaded.RemainingTicks == remaining && trader.PowerOutput == -1500);
                on.SetValue(trader, true);
                tick();
                Near(0f, pod.RunningGlowBrightnessAt(start));
                Near(1f, pod.RunningGlowBrightnessAt(start + 20));
                // 其他来源已解除死忠。剩余工时、消耗和另一项的效果不变。
                p.guest.Recruitable = true;
                for (int i = loaded.RemainingTicks - 1; i > 0; i--) tick();
                Require(p.Suspended && p.guest.will == 8f && loaded.RemainingTicks == 1);
                // 完成时舱门受阻，存读档后只重试释放。此时未写入、无功耗且不再需要供电。
                blockedConversionPawn = p;
                try { tick(); }
                finally { blockedConversionPawn = null; }
                Require(loaded.Phase == SSCConversionPhase.Completed && trader.PowerOutput == 0f &&
                    p.Suspended && p.guest.will == 8f && SSCCorruptionGelEffectUtility.Find(p) == null);
                Near(0f, pod.RunningGlowBrightnessAt(start + 20));
                Require(HediffComp_SSCConversionRecovery.Find(p) == null);
                loaded = ReloadConversion(loaded, p);
                field.SetValue(pod, loaded);
                on.SetValue(trader, false);
                tick();
                Require(loaded.WaitingForSpace && loaded.RemainingTicks == 0 && p.Suspended && pod.Working);
                Require(conversionLetters.Count == 0);
                var retry = AccessTools.Method(typeof(Building_SSCConversionPod), "ReleasePlan")
                    .CreateDelegate<Action<SSCConversionPlan>>(pod);
                retry(loaded);
                Require(p.Spawned && !p.Suspended && !pod.Working && field.GetValue(pod) == null);
                Require(p.guest.will == 0 && trader.PowerOutput == 0f && fuel.Fuel == 0);
                var effect = SSCCorruptionGelEffectUtility.Find(p);
                Near(1f, effect.Severity);
                // 死忠清除已失效，仍按原付费两项恢复。重复结算不得重置剩余时间。
                var recovery = HediffComp_SSCConversionRecovery.Find(p);
                Require(recovery.ticksToDisappear == 18 * GenDate.TicksPerHour && recovery.parent.CurStageIndex == 1);
                recovery.parent.PostTick();
                effect.Severity = .5f;
                retry(loaded);
                loaded.Settle(p);
                Near(.5f, effect.Severity);
                Require(recovery.ticksToDisappear == 44999 && p.health.hediffSet.hediffs.Count(h => h.def == recoveryDef) == 1);
                var letter = conversionLetters.Single();
                Require(letter.def == complete && letter.target == p && letter.title.Contains(p.LabelShort));
                Require(letter.body.Contains("8.0 → 0.0") && letter.body.Contains("SSC_Conversion_NoLoyalty".Translate())
                    && letter.body.Contains("100%") && letter.body.Contains("18 h") && letter.body.Contains("15"), letter.body);
            });

            // 出舱分支直接从已提交的计划开始。完整扣料、断电和自然计时由上面的用例验证。
            SSCConversionPlan WillPlan(out Pawn pawn, float initialWill = 4f)
            {
                pawn = Member(GuestStatus.Prisoner);
                pawn.guest.will = initialWill;
                Require(SSCConversionUtility.TryQuote(pawn, new[] { will }, out var quote, out _));
                return new SSCConversionPlan(pawn, quote);
            }

            Building_SSCConversionPod UnpoweredPod(SSCConversionPlan plan)
            {
                var pod = TestPod();
                Require(pod.innerContainer.TryAdd(plan.Subject));
                var power = new CompPowerTrader { parent = pod, props = new CompProperties_Power { idlePowerDraw = 0 } };
                AccessTools.Field(typeof(ThingWithComps), "comps").SetValue(pod, new List<ThingComp> { power });
                AccessTools.Field(typeof(Building_SSCConversionPod), "plan").SetValue(pod, plan);
                return pod;
            }

            Check("conversion debug finish only completes the original paid plan and uses normal release while unpowered", () =>
            {
                conversionLetters.Clear();
                var plan = WillPlan(out var p);
                var pod = UnpoweredPod(plan);
                var prefs = (PrefsData)AccessTools.Field(typeof(Prefs), "data").GetValue(null);
                var index = AccessTools.Field(typeof(Game), "currentMapIndex");
                object oldIndex = index.GetValue(game);
                bool dev = prefs.devMode;
                var settings = SSCMod.settings;
                try
                {
                    index.SetValue(game, (sbyte)0);
                    SSCMod.settings = new SSCSettings { enableDebugGizmos = false };
                    prefs.devMode = true;
                    pod.DebugFinishConversion(plan, p);
                    SSCMod.settings.enableDebugGizmos = true;
                    prefs.devMode = false;
                    pod.DebugFinishConversion(plan, p);
                    prefs.devMode = true;
                    pod.DebugFinishConversion(new SSCConversionPlan(p, plan.Quote), p);
                    Require(plan.Running && plan.Progress == 0f && p.Suspended);
                    Require(conversionLetters.Count == 0);
                    pod.DebugFinishConversion(plan, p);
                    Require(plan.Phase == SSCConversionPhase.Completed && plan.RemainingTicks == 0 && p.Spawned);
                    Require(p.guest.will == 0 && !pod.HoldsPlan(plan, p));
                    Require(conversionLetters.Single().def == complete && conversionLetters[0].target == p);
                    Near(1f, SSCCorruptionGelEffectUtility.Find(p).Severity);
                    Require(HediffComp_SSCConversionRecovery.Find(p).ticksToDisappear == 12 * GenDate.TicksPerHour);
                    // 出舱后的后遗症只封锁新疗程，不能阻止同一人再次被指派休眠。
                    pod.SelectedPawn = p;
                    Require(pod.CanAcceptPawn(p).Accepted);
                }
                finally
                {
                    index.SetValue(game, oldIndex);
                    prefs.devMode = dev;
                    SSCMod.settings = settings;
                }
            });

            Check("conversion abort at zero progress still hypnotizes, but a revoked plan stays revoked through save", () =>
            {
                conversionLetters.Clear();
                var plan = WillPlan(out var p);
                plan.Abort();
                Require(!plan.Advance(true) && plan.Progress == 0f);
                Release(p);
                plan.Settle(p);
                Require(p.guest.will == 4f);
                Near(1f, SSCCorruptionGelEffectUtility.Find(p).Severity);
                Require(HediffComp_SSCConversionRecovery.Find(p) == null);

                var invalid = WillPlan(out var other, 6f);
                Require(SSCPersonalityRuntimeUtility.TryBeginMutation(other, out var mutation));
                mutation.Dispose();
                invalid = ReloadConversion(invalid, other);
                Require(invalid.Phase == SSCConversionPhase.Revoked);
                Release(other);
                invalid.Settle(other);
                Require(other.guest.will == 6f && SSCCorruptionGelEffectUtility.Find(other) == null);
                Require(HediffComp_SSCConversionRecovery.Find(other) == null);
                Require(conversionLetters.Count == 0);
            });

            Check("conversion with no remaining valid project reports a neutral outcome after release", () =>
            {
                conversionLetters.Clear();
                var plan = WillPlan(out var p);
                p.guest.will = 0f;
                plan.Advance(true, true);
                Release(p);
                plan.Settle(p);
                var letter = conversionLetters.Single();
                Require(letter.def == LetterDefOf.NeutralEvent && letter.target == p &&
                    letter.body.Contains("SSC_Conversion_NoWill".Translate()) && !letter.body.Contains("→"), letter.body);
            });

            Check("conversion pod removal reports interrupted work and preserves blocked release decisions", () =>
            {
                // 隔离原版拆图和掉落搜索，保留转化舱 DeSpawn、原格兜底放人及出舱结算。
                scope.Patch(AccessTools.DeclaredMethod(typeof(Building_Enterable), nameof(Building_Enterable.DeSpawn)),
                    prefix: new HarmonyMethod(typeof(Program), nameof(Skip)));
                foreach (var (mode, phase) in new[] {
                    (DestroyMode.Deconstruct, SSCConversionPhase.Running),
                    (DestroyMode.KillFinalize, SSCConversionPhase.Running),
                    (DestroyMode.Vanish, SSCConversionPhase.Running),
                    (DestroyMode.Deconstruct, SSCConversionPhase.Aborted),
                    (DestroyMode.KillFinalize, SSCConversionPhase.Completed) })
                {
                    conversionLetters.Clear();
                    var plan = WillPlan(out var p);
                    var pod = UnpoweredPod(plan);
                    // 只有运行中拆毁的信件需要半程进度。受阻时沿用原先的完工或中止决定。
                    if (phase == SSCConversionPhase.Running)
                    {
                        for (int i = 0; i < plan.Quote.WorkTicks / 2; i++) plan.Advance(true);
                        plan.Advance(false);
                    }
                    else
                    {
                        plan.Advance(powered: true, finishNow: phase == SSCConversionPhase.Completed);
                        if (phase == SSCConversionPhase.Aborted) plan.Abort();
                        plan.MarkBlocked();
                    }
                    pod.DeSpawn(mode);
                    Require(p.Spawned);
                    if (phase == SSCConversionPhase.Completed)
                    {
                        Require(p.guest.will == 0f && conversionLetters.Single().def == complete);
                        continue;
                    }
                    Require(p.guest.will == 4f);
                    if (phase == SSCConversionPhase.Aborted || mode == DestroyMode.Vanish)
                    {
                        Require(conversionLetters.Count == 0);
                        continue;
                    }
                    var letter = conversionLetters.Single();
                    string key = mode == DestroyMode.Deconstruct ? "SSC_Pod_LetterDismantled" : "SSC_Pod_LetterDestroyed";
                    Require(letter.def == LetterDefOf.NegativeEvent && letter.target == p &&
                        letter.body.Contains(key.Translate(p.LabelShort)) && letter.body.Contains("50%") &&
                        letter.body.Contains("3 h / 6 h") && letter.body.Contains("100%"), letter.body);
                }
            });

            Check("conversion abort uses powered time, preserves fractional boundaries and recovers across a save", () =>
            {
                var p = Member(GuestStatus.Prisoner);
                GelUseNeed(p);
                p.guest.Recruitable = false;
                p.guest.will = 4f;
                p.guest.resistance = 8f;
                var all = new[] { Select("Corruption", 4), will, resistance, loyalty };
                Require(SSCConversionUtility.TryQuote(p, all, out var quote, out _));
                var plan = new SSCConversionPlan(p, quote);
                // 4 项共 45000 tick，完整后效 75000 tick，乘积超过 Int32。
                for (int i = 0; i < 18000; i++) plan.Advance(true);
                plan.Advance(false);
                Require(plan.RecoveryTicks == 30000);
                for (int i = 0; i < 18000; i++) plan.Advance(true);
                Require(plan.RecoveryTicks == 60000);
                plan.Advance(true);
                Require(plan.RecoveryTicks == 60002);
                plan.Abort();
                Release(p);
                plan.Settle(p);
                Require(!p.guest.Recruitable && p.guest.will == 4 && p.guest.resistance == 8);
                Near(1f, SSCCorruptionGelEffectUtility.Find(p).Severity);
                var timer = HediffComp_SSCConversionRecovery.Find(p);
                Require(timer.ticksToDisappear == 60002 && timer.parent.CurStageIndex == 2);
                Near(2f, p.health.hediffSet.RestFallFactor);
                timer.parent.PostTick();
                var current = (HediffWithComps)timer.parent;
                // 在重度结束前一 tick 存档。既检查计时器是否重置，也检查换档是否
                // 影响角色当前的健康记录，避免只在一个已脱离角色的对象上验证阶段。
                string path = Path.Combine(saveDirectory, "conversion-recovery-" + ++nextId + ".xml");
                Scribe.saver.InitSaving(path, "Recovery");
                Scribe_Deep.Look(ref current, "effect");
                Scribe.saver.FinalizeSaving();
                HediffWithComps loaded = null;
                Scribe.loader.InitLoading(path);
                Scribe_Deep.Look(ref loaded, "effect");
                loaded.pawn = p;
                Scribe.loader.FinalizeLoading();
                p.health.RemoveHediff(current);
                p.health.AddHediff(loaded);
                timer = HediffComp_SSCConversionRecovery.Find(p);
                Require(timer.parent == loaded);
                Require(timer.ticksToDisappear == 60001 && timer.disappearsAfterTicks == 60002 && loaded.CurStageIndex == 2);
                loaded.PostTick();
                Require(loaded.CurStageIndex == 1);
                Near(1.5f, p.health.hediffSet.RestFallFactor);
                Near(.70f, loaded.CapMods.Single(m => m.capacity.defName == "Moving").postFactor);
                // 只跳过阶段内的等待，换档和到期仍由读档后的同一条 Hediff 逐 tick 跨过。
                timer.ticksToDisappear = 30002;
                loaded.PostTick();
                Require(timer.ticksToDisappear == 30001 && loaded.CurStageIndex == 1);
                loaded.PostTick();
                Require(timer.ticksToDisappear == 30000 && loaded.CurStageIndex == 0);
                Near(1.25f, p.health.hediffSet.RestFallFactor);
                timer.ticksToDisappear = 2;
                loaded.PostTick();
                Require(timer.ticksToDisappear == 1 && !loaded.ShouldRemove);
                loaded.PostTick();
                Require(loaded.ShouldRemove);
            });

            Check("conversion recovery allows suspension but blocks a stale order until the effect expires", () =>
            {
                var p = Member(GuestStatus.Prisoner);
                p.guest.will = 4f;
                var pod = TestPod();
                Require(pod.innerContainer.TryAdd(p));
                var draft = new SSCConversionDraft(pod, p);
                draft.Change(will.Project, 0);
                Require(draft.Matches(pod, p));
                // 模拟开窗后恢复状态发生变化，验证提交端在读取电网或扣料前拒绝原报价。
                HediffComp_SSCConversionRecovery.Apply(p, draft.Quote.Subject, 1);
                var recovery = HediffComp_SSCConversionRecovery.Find(p);
                Require(recovery != null && p.Suspended && pod.IsResting(p));
                Require(!draft.Matches(pod, p) && pod.TryStartConversion(p, draft) != null && !pod.Working);
                Require(!SSCConversionUtility.TryQuote(p, new[] { will }, out _, out _));
                Require(!draft.IsCurrent, "A preview opened before recovery must no longer be actionable.");
                Require(pod.innerContainer.Remove(p));
                recovery.parent.PostTick();
                Require(recovery.parent.ShouldRemove);
                p.health.RemoveHediff(recovery.parent);
                Require(SSCConversionUtility.TryQuote(p, new[] { will }, out _, out _));
            });

            // 仅补齐独立宿主缺少的 DLC、地图和显示边界。改信、确信度和疗程读档走原生产路径。
            bool originalIdeology = ModsConfig.IdeologyActive;
            bool installed = ModLister.IdeologyInstalled;
            var curve = AccessTools.Field(typeof(Pawn_IdeoTracker), "pawnAgeCertaintyCurve");
            var oldCurve = curve.GetValue(null);
            try
            {
                scope.Patch(AccessTools.PropertyGetter(typeof(Find), nameof(Find.HistoryEventsManager)),
                    prefix: new HarmonyMethod(typeof(Program), nameof(RitualHistoryBoundary)));
                scope.Patch(AccessTools.Method(typeof(HistoryEventsManager), nameof(HistoryEventsManager.RecordEvent)),
                    prefix: new HarmonyMethod(typeof(Program), nameof(Skip)));
                // 测试世界没有婚姻戒律、完整需求定义或地图 UI，隔离这些外部通知。
                scope.Patch(AccessTools.Method(typeof(SpouseRelationUtility), "RemoveSpousesAsForbiddenByIdeo"),
                    prefix: new HarmonyMethod(typeof(Program), nameof(Skip)));
                scope.Patch(AccessTools.Method(typeof(Pawn_NeedsTracker), "AddOrRemoveNeedsAsAppropriate"),
                    prefix: new HarmonyMethod(typeof(Program), nameof(Skip)));
                var manager = game.World.ideoManager = new IdeoManager();
                game.World.factionManager = new FactionManager();
                var source = new Ideo { id = 11, name = "Original" };
                var first = new Ideo { id = 12, name = "Same" };
                var target = new Ideo { id = 13, name = "Same" };
                var cultures = manager.IdeosListForReading;
                cultures.AddRange(new[] { source, new Ideo { id = 14, hidden = true },
                    new Ideo { id = 15, solid = true }, new Ideo { id = 16, classicMode = true } });
                var culture = Select("Ideology");
                var choice = culture with { TargetIdeoId = target.GetUniqueLoadID() };
                progress[mind] = float.MaxValue;
                SetStatic(typeof(ModLister), "ideologyInstalled", true);
                // 测试种族没有原版少儿、成人阶段。固定使用原版年龄曲线的最高除数，验证正增量减半后仍能补满。
                curve.SetValue(null, new SimpleCurve { new CurvePoint(0f, 2f), new CurvePoint(100f, 2f) });
                scope.Patch(AccessTools.PropertyGetter(typeof(Pawn), nameof(Pawn.DrawPos)),
                    prefix: new HarmonyMethod(typeof(Program), nameof(HypnosisTestDrawPos)));
                foreach (var method in AccessTools.GetDeclaredMethods(typeof(MoteMaker)).Where(m => m.Name == "ThrowText"))
                    scope.Patch(method, prefix: new HarmonyMethod(typeof(Program), nameof(Skip)));

                static void SetBelief(Pawn p, Ideo belief, float certainty)
                {
                    p.ideo ??= new Pawn_IdeoTracker(p);
                    AccessTools.Field(typeof(Pawn_IdeoTracker), "ideo").SetValue(p.ideo, belief);
                    AccessTools.Field(typeof(Pawn_IdeoTracker), "certaintyInt").SetValue(p.ideo, certainty);
                }

                Check("conversion ideology requires an active system and a real alternative without blocking other projects", () =>
                {
                    var p = Member(GuestStatus.Prisoner);
                    p.guest.will = 4f;
                    string Disabled() => SSCConversionUtility.GetOptions(p, culture.Project).Single().ReasonKey;
                    SetStatic(typeof(ModsConfig), "ideologyActive", false);
                    Require(Disabled() == "SSC_Conversion_IdeologyInactive");
                    Require(SSCConversionUtility.TryQuote(p, new[] { will }, out _, out _));
                    SetStatic(typeof(ModsConfig), "ideologyActive", true);
                    Require(Disabled() == "SSC_Conversion_NoIdeology");
                    SetBelief(p, source, .4f);
                    manager.classicMode = true;
                    Require(Disabled() == "SSC_Conversion_IdeologyInactive");
                    manager.classicMode = false;
                    Require(Disabled() == "SSC_Conversion_NoOtherIdeology");
                    foreach (var invalid in cultures)
                        Require(!SSCConversionUtility.TryQuote(p, new[] { culture with { TargetIdeoId = invalid.GetUniqueLoadID() } }, out _, out _));
                    Require(!SSCConversionUtility.TryQuote(p, new[] { culture }, out _, out _));
                });

                manager.classicMode = false;
                SetStatic(typeof(ModsConfig), "ideologyActive", true);
                cultures.AddRange(new[] { first, target });
                Check("conversion ideology changes a single paid target and restores it by ID despite equal names and certainty drift", () =>
                {
                    var p = Member(GuestStatus.Prisoner);
                    p.ownership = new Pawn_Ownership(p);
                    p.relations = new Pawn_RelationsTracker(p);
                    var faction = p.Faction;
                    SetBelief(p, source, .4f);
                    var pod = TestPod();
                    Require(pod.innerContainer.TryAdd(p));
                    var draft = new SSCConversionDraft(pod, p);
                    var options = draft.OptionsFor(culture.Project);
                    draft.Change(culture.Project, 0);
                    Require(options.Length == 2 && draft.Count == 0 && draft.Quote == null);
                    Require(ConversionWorker_Ideology.DisplayName(first) != ConversionWorker_Ideology.DisplayName(target));
                    draft.ChooseIdeology(options.Single(o => o.Selection != choice).Selection);
                    Require(draft.Quote.PnaCost == 15 && draft.TargetIdeoId(culture.Project) == first.GetUniqueLoadID());
                    draft.Change(culture.Project, null);
                    Require(draft.Count == 0 && draft.Quote == null);
                    draft.ChooseIdeology(options[0].Selection);
                    draft.ChooseIdeology(choice);
                    Require(draft.Matches(pod, p) && draft.Quote.PnaCost == 15 && draft.Count == 1, draft.ReasonKey);
                    Require(p.ideo.Ideo == source && p.ideo.Certainty == .4f);
                    cultures.Reverse();
                    var plan = ReloadConversion(new SSCConversionPlan(p, draft.Quote), p);
                    Require(plan.Bind(p) && plan.Quote.Items.Single().Matches(draft.Quote.Items.Single()));
                    SetBelief(p, source, .7f);
                    Require(pod.innerContainer.Remove(p));
                    Release(p);
                    Require(plan.Advance(true, finishNow: true));
                    conversionLetters.Clear();
                    plan.Settle(p);
                    Require(p.ideo.Ideo == target && p.ideo.PreviousIdeos.Contains(source));
                    Near(1f, p.ideo.Certainty);
                    Require(p.Faction == faction && p.IsPrisonerOfColony);
                    var body = conversionLetters.Single().body;
                    Require(body.Contains("Original") && body.Contains("Same #13") && body.Contains(.7f.ToStringPercent()), body);
                });

                Check("conversion ideology and specialization keep separate tracker ownership across a save", () =>
                {
                    var p = Member(GuestStatus.Prisoner);
                    var comp = AttachToggleTraining(p);
                    comp.pawnIdentity = PawnIdentity.Slave;
                    comp.SetSpecialization(SexSlaveSpecializationType.Combatant);
                    comp.AddSpecializationProgress(.45f);
                    SetBelief(p, source, .4f);
                    var pod = TestPod();
                    Require(pod.innerContainer.TryAdd(p));
                    var draft = new SSCConversionDraft(pod, p);
                    draft.Change(specialization.Project, 0);
                    draft.ChooseIdeology(draft.OptionsFor(culture.Project).Single(o => o.Selection == choice).Selection);
                    Require(draft.Matches(pod, p) && draft.Quote.PnaCost == 55 &&
                        draft.Quote.Items.First().Measure == SSCConversionMeasure.Ideology, draft.ReasonKey);
                    var plan = new SSCConversionPlan(p, draft.Quote);
                    p.ideo = new Pawn_IdeoTracker(p);
                    SetBelief(p, source, .4f);
                    Require(!draft.Matches(pod, p));
                    plan = ReloadConversion(plan, p);
                    Require(plan.Bind(p) && plan.Quote.Items.First().Selection.Project == null);
                    Require(pod.innerContainer.Remove(p));
                    Release(p);
                    Require(SSCConversionUtility.ApplyProjects(p, plan.Quote));
                    Near(1f, comp.specializationProgress);
                    Require(p.ideo.Ideo == source && p.ideo.Certainty == .4f);
                });

                Check("conversion ideology never redirects a paid row after removal, source drift or tracker replacement", () =>
                {
                    var p = Member(GuestStatus.Prisoner);
                    SetBelief(p, source, .4f);
                    p.guest.will = 4f;
                    Require(SSCConversionUtility.TryQuote(p, new[] { choice }, out var single, out _));
                    Require(SSCConversionUtility.TryQuote(p, new[] { choice, will }, out var mixed, out _));
                    Release(p);
                    SetBelief(p, first, .4f);
                    Require(!SSCConversionUtility.ApplyProjects(p, single) && p.ideo.Ideo == first);
                    var tracker = p.ideo;
                    p.ideo = new Pawn_IdeoTracker(p);
                    SetBelief(p, source, .4f);
                    Require(!SSCConversionUtility.ApplyProjects(p, single) && p.ideo.Ideo == source);
                    p.ideo = tracker;
                    SetBelief(p, source, .4f);
                    cultures.Remove(target);
                    try
                    {
                        var results = new List<SSCConversionResult>();
                        Require(SSCConversionUtility.ApplyProjects(p, mixed, results));
                        Require(p.guest.will == 0 && p.ideo.Ideo == source && p.ideo.Certainty == .4f);
                        Require(results.Single(r => r.Measure == SSCConversionMeasure.Ideology).SkipReason == "SSC_Conversion_IdeologyUnavailable");
                    }
                    finally { cultures.Add(target); }
                });
            }
            finally
            {
                curve.SetValue(null, oldCurve);
                SetStatic(typeof(ModLister), "ideologyInstalled", installed);
                SetStatic(typeof(ModsConfig), "ideologyActive", originalIdeology);
            }

            // 放在旧疗程样本之后，保留历史用例的存档编号。研究定义缺失时前面的原规则仍须成立。
            var control = new ResearchProjectDef { defName = "SSC_RES_ConversionAftereffectControl", baseCost = 3000 };
            DefDatabase<ResearchProjectDef>.Add(control);
            Check("conversion aftereffect control updates a paid plan through blocked release without changing existing timers", () =>
            {
                var p = Member(GuestStatus.Prisoner);
                p.guest.Recruitable = false;
                p.guest.resistance = 20f;
                Require(SSCConversionUtility.TryQuote(p, new[] { resistance, loyalty }, out var quote, out _));
                Require(quote.RecoveryTicks == 45000 && quote.Aftereffect == SSCConversionAftereffect.Moderate);
                var plan = new SSCConversionPlan(p, quote);
                Require(plan.Advance(true, finishNow: true));
                plan.MarkBlocked();
                plan = ReloadConversion(plan, p);
                Require(plan.Bind(p) && plan.WaitingForSpace && plan.RecoveryTicks == 45000);

                var recovering = Member(GuestStatus.Prisoner);
                Release(recovering);
                HediffComp_SSCConversionRecovery.Apply(recovering, new SSCConversionSubject(recovering), 45000);
                var oldTimer = HediffComp_SSCConversionRecovery.Find(recovering);
                progress[control] = float.MaxValue;
                try
                {
                    // 已完工但尚未落地时仍可生效。旧报价、读档后的实际结算及阶段判断共用同一规则。
                    Require(quote.RecoveryTicks == 22500 && quote.Aftereffect == SSCConversionAftereffect.Mild);
                    Require(plan.RecoveryTicks == 22500 && plan.Quote.PnaCost == 15 && plan.Quote.WorkTicks == 25000);
                    Release(p);
                    plan.Settle(p);
                    var timer = HediffComp_SSCConversionRecovery.Find(p);
                    Require(timer.ticksToDisappear == 22500 && timer.parent.CurStageIndex == 0);
                    Require(p.guest.Recruitable && p.guest.resistance == 0f);
                    Near(1f, SSCCorruptionGelEffectUtility.Find(p).Severity);
                    oldTimer.parent.PostTick();
                    Require(oldTimer.ticksToDisappear == 44999 && oldTimer.parent.CurStageIndex == 1);
                }
                finally { progress.Remove(control); }
            });

            Check("conversion aftereffect control scales powered abort time once and keeps the original stage boundary", () =>
            {
                var p = Member(GuestStatus.Prisoner);
                GelUseNeed(p);
                p.guest.Recruitable = false;
                p.guest.will = 4f;
                p.guest.resistance = 8f;
                var all = new[] { Select("Corruption", 4), will, resistance, loyalty };
                Require(SSCConversionUtility.TryQuote(p, all, out var quote, out _));
                var plan = new SSCConversionPlan(p, quote);
                for (int i = 0; i < 36000; i++) plan.Advance(true);
                Require(plan.RecoveryTicks == 60000);
                progress[control] = float.MaxValue;
                try
                {
                    Require(quote.RecoveryTicks == 37500 && quote.Aftereffect == SSCConversionAftereffect.Moderate);
                    Require(new SSCConversionPlan(p, quote).RecoveryTicks == 0);
                    plan.Advance(false);
                    Require(plan.RecoveryTicks == 30000);
                    // 36001 个有效 tick 折算为 30000 又 5/6 tick，向上取整后仍高于轻度上限。
                    plan.Advance(true);
                    Require(plan.RecoveryTicks == 30001);
                    plan.Abort();
                    Release(p);
                    plan.Settle(p);
                    var timer = HediffComp_SSCConversionRecovery.Find(p);
                    Require(timer.ticksToDisappear == 30001 && timer.parent.CurStageIndex == 1);
                    timer.parent.PostTick();
                    Require(timer.ticksToDisappear == 30000 && timer.parent.CurStageIndex == 0);
                    Require(!p.guest.Recruitable && p.guest.will == 4f && p.guest.resistance == 8f);
                    Near(1f, SSCCorruptionGelEffectUtility.Find(p).Severity);
                }
                finally { progress.Remove(control); }
            });

            BeautyTraitTests(() => Member(GuestStatus.Prisoner), TestPod, Release,
                () => progress[shaping] = float.MaxValue, Select("BeautyTrait").Project, will);
        }
        finally
        {
            scope.UnpatchAll(scope.Id);
            conversionLetters.Clear();
            game.letterStack = oldLetters;
            LetterDefOf.NegativeEvent = oldNegative;
            LetterDefOf.NeutralEvent = oldNeutral;
            LanguageDatabase.activeLanguage = oldLanguage;
            LanguageDatabase.defaultLanguage = oldDefault;
            difficulty.unwaveringPrisoners = previousLoyalty;
            game.researchManager = previousResearch;
            game.questManager = previousQuests;
            maps.SetValue(game, previousMaps);
            game.World = previousWorld;
        }
    }

    private static void ConversionBodyFraming()
    {
        // 隔离地图和 GPU。直接使用原版渲染树的标签、绘制请求和 1.7 网格，附属物故意
        // 排在身体前面并偏向一侧。角色的正面头身原点相距 0.34 格，头部另有横向偏移。
        var oldBody = PawnRenderNodeTagDefOf.Body;
        var oldHead = PawnRenderNodeTagDefOf.Head;
        var mesh = new UnityEngine.Mesh();
        var clipped = new UnityEngine.Mesh();
        try
        {
            var body = Bare<PawnRenderNode>();
            var head = Bare<PawnRenderNode>();
            var tree = Bare<PawnRenderTree>();
            var requests = new List<PawnGraphicDrawRequest>();
            AccessTools.Field(typeof(PawnRenderTree), "drawRequests").SetValue(tree, requests);
            AccessTools.Field(typeof(PawnRenderTree), "nodesByTag").SetValue(tree,
                new Dictionary<PawnRenderNodeTagDef, PawnRenderNode>
                {
                    [PawnRenderNodeTagDefOf.Body ??= Bare<PawnRenderNodeTagDef>()] = body,
                    [PawnRenderNodeTagDefOf.Head ??= Bare<PawnRenderNodeTagDef>()] = head
                });
            mesh.bounds = new UnityEngine.Bounds(Vector3.zero, new Vector3(1.5f, 0f, 1.5f));
            PawnGraphicDrawRequest Part(PawnRenderNode node, float x, float z, float size)
            {
                var matrix = Matrix4x4.Translate(new Vector3(x, .05f, z));
                matrix.m00 = matrix.m22 = size;
                return new PawnGraphicDrawRequest(node, mesh, null) { preDrawnComputedMatrix = matrix };
            }

            Matrix4x4 CheckFit(float zoom, float displayed, Vector3 camera = default)
            {
                // 身体 x=0.12，身体和头部纵向中点 z=0.07。将该点从正交相机投影回舱体。
                var origin = new Vector3(.12f - camera.x, 0f, .07f - camera.z) * (zoom * .5f);
                void CheckAnchor(Matrix4x4 matrix)
                {
                    var anchor = matrix.MultiplyPoint3x4(origin);
                    Near(128f, 128f + anchor.x * 256);
                    Near(127f, 128f - anchor.z * 256);
                    Near(.0005f, anchor.y);
                    Near(matrix.m00, matrix.m22);
                }

                Require(Building_SSCConversionPod.TryFitBody(tree, camera, zoom, out var fit));
                CheckAnchor(fit);
                Near(displayed, fit.m00 * zoom);

                // 扩大舱体后，人物在地图上的尺寸不变，头身中点仍在同一画布坐标。
                // 取景有偏移的角色也必须绕人物锚点缩放，玻璃轮廓则随建筑等比扩大。
                const float wider = 2.048f;
                fit = Building_SSCConversionPod.FitToChamber(fit, wider);
                Near(displayed * 1.94f, fit.m00 * zoom * wider);
                CheckAnchor(fit);
                return fit;
            }

            void CheckClipping(Matrix4x4 fit)
            {
                // 改变取景和体型后，舱壁仍固定在画布上。各顶点的 UV 必须继续采样
                // 原平面的同一位置，不能把人物沿着弧线拉伸。
                Require(Building_SSCConversionPod.TryBuildOccupantMesh(clipped, fit));
                var vertices = clipped.vertices;
                var uv = clipped.uv;
                var triangles = clipped.triangles;
                Require(vertices.Length >= 3 && uv.Length == vertices.Length && triangles.Length >= 3);
                // 大头身网格触发缩小时，原图上下边可能先于机壳结束。
                float imageY = 128f - fit.m23 * 256;
                float halfHeight = fit.m22 * 128f;
                float top = Math.Max(54f, imageY - halfHeight);
                float bottom = Math.Min(210f, imageY + halfHeight);
                var points = vertices.Select(v => fit.MultiplyPoint3x4(v)).ToArray();
                Near(top, 128f - points.Max(v => v.z) * 256f);
                Near(bottom, 128f - points.Min(v => v.z) * 256f);
                Near(78.75f, 128f + points.Min(v => v.x) * 256f);
                Near(178f, 128f + points.Max(v => v.x) * 256f);
                // 左右侧的 10 像素过渡以舱壁为起点。取景或体型变化不能使边缘偏移，
                // 上下接缝和中央不再额外淡化。
                var colors = clipped.colors;
                Require(colors.Length == vertices.Length);
                for (int side = 0; side < 2; side++)
                {
                    float wall = side == 0 ? 78.75f : 178f;
                    int direction = side == 0 ? 1 : -1;
                    float OpacityAt(float inset)
                    {
                        int index = Array.FindIndex(points, p =>
                            Math.Abs(128f - p.z * 256f - 130f) < .001f &&
                            Math.Abs(128f + p.x * 256f - (wall + direction * inset)) < .001f);
                        Require(index >= 0);
                        return colors[index].a;
                    }
                    Near(0f, OpacityAt(0f));
                    // 1.7 的网格颜色按 8 位通道存储，半透明读回为 128/255。
                    Require(Math.Abs(OpacityAt(5f) - .5f) <= 1f / 255f);
                    Near(1f, OpacityAt(10f));
                }
                for (int i = 0; i < vertices.Length; i++)
                {
                    Require(uv[i].x is >= 0f and <= 1f && uv[i].y is >= 0f and <= 1f);
                    Near(vertices[i].x + .5f, uv[i].x);
                    Near(vertices[i].z + .5f, uv[i].y);
                }
                // 任一三角形翻面都会在舱内产生被剔除的缺口。
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    var a = vertices[triangles[i]];
                    var b = vertices[triangles[i + 1]];
                    var c = vertices[triangles[i + 2]];
                    Require((b.z - a.z) * (c.x - a.x) > (b.x - a.x) * (c.z - a.z));
                }
            }

            requests.Add(Part(Bare<PawnRenderNode>(), -2f, 3f, 5f));
            requests.Add(Part(head, .2f, .24f, 1f));
            Require(!Building_SSCConversionPod.TryFitBody(tree, Vector3.zero, .75f, out _));
            requests.Add(Part(body, .12f, -.10f, 1f));
            CheckFit(.75f, .8f);
            // 只对偏移取景和大头缩放两种边界检查整张网格，其余体型只需核对尺寸和定位。
            CheckClipping(CheckFit(.5f, .8f, new Vector3(-.15f, 10f, .13f)));
            requests.RemoveAt(0);
            requests[1] = Part(body, .12f, -.10f, .7f);
            CheckFit(.75f, .8f);
            requests[1] = Part(body, .12f, -.10f, 1.5f);
            CheckFit(.75f, .8f * 1.1f / 1.5f);
            requests[0] = Part(head, .2f, .24f, 2f);
            CheckClipping(CheckFit(.75f, .8f * 1.1f / 2f));
            Require(!Building_SSCConversionPod.TryFitBody(tree, Vector3.zero, float.NaN, out _));

            // 只剩五官子节点时，改走原版的正面头部偏移。网格自身的宽度与矩阵缩放
            // 要各算一次，不能再把 HAR 的种族倍率乘第二次。
            var pawn = GelConsumer();
            pawn.story.bodyType = new BodyTypeDef { headOffset = new UnityEngine.Vector2(.1f, .34f) };
            AccessTools.Field(typeof(PawnRenderTree), "pawn").SetValue(tree, pawn);
            requests[0] = Part(Bare<PawnRenderNode>(), 1f, 4f, 5f);
            requests[1] = Part(body, .12f, -.10f, 1f);
            mesh.bounds = new UnityEngine.Bounds(Vector3.zero, new Vector3(1.8f, 0f, 1.5f));
            CheckFit(.5f, .8f * 1.1f / 1.2f);

            // 像素回退给出很小的显示平面时，不能扩到舱壁或越界重复采样。
            var small = Matrix4x4.identity;
            small.m00 = small.m22 = .2f;
            Require(Building_SSCConversionPod.TryBuildOccupantMesh(clipped, small));
            Require(clipped.colors.All(c => c.a == 1f));
            Near(0f, clipped.uv.Min(v => v.x));
            Near(1f, clipped.uv.Max(v => v.y));

            // 只有右侧越界时，左边保留原图起点，右边截在舱壁。原图中心依旧在
            // x=160，不能把剩余画面平移回裁切框中心或重新铺满整个纹理。
            small.m03 = .125f;
            Require(Building_SSCConversionPod.TryBuildOccupantMesh(clipped, small));
            Near(0f, clipped.uv.Min(v => v.x));
            Near(.5f + (178f - 160f) / (256f * small.m00), clipped.uv.Max(v => v.x));
            Near(178f, 128f + clipped.vertices.Max(v => small.MultiplyPoint3x4(v).x) * 256f);

            // 贴图左缘 x=91.7 穿过左侧第一条渐隐分界线。相邻两格反向遍历共边，
            // 交点应共用一个顶点，避免浮点舍入使两边各自生成一个几乎重合的顶点。
            small.m00 = small.m22 = 72.6f / 256f;
            small.m03 = 0f;
            small.m23 = (128f - 88f) / 256f;
            Require(Building_SSCConversionPod.TryBuildOccupantMesh(clipped, small));
            Require(clipped.vertices.Count(v => Math.Abs(v.x + .5f) < .0001f &&
                Math.Abs(88f - v.z * 72.6f - 55.04f) < .001f) == 1);

            // 只有一个像素高的贴图落在两行采样之间。右壁在 y=122.5 处的交点要保留，
            // 即使没有一个采样点落在贴图内部。
            small.m00 = small.m22 = 1f / 256f;
            small.m03 = (178f - 128f) / 256f;
            small.m23 = (128f - 122f) / 256f;
            Require(Building_SSCConversionPod.TryBuildOccupantMesh(clipped, small));
            Near(0f, clipped.uv.Min(v => v.x));
            Near(177.75f + (122.5f - 114f) * .25f / 16f - 177.5f, clipped.uv.Max(v => v.x));
            Require(clipped.colors.Max(c => c.a) is > 0f and < .05f);
            small.m03 = (178.5f - 128f) / 256f;
            small.m23 = (128f - 130f) / 256f;
            Require(!Building_SSCConversionPod.TryBuildOccupantMesh(clipped, small));
            small.m03 = .5f;
            Require(!Building_SSCConversionPod.TryBuildOccupantMesh(clipped, small));
        }
        finally
        {
            PawnRenderNodeTagDefOf.Body = oldBody;
            PawnRenderNodeTagDefOf.Head = oldHead;
            UnityEngine.Object.Destroy(clipped);
            UnityEngine.Object.Destroy(mesh);
        }
    }

    private static Pawn blockedConversionPawn;
    private static Action<Pawn> conversionPortraitObserver;
    private static void ObserveConversionPortrait(Pawn __0) => conversionPortraitObserver?.Invoke(__0);

    private static readonly List<(LetterDef def, Thing target, string title, string body)> conversionLetters = new();

    private static bool CaptureConversionLetter(TaggedString __0, TaggedString __1, LetterDef __2, LookTargets __3)
    {
        conversionLetters.Add((__2, __3.targets.Single().Thing, __0.ToString(), __1.ToString()));
        return false;
    }

    // 隔离原版地图寻路和生成事件，仍要求先从同一座舱中移出角色，再模拟生成完成。
    private static bool ConversionDrop(ThingOwner __instance, Thing __0, ref bool __result)
    {
        if (__instance.Owner is not Building_SSCConversionPod) return true;
        if (__0 == blockedConversionPawn)
        {
            __result = false;
            return false;
        }
        Require(__instance.Remove(__0));
        AccessTools.Field(typeof(Thing), "mapIndexOrState").SetValue(__0, (sbyte)0);
        __result = true;
        return false;
    }

    private sealed class PodHediffCallback : HediffComp
    {
        internal static Action<Hediff> OnMake;
        public override void CompPostMake() => OnMake?.Invoke(parent);
    }

    private static SSCConversionPlan ReloadConversion(SSCConversionPlan plan, Pawn pawn, Action<XmlDocument> edit = null)
    {
        string path = Path.Combine(saveDirectory, "conversion-" + ++nextId + ".xml");
        Scribe.saver.InitSaving(path, "Conversion");
        Scribe_Deep.Look(ref plan, "plan");
        Scribe.saver.FinalizeSaving();
        if (edit != null)
        {
            var xml = new XmlDocument();
            xml.Load(path);
            edit(xml);
            xml.Save(path);
        }
        SSCConversionPlan loaded = null;
        Scribe.loader.InitLoading(path);
        var directory = (LoadedObjectDirectory)AccessTools.Field(typeof(CrossRefHandler), "loadedObjectDirectory")
            .GetValue(Scribe.loader.crossRefs);
        directory.RegisterLoaded(pawn);
        Scribe_Deep.Look(ref loaded, "plan");
        Scribe.loader.FinalizeLoading();
        return loaded;
    }
}
