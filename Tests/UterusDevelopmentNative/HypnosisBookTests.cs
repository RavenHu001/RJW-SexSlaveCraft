// AI 辅助生成：原版书籍 Def 继承、品质生成、详情与实际阅读结算。
using System.Xml;
using HarmonyLib;
using RimWorld;
using SexSlaveCraft;
using Verse;
using Verse.Grammar;

internal static partial class Program
{
    private static void HypnosisBookTests(string repo, Harmony harmony)
    {
        Check("native hypnosis book applies the displayed quality rate and stacks with gel", () =>
        {
            var tickManager = Find.TickManager;
            int oldStartTick = tickManager.gameStartAbsTick;
            var oldReadingSpeed = StatDefOf.ReadingSpeed;
            var oldHitPoints = StatDefOf.MaxHitPoints;
            var oldImages = RulePackDefOf.TalelessImages;
            var oldDescription = RulePackDefOf.ArtDescriptionRoot_Taleless;
            var oldArtUtility = RulePackDefOf.ArtDescriptionUtility_Global;
            var oldGlobalUtility = RulePackDefOf.GlobalUtility;
            var fixtureDefsWithoutComps = DefDatabase<ThingDef>.AllDefsListForReading.Where(def => def.comps == null).ToList();
            var author = AccessTools.Method(typeof(TaleData_Pawn), nameof(TaleData_Pawn.GenerateRandom));
            var authorRules = AccessTools.Method(typeof(TaleData_Pawn), nameof(TaleData_Pawn.GetRules),
                new[] { typeof(string), typeof(Dictionary<string, string>) });
            var authorBoundary = new HarmonyMethod(typeof(Program), nameof(BookAuthorBoundary));
            var ruleBoundary = new HarmonyMethod(typeof(Program), nameof(BookAuthorRulesBoundary));
            // 独立宿主用空作者上下文，保留实际规则包的原版随机生成和语法解析。
            harmony.Patch(author, prefix: authorBoundary);
            harmony.Patch(authorRules, prefix: ruleBoundary);
            try
            {
                // 随机书池遍历所有 ThingDef，补齐未运行构造器的宿主夹具默认组件列表。
                foreach (var fixtureDef in fixtureDefsWithoutComps) fixtureDef.comps = new();
                tickManager.gameStartAbsTick = GenDate.TicksPerYear * 12;
                StatDefOf.ReadingSpeed = GelIngestionStat("ReadingSpeed", .8f);
                StatDefOf.MaxHitPoints = GelIngestionStat("MaxHitPoints", 60f);
                var emptyRules = new RulePackDef { defName = "HypnosisBookFixtureRules" };
                RulePackDefOf.TalelessImages = emptyRules;
                RulePackDefOf.ArtDescriptionRoot_Taleless = emptyRules;
                RulePackDefOf.ArtDescriptionUtility_Global = emptyRules;
                RulePackDefOf.GlobalUtility = emptyRules;
                var def = LoadHypnosisBookDef(repo, harmony);
                Equal(typeof(Graphic_SSCHypnosisBookOpen), def.GetCompProperties<CompProperties_Book>().openGraphic.graphicClass);

                var normalBook = BookUtility.MakeBook(ArtGenerationContext.Outsider);
                Require(ReferenceEquals(def, normalBook.def));
                normalBook.GetComp<CompQuality>().SetQuality(QualityCategory.Normal, ArtGenerationContext.Outsider);
                Near(BookUtility.GetNovelJoyFactorForQuality(QualityCategory.Normal), normalBook.JoyFactor);
                Require(!string.IsNullOrWhiteSpace(normalBook.Title) && !string.IsNullOrWhiteSpace(normalBook.FlavorUI));
                var normalReader = GelConsumer();
                Require(normalBook.ProvidesOutcome(normalReader));
                Require(normalBook.DescriptionDetailed.Contains("+12%/h"));
                Require(SSCCorruptionGelEffectUtility.Find(normalReader) == null);
                normalBook.OnBookReadTick(normalReader, 1250, 1f);
                normalBook.OnBookReadTick(normalReader, 1875, 1f);
                Near(.12f, SSCCorruptionGelEffectUtility.Find(normalReader).Severity);

                var legendaryBook = BookUtility.MakeBook(def, ArtGenerationContext.Outsider);
                legendaryBook.GetComp<CompQuality>().SetQuality(QualityCategory.Legendary, ArtGenerationContext.Outsider);
                var legendaryReader = GelConsumer();
                GelDose(legendaryReader);
                GelDose(legendaryReader);
                var shared = SSCCorruptionGelEffectUtility.Find(legendaryReader);
                Require(legendaryBook.DescriptionDetailed.Contains("+24%/h"));
                legendaryBook.OnBookReadTick(legendaryReader, 2500, 1.2f);
                Near(.9304f, shared.Severity);
                legendaryBook.OnBookReadTick(legendaryReader, 1000, 1f);
                Near(1f, shared.Severity);
                Equal(1, legendaryReader.health.hediffSet.hediffs.Count(h => h.def == shared.def));
                Require(ReferenceEquals(shared, SSCCorruptionGelEffectUtility.Find(legendaryReader)));
            }
            finally
            {
                harmony.Unpatch(author, authorBoundary.method);
                harmony.Unpatch(authorRules, ruleBoundary.method);
                tickManager.gameStartAbsTick = oldStartTick;
                StatDefOf.ReadingSpeed = oldReadingSpeed;
                StatDefOf.MaxHitPoints = oldHitPoints;
                RulePackDefOf.TalelessImages = oldImages;
                RulePackDefOf.ArtDescriptionRoot_Taleless = oldDescription;
                RulePackDefOf.ArtDescriptionUtility_Global = oldArtUtility;
                RulePackDefOf.GlobalUtility = oldGlobalUtility;
                foreach (var fixtureDef in fixtureDefsWithoutComps) fixtureDef.comps = null;
            }
        });
    }

