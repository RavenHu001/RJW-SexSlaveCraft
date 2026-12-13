using System.Xml;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using SexSlaveCraft;
using Verse;

internal static partial class Program
{
    // 沿用凝胶分区的原生角色、身份和需求。隔离研究进度、殖民地和世界，直接读取项目 XML。
    private static void ConversionProjectTests(string repo)
    {
        var scope = new Harmony("ssc.tests.crystal.conversion");
        var game = Current.Game;
        var previousResearch = game.researchManager;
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
            difficulty.unwaveringPrisoners = true;
            var research = new ResearchProjectDef { defName = "SSC_RES_CorruptionCrystalPrecisionControl", baseCost = 2500 };
            DefDatabase<ResearchProjectDef>.Add(research);
            var xml = new XmlDocument();
            xml.Load(Path.Combine(repo, "1.7/Defs/SSCConversionProjects.xml"));
            foreach (XmlNode node in xml.DocumentElement.SelectNodes("SexSlaveCraft.SSCConversionProjectDef"))
                DefDatabase<SSCConversionProjectDef>.Add(DirectXmlToObject.ObjectFromXml<SSCConversionProjectDef>(node, false));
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

            Check("conversion draft replaces a tier, removes a project and cannot follow another occupant or personality", () =>
            {
                var p = Member(GuestStatus.Prisoner);
                var need = GelUseNeed(p);
                need.SetCorruption(.35f);
                p.guest.will = 4f;
                // 直接登记测试地图与所有权，绕开图形和电网初始化。用真实的 Building_Enterable 容器
                // 区分“等待入舱”和“已经休眠”，无电无料也必须允许试选。
                // 最小地图没有渲染资源和整图物品通知服务。只隔离通知，保留容器存取、持有关系和休眠查询。
                foreach (string method in new[] { "NotifyAdded", "NotifyRemoved" })
                    scope.Patch(AccessTools.Method(typeof(ThingOwner), method, new[] { typeof(Thing) }),
                        prefix: new HarmonyMethod(typeof(Program), nameof(Skip)));
                var pod = new Building_SSCConversionPod { def = Bare<ThingDef>() };
                // 完整宿主还装有手术分区的玩家阵营入口，按当前实际返回值给舱体设置所有权。
                AccessTools.Field(typeof(Thing), "factionInt").SetValue(pod, Faction.OfPlayer);
                AccessTools.Field(typeof(Thing), "mapIndexOrState").SetValue(pod, (sbyte)0);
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

            Check("conversion leaves unset colonist values alone and rejects a stale combined quote before writing", () =>
            {
                var p = Member(GuestStatus.Guest);
                Require(p.IsColonist && !SSCConversionUtility.TryQuote(p, new[] { will }, out _, out _));
                Require(p.guest.will == -1f && p.guest.resistance == -1f);
                p.guest.will = 9f;
                p.guest.resistance = 5f;
                Require(SSCConversionUtility.TryQuote(p, new[] { will, resistance }, out var quote, out _));
                Release(p);
                // 两项仍可选，但抵抗已与报价不同，不能先清掉意志再发现后一项失效。
                p.guest.resistance = 3f;
                Require(!SSCConversionUtility.ApplyProjects(p, quote) && p.guest.will == 9f && p.guest.resistance == 3f);
                p.guest.resistance = 0f;
                Require(!SSCConversionUtility.ApplyProjects(p, quote) && p.guest.will == 9f);
                p.guest.resistance = 5f;
                Require(SSCConversionUtility.ApplyProjects(p, quote));
                Require(p.guest.will == 0 && p.guest.resistance == 0);
            });
        }
        finally
        {
            scope.UnpatchAll(scope.Id);
            difficulty.unwaveringPrisoners = previousLoyalty;
            game.researchManager = previousResearch;
            maps.SetValue(game, previousMaps);
            game.World = previousWorld;
        }
    }
}
