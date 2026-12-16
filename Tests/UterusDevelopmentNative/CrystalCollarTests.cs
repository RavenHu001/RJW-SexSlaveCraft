using System.Xml;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using SexSlaveCraft;
using Verse;

internal static partial class Program
{
    // 首次创建负荷时，记录尚未加入健康列表。此时重入不会被“负荷已满”挡住，
    // 因此可以单独验证项圈在回调期间能否拒绝第二次提交。
    private sealed class CollarLoadProbe : Hediff
    {
        public static Action OnMake;

        public override void PostMake()
        {
            base.PostMake();
            var once = OnMake;
            OnMake = null;
            once?.Invoke();
        }
    }

    private static void SetCollarToggle(Pawn pawn, string id, bool enabled)
    {
        var view = SSCAbilityToggleUtility.GetView(pawn, id);
        Require(view.Visible && view.CanChange);
        Require(SSCAbilityToggleUtility.TrySet(pawn, id, enabled, view.Context, out string reason), reason);
    }

    // 载入正式的装备组件和穿戴 Hediff，复用现有穿脱容器与读档夹具。
    // 通过原生开关、健康回调及属性条目核对行为，指令图标、窗口排版和鼠标交互留给游戏内验收。
    private static void CrystalCollarTests(string repo, Harmony harmony, HediffDef decoration, HediffDef lamp)
    {
        const string hypnosis = CompSSCCrystalCollar.Hypnosis;
        const string maintenance = CompSSCCrystalCollar.Maintenance;
        var xml = new XmlDocument();
        // 通过原版翻译器核对穿戴提示随实物和佩戴者变化。键与占位符对齐由资源脚本检查。
        xml.Load(Path.Combine(repo, "1.7/Languages/English/Keyed/SSC_CrystalCollar.xml"));
        foreach (XmlElement node in xml.DocumentElement.SelectNodes("*"))
            LanguageDatabase.activeLanguage.keyedReplacements[node.Name] = new LoadedLanguage.KeyedReplacement
                { key = node.Name, value = node.InnerText.Replace("\\n", "\n") };
        xml.Load(Path.Combine(repo, "1.7/Defs/HediffDefs/SSC_CorruptionCrystalCollarEffect.xml"));
        var effect = AddGelDef(DirectXmlToObject.ObjectFromXml<HediffDef>(xml.DocumentElement["HediffDef"], false));
        var thought = DirectXmlToObject.ObjectFromXml<ThoughtDef>(xml.DocumentElement["ThoughtDef"], false);
        xml.Load(Path.Combine(repo, "1.7/Defs/ThingsDefs/SSC_CorruptionCrystalCollar.xml"));
        var props = DirectXmlToObject.ObjectFromXml<List<CompProperties>>(xml.DocumentElement["ThingDef"]["comps"], false);
        DirectXmlCrossRefLoader.ResolveAllWantedCrossReferences(FailMode.LogErrors);
        // 与游戏顺序一致，先解析 statFactors 引用，再由 Hediff 组件生成共享阶段。
        effect.ResolveReferences();
        Require(errors.Count == 0, string.Join('\n', errors));

        Check("collar switches gate initial and combined doses on a prisoner without changing the wearing mood", () =>
            WithApparelEnvironment(harmony, () =>
            {
                var pawn = HypnosisTestPrisoner();
                var need = GelUseNeed(pawn);
                pawn.apparel = new Pawn_ApparelTracker(pawn);
                var holder = pawn.apparel.GetDirectlyHeldThings();
                var collar = DecayTestApparel(props.ToArray());
                Require(holder.TryAdd(collar, false));
                Require(pawn.IsPrisonerOfColony && !SSCAbilityToggleUtility.GetEnabled(pawn, hypnosis));
                Near(.5f, SSCNaturalDecayStats.HypnosisFactorFor(pawn));
                Near(0f, SSCNaturalDecayStats.CorruptionFactorFor(pawn));
                TickMeditationHediffs(pawn);
                Require(SSCCorruptionGelEffectUtility.Find(pawn) == null);

                SetCollarToggle(pawn, hypnosis, true);
                Near(0f, SSCNaturalDecayStats.HypnosisFactorFor(pawn));
                var factors = props.OfType<CompProperties_SSCApparelHediff>().Single();
                var rows = factors.SpecialDisplayStats(StatRequest.For(collar)).ToList();
                Equal(2, rows.Count);
                Require(rows.All(row => row.ValueString == $"×{0f:0.00}"));
                // 物品预览共用同一份 Def，不能泄露已穿戴实物的设置。
                var preview = factors.SpecialDisplayStats(StatRequest.For(collar.def, collar.Stuff)).ToList();
                Equal(2, preview.Count);
                Require(preview.Count(row => row.ValueString == $"×{.5f:0.00}") == 1 &&
                    preview.Count(row => row.ValueString == $"×{0f:0.00}") == 1);
                TickMeditationHediffs(pawn, batchesLater: 10, delta: 2000);
                var active = SSCCorruptionGelEffectUtility.Find(pawn);
                Near(.08f, active.Severity);
                Near(0f, need.CurLevel);
                pawn.health.AddHediff(decoration);
                pawn.health.AddHediff(lamp);
                TickMeditationHediffs(pawn, batchesLater: 20, delta: 2000);
                Near(.304f, active.Severity);
                Near(.024f, need.CurLevel);

                // 已有催眠会遍历全部来源；关闭时不能只拦截项圈自身的更新。
                SetCollarToggle(pawn, hypnosis, false);
                TickMeditationHediffs(pawn, batchesLater: 21);
                Near(.304f + .0144f - .5f / 300f, active.Severity);
                var moods = new List<Thought>();
                var thoughts = new SituationalThoughtHandler(pawn);
                thoughts.AppendMoodThoughts(thought, moods);
                Near(4f, moods.Single().MoodOffset());

                // 原项圈和人格均未替换，但玩家已失去监管权。旧请求和后端本身都应拒绝写入。
                var prior = SSCAbilityToggleUtility.GetView(pawn, hypnosis).Context;
                AccessTools.Field(typeof(Pawn_GuestTracker), "hostFactionInt").SetValue(pawn.guest, null);
                Require(!SSCAbilityToggleUtility.TrySet(pawn, hypnosis, true, prior, out _));
                var definition = SSCAbilityToggleUtility.Find(hypnosis);
                Require(!definition.Backend.TrySetEnabled(pawn, definition, true, out string rejection) &&
                    !string.IsNullOrEmpty(rejection), "A rejected collar write must report failure.");
                Near(.5f, SSCNaturalDecayStats.HypnosisFactorFor(pawn));
                holder.Remove(collar);
                moods.Clear();
                thoughts.AppendMoodThoughts(thought, moods);
                Equal(0, moods.Count);
                Require(SSCCorruptionGelEffectUtility.Find(pawn) == active);
                Near(1f, SSCNaturalDecayStats.HypnosisFactorFor(pawn));
            }));

        Check("collar injection consumes once and only worn health time recharges the same item", () =>
            WithApparelEnvironment(harmony, () =>
            {
                // 共享受药入口会经 Pawn.Suspended 查询当前隔离世界的角色登记。
                Current.Game.World.worldPawns = new WorldPawns();
                var pawn = HypnosisTestPrisoner();
                pawn.apparel = new Pawn_ApparelTracker(pawn);
                var holder = pawn.apparel.GetDirectlyHeldThings();
                var item = DecayTestApparel(props.ToArray());
                var flesh = AccessTools.Field(typeof(RaceProperties), "fleshType");
                var previousFlesh = flesh.GetValue(human.race);
                var previousLoad = SSCDefOf.SSC_PnaLoad;
                DefDatabase<ThingDef>.Add(item.def);
                try
                {
                    flesh.SetValue(human.race, new FleshTypeDef { defName = "Normal", isOrganic = true });
                    SSCDefOf.SSC_PnaLoad = new HediffDef
                    {
                        defName = SSCPnaExposureUtility.LoadDefName, hediffClass = typeof(CollarLoadProbe),
                        maxSeverity = SSCPnaMath.MaximumSeverity
                    };
                    Require(holder.TryAdd(item, false));
                    var collar = CompSSCCrystalCollar.WornBy(pawn);
                    var context = SSCAbilityToggleUtility.GetView(pawn, hypnosis).Context;
                    Equal(3, collar.PnaCharges);
                    bool? nested = null;
                    CollarLoadProbe.OnMake = () => nested = collar.TryInjectPna(pawn, context);
                    Require(collar.TryInjectPna(pawn, context));
                    Require(nested == false, "The nested injection must run and be rejected.");
                    Near(1f, SSCPnaExposureUtility.GetLoad(pawn));
                    Require(!collar.TryInjectPna(pawn, context));
                    Equal(2, collar.PnaCharges);
                    SSCPnaExposureUtility.ClearLoad(pawn);

                    // 主动催眠默认关闭。再次使用不能清掉已经累计的 5 小时。
                    TickMeditationHediffs(pawn, delta: 12500);
                    Require(collar.TryInjectPna(pawn, context));
                    SSCPnaExposureUtility.ClearLoad(pawn);
                    var saved = CompSSCCrystalCollar.WornBy(RoundTripApparel(pawn, effect));
                    Equal(1, saved.PnaCharges);
                    Equal(7500, saved.PnaTicksLeft);
                    holder.Remove(item);
                    TickMeditationHediffs(pawn, delta: 60000);
                    Require(holder.TryAdd(item, false));
                    Require(!collar.TryInjectPna(pawn, context));
                    holder.Remove(item);

                    var next = HypnosisTestPrisoner();
                    next.apparel = new Pawn_ApparelTracker(next);
                    Require(next.apparel.GetDirectlyHeldThings().TryAdd(item, false));
                    var current = SSCAbilityToggleUtility.GetView(next, hypnosis).Context;
                    Require(collar.TryInjectPna(next, current));
                    SSCPnaExposureUtility.ClearLoad(next);
                    Require(!collar.TryInjectPna(next, current));
                    Near(0f, SSCPnaExposureUtility.GetLoad(next));
                    Equal(0, collar.PnaCharges);
                    Equal(7500, collar.PnaTicksLeft);
                    // 佩戴中切换身份，空仓的剩余恢复时间必须停在原值。
                    AttachToggleTraining(next).ReplaceMasterQualification(true);
                    Require(SSCIdentityUtility.TrySetIdentity(next, PawnIdentity.Master));
                    Require(!next.health.hediffSet.HasHediff(effect));
                    Require(!SSCAbilityToggleUtility.GetView(next, maintenance).Active);
                    TickMeditationHediffs(next, delta: 20000);
                    Equal(7500, collar.PnaTicksLeft);
                    Require(SSCIdentityUtility.TrySetIdentity(next, PawnIdentity.Unset));
                    CompSSCApparelHediff.RefreshEligibility(next);
                    Equal(1, next.health.hediffSet.hediffs.Count(h => h.def == effect));
                    current = SSCAbilityToggleUtility.GetView(next, hypnosis).Context;
                    // 合并回调跨过多次恢复，后续已有催眠接管剂量时仍须继续充能。
                    SetCollarToggle(next, hypnosis, true);
                    TickMeditationHediffs(next, delta: 29500);
                    Equal(2, collar.PnaCharges);
                    Equal(18000, collar.PnaTicksLeft);
                    Require(SSCCorruptionGelEffectUtility.Find(next) != null);
                    TickMeditationHediffs(next, batchesLater: 110, delta: 22000);
                    Equal(3, collar.PnaCharges);
                    Require(collar.TryInjectPna(next, current));
                    Equal(20000, collar.PnaTicksLeft);

                    SSCPnaExposureUtility.ClearLoad(next);
                    AttachToggleTraining(next).pawnIdentity = PawnIdentity.Master;
                    var master = SSCAbilityToggleUtility.GetView(next, hypnosis).Context;
                    Require(!collar.TryInjectPna(next, master));
                    Equal(2, collar.PnaCharges);
                }
                finally
                {
                    CollarLoadProbe.OnMake = null;
                    flesh.SetValue(human.race, previousFlesh);
                    SSCDefOf.SSC_PnaLoad = previousLoad;
                    AccessTools.DeclaredMethod(typeof(DefDatabase<ThingDef>), "Remove").Invoke(null, new object[] { item.def });
                }
            }));

        Check("collar choices belong to the item across production, Scribe, re-wear and transfer", () =>
            WithApparelEnvironment(harmony, () =>
            {
                var pawn = GelPawn();
                AccessTools.Field(typeof(Thing), "factionInt").SetValue(pawn, hypnosisTestColony);
                pawn.apparel = new Pawn_ApparelTracker(pawn);
                pawn.story = new Pawn_StoryTracker(pawn);
                var holder = pawn.apparel.GetDirectlyHeldThings();
                var collar = DecayTestApparel(props.ToArray());
                var stats = AccessTools.Method(typeof(HediffStatsUtility), nameof(HediffStatsUtility.SpecialDisplayStats));
                var display = AccessTools.Method(typeof(Harmony_CrystalCollarDisplay), nameof(Harmony_CrystalCollarDisplay.Postfix));
                harmony.Patch(stats, postfix: new HarmonyMethod(display));
                // 原版健康提示在拼接组件说明前会查询佩戴者是否为血肉生物。
                var flesh = AccessTools.Field(typeof(RaceProperties), "fleshType");
                var previousFlesh = flesh.GetValue(human.race);
                DefDatabase<ThingDef>.Add(collar.def);
                try
                {
                    flesh.SetValue(human.race, new FleshTypeDef { defName = "Normal", isOrganic = true });
                    GelToggle(pawn, true);
                    Require(holder.TryAdd(collar, false));
                    Require(GelComp(pawn).IsProducing);
                    var wornEffect = pawn.health.hediffSet.GetFirstHediffOfDef(effect);
                    string passive = wornEffect.TipStringExtra;
                    Require(passive.Contains("SSC_Collar_HypnosisOff".Translate().ToString()) &&
                        passive.Contains("SSC_Collar_BreakdownBlocked".Translate().ToString()), passive);
                    Near(0f, SSCNaturalDecayStats.CorruptionFactorFor(pawn));
                    SetCollarToggle(pawn, maintenance, false);
                    // 两个开关均关闭时，原穿戴记录回到 XML 基础阶段。只解除装备引用应使两项倍率一起失效。
                    Require(ReferenceEquals(wornEffect.CurStage, effect.stages[0]));
                    Near(.5f, SSCNaturalDecayStats.HypnosisFactorFor(pawn));
                    Near(1f, SSCNaturalDecayStats.CorruptionFactorFor(pawn));
                    var link = wornEffect.TryGetComp<HediffComp_RemoveIfApparelDropped>();
                    link.wornApparel = null;
                    Near(1f, SSCNaturalDecayStats.HypnosisFactorFor(pawn));
                    Near(2f, SSCNaturalDecayStats.CorruptionFactorFor(pawn));
                    link.wornApparel = collar;
                    SetCollarToggle(pawn, hypnosis, true);
                    SetCollarToggle(pawn, CompSSCCrystalCollar.Breakdown, true);
                    // 产胶使角色总倍率回到 1，提示仍须只显示项圈自己的 0.5。
                    Require(ReferenceEquals(wornEffect, pawn.health.hediffSet.GetFirstHediffOfDef(effect)));
                    string activeTip = wornEffect.TipStringExtra;
                    var decay = DefDatabase<StatDef>.GetNamed(SSCNaturalDecayStats.CorruptionDefName);
                    string half = decay.Worker.ValueToString(.5f, false, ToStringNumberSense.Factor);
                    var rows = HediffStatsUtility.SpecialDisplayStats(wornEffect.CurStage, wornEffect).ToList();
                    Require(rows.Single(row => row.LabelCap == decay.LabelCap).ValueString == half, activeTip);
                    Require(wornEffect.SpecialDisplayStats(StatRequest.For(pawn)).Single(row => row.LabelCap == decay.LabelCap).ValueString == half);
                    Require(activeTip.Contains("10%") && activeTip.Contains(half) &&
                        activeTip.Contains("SSC_Collar_BreakdownAllowed".Translate().ToString()), activeTip);
                    Near(1f, SSCNaturalDecayStats.CorruptionFactorFor(pawn));
                    var restored = RoundTripApparel(pawn, effect);
                    Near(1f, SSCNaturalDecayStats.CorruptionFactorFor(restored));
                    Near(0f, SSCNaturalDecayStats.HypnosisFactorFor(restored));
                    Require(SSCAbilityToggleUtility.GetEnabled(restored, CompSSCCrystalCollar.Breakdown));
                    // 同 Def、同设置可复用阶段。只切换原件，读档所得的另一件仍应保持自己的倍率。
                    var restoredEffect = restored.health.hediffSet.GetFirstHediffOfDef(effect);
                    Require(ReferenceEquals(wornEffect.CurStage, restoredEffect.CurStage));
                    // 读档后的装备引用已经恢复，按最终身份清除旧佩戴状态，不改写实物设置。
                    AttachToggleTraining(restored).pawnIdentity = PawnIdentity.Master;
                    CompSSCApparelHediff.RefreshEligibility(restored);
                    Require(!restored.health.hediffSet.HasHediff(effect));
                    Require(CompSSCCrystalCollar.WornBy(restored).ActiveHypnosis);
                    AttachToggleTraining(restored).pawnIdentity = PawnIdentity.Slave;
                    CompSSCApparelHediff.RefreshEligibility(restored);
                    SetCollarToggle(pawn, maintenance, true);
                    Near(0f, SSCNaturalDecayStats.CorruptionFactorFor(pawn));
                    Near(1f, SSCNaturalDecayStats.CorruptionFactorFor(restored));
                    SetCollarToggle(pawn, maintenance, false);

                    var previous = SSCAbilityToggleUtility.GetView(pawn, hypnosis).Context;
                    holder.Remove(collar);
                    Require(holder.TryAdd(collar, false));
                    Require(!SSCAbilityToggleUtility.TrySet(pawn, hypnosis, false, previous, out _));
                    previous = SSCAbilityToggleUtility.GetView(pawn, hypnosis).Context;
                    Require(SSCPersonalityRuntimeUtility.TryBeginMutation(pawn, out var mutation));
                    mutation.Dispose();
                    Require(!SSCAbilityToggleUtility.TrySet(pawn, hypnosis, false, previous, out _));
                    holder.Remove(collar);

                    var next = HypnosisTestPrisoner();
                    next.apparel = new Pawn_ApparelTracker(next);
                    Require(next.apparel.GetDirectlyHeldThings().TryAdd(collar, false));
                    Require(SSCAbilityToggleUtility.GetEnabled(next, CompSSCCrystalCollar.Breakdown));
                    Near(.5f, SSCNaturalDecayStats.CorruptionFactorFor(next));
                    Near(0f, SSCNaturalDecayStats.HypnosisFactorFor(next));
                    // 人格交接结束时按最终身份清除穿戴状态，保留项圈上的主动催眠选择。
                    Require(SSCPersonalityRuntimeUtility.TryBeginMutation(next, out var swap));
                    AttachToggleTraining(next).pawnIdentity = PawnIdentity.Master;
                    swap.Dispose();
                    Require(!next.health.hediffSet.HasHediff(effect));
                    Require(SSCAbilityToggleUtility.GetEnabled(next, hypnosis));
                    Near(1f, SSCNaturalDecayStats.HypnosisFactorFor(next));
                    TickMeditationHediffs(next, delta: 2000);
                    Require(SSCCorruptionGelEffectUtility.Find(next) == null);
                    Require(!SSCAbilityToggleUtility.GetView(next, hypnosis).Active);
                }
                finally
                {
                    harmony.Unpatch(stats, display);
                    flesh.SetValue(human.race, previousFlesh);
                    AccessTools.DeclaredMethod(typeof(DefDatabase<ThingDef>), "Remove").Invoke(null, new object[] { collar.def });
                }
            }));
    }
}