    private static ThingDef LoadHypnosisBookDef(string repo, Harmony harmony)
    {
        var authored = new XmlDocument();
        authored.Load(Path.Combine(repo, "1.7/Defs/Books/SSC_HypnosisBook.xml"));
        var core = new XmlDocument();
        var gameRoot = Path.GetDirectoryName(typeof(Book).Assembly.Location);
        core.Load(Path.Combine(gameRoot, "Data/Core/Defs/Books/BookDefs.xml"));
        if (DefDatabase<ThingCategoryDef>.GetNamedSilentFail("Books") == null)
        {
            var books = Bare<ThingCategoryDef>();
            books.defName = "Books";
            DefDatabase<ThingCategoryDef>.Add(books);
        }
        foreach (string stat in new[] { "DeteriorationRate", "Mass", "Flammability", "Beauty", "MarketValue" })
            GelIngestionStat(stat, 0f);
        foreach (XmlNode rule in authored.SelectNodes("/Defs/RulePackDef"))
            DefDatabase<RulePackDef>.Add(DirectXmlToObject.ObjectFromXml<RulePackDef>(rule, false));

        var bookNode = authored.SelectSingleNode("/Defs/ThingDef");
        var ctor = AccessTools.Constructor(typeof(ThingDef));
        var ctorBoundary = new HarmonyMethod(typeof(Program), nameof(BookDefWithoutGraphics));
        var queue = AccessTools.Method(typeof(LongEventHandler), nameof(LongEventHandler.ExecuteWhenFinished));
        var graphicBoundary = new HarmonyMethod(typeof(Program), nameof(SkipBookGraphicLoad));
        XmlInheritance.Clear();
        harmony.Patch(ctor, prefix: ctorBoundary);
        harmony.Patch(queue, prefix: graphicBoundary);
        try
        {
            XmlInheritance.TryRegister(core.SelectSingleNode("/Defs/ThingDef[@Name='BookBase']"), null);
            XmlInheritance.TryRegister(bookNode, null);
            XmlInheritance.Resolve();
            var def = DirectXmlToObject.ObjectFromXml<ThingDef>(bookNode, true);
            DefDatabase<ThingDef>.Add(def);
            DirectXmlCrossRefLoader.ResolveAllWantedCrossReferences(FailMode.LogErrors);
            Require(errors.Count == 0, string.Join('\n', errors));
            return def;
        }
        finally
        {
            XmlInheritance.Clear();
            harmony.Unpatch(ctor, ctorBoundary.method);
            harmony.Unpatch(queue, graphicBoundary.method);
        }
    }

    private static bool BookDefWithoutGraphics(ThingDef __instance)
    {
        __instance.comps = new();
        __instance.virtualDefs = new();
        __instance.startingHpRange = new FloatRange(1, 1);
        __instance.destroyable = true;
        return false;
    }

    private static bool SkipBookGraphicLoad(Action __0)
        => __0.Target is not ThingDef { defName: "SSC_HypnosisBook" };

    private static bool BookAuthorBoundary(ref TaleData_Pawn __result)
    {
        __result = new TaleData_Pawn();
        return false;
    }

    private static bool BookAuthorRulesBoundary(ref IEnumerable<Rule> __result)
    {
        __result = Enumerable.Empty<Rule>();
        return false;
    }
}
