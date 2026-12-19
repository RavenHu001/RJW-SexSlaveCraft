using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using SexSlaveCraft;
using System.Xml;
using Verse;
using Verse.AI;
using static SexSlaveCraft.DesireBeastControlUtility;

internal static partial class Program
{
    // 原版 XML、Harmony 目标签名和控制器归属。宿主不运行地图寻路或绘制操作界面。
    private static void DesireBeastTests(string repo)
    {
        var game = Current.Game;
        var previousWorld = game.World;
        var previousQuests = game.questManager;
        var maps = AccessTools.Field(typeof(Game), "maps");
        var previousMaps = maps.GetValue(game);
        var currentMap = AccessTools.Field(typeof(Game), "currentMapIndex");
        var previousIndex = currentMap.GetValue(game);
        var previousDef = DesireBeastDefOf.SSC_Hediff_DesireBeast;
        var patches = new Harmony("ssc.tests.desirebeasts");
        try
        {
            game.World = Bare<World>();
            game.questManager = new QuestManager();
            game.World.factionManager = new FactionManager();
            var colony = new Faction { def = new FactionDef { defName = "DesireBeastColony", isPlayer = true } };
            AccessTools.Field(typeof(FactionManager), "ofPlayer").SetValue(game.World.factionManager, colony);
            var map = new Map();
            maps.SetValue(game, new List<Map> { map });
            currentMap.SetValue(game, (sbyte)0);
            map.pawnDestinationReservationManager = new PawnDestinationReservationManager();
            T Read<T>(string folder) where T : Def
            {
                var doc = new XmlDocument();
                doc.Load(Path.Combine(repo, "1.7/Defs", folder, "SSC_DesireBeast.xml"));
                return DirectXmlToObject.ObjectFromXml<T>(doc.DocumentElement.SelectSingleNode(typeof(T).Name), false);
            }

            Pawn Member(Intelligence intelligence = Intelligence.Animal)
            {
                var p = NewPawn();
                p.def = Bare<ThingDef>();
                p.def.defName = "TestBeast";
                p.def.category = ThingCategory.Pawn;
                p.def.size = IntVec2.One;
                p.mindState = new Pawn_MindState(p);
                p.jobs = new Pawn_JobTracker(p);
                p.inventory = new Pawn_InventoryTracker(p);
                p.def.race = new RaceProperties { intelligence = intelligence, body = human.race.body,
                    roamMtbDays = 2f };
                AccessTools.Field(typeof(RaceProperties), "fleshType").SetValue(p.RaceProps, new FleshTypeDef { isOrganic = true });
                AccessTools.Field(typeof(Thing), "mapIndexOrState").SetValue(p, (sbyte)0);
                AccessTools.Field(typeof(Thing), "factionInt").SetValue(p, colony);
                return p;
            }

            Check("欲兽原型：载入实际控制补丁和动物待命树", () =>
            {
                foreach (var type in new[] { typeof(DesireBeastOrders), typeof(DesireBeastDraftChanged),
                    typeof(DesireBeastFence), typeof(DesireBeastDraftGizmo), typeof(DesireBeastGroupMove),
                    typeof(DesireBeastPath), typeof(DesireBeastOrderedJob), typeof(DesireBeastFactionChanged),
                    typeof(DesireBeastMenuContext), typeof(DesireBeastMenuProviders), typeof(DesireBeastAttack),
                    typeof(DesireBeastMeleeGizmo), typeof(DesireBeastQueuedJob), typeof(DesireBeastJobStart) })
                    patches.CreateClassProcessor(type).Patch();
                var tree = Read<ThinkTreeDef>("ThinkTreeDefs");
                Require(tree.thinkRoot is ThinkNode_ConditionalDesireBeastDrafted);
                Require(tree.thinkRoot.DeepCopy(false).subNodes.Count == 1);
            });
            Check("欲兽原型：仅我方授权，撤销保留原有控制器", () =>
            {
                var def = Read<HediffDef>("HediffDefs");
                DesireBeastDefOf.SSC_Hediff_DesireBeast = def;
                var pawn = Member();
                Require(Owned(pawn));
                Require(!DesireBeastPath.ShouldDraw(pawn) && !new DesireBeastOrders.Selection(pawn).Valid);
                var mark = (Hediff_DesireBeast)HediffMaker.MakeHediff(def, pawn);
                pawn.health.hediffSet.hediffs.Add(mark);
                mark.PostAdd(null);
                Near(.01f, mark.Severity);
                Require(!mark.ShouldRemove && pawn.drafter != null && !pawn.Drafted && !pawn.CanTakeOrder);
                var controller = pawn.drafter;
                EnsureController(mark);
                Require(controller == pawn.drafter && FindOn(pawn) == mark);
                Require(Available(pawn) && pawn.FenceBlocked && DesireBeastPath.ShouldDraw(pawn));
                var ordinary = new DesireBeastOrders.Selection(pawn);
                Require(ordinary.Valid && !ordinary.WasDrafted);
                controller.Drafted = true;
                var selected = new DesireBeastOrders.Selection(pawn);
                Require(!ordinary.Valid && selected.Valid && !pawn.FenceBlocked && !pawn.CanTakeOrder);
                Require(DesireBeastPath.ShouldDraw(pawn));
                controller.Drafted = false;
                Require(pawn.FenceBlocked && !selected.Valid && !ordinary.Valid);
                controller.Drafted = true;
                Require(!selected.Valid && new DesireBeastOrders.Selection(pawn).Valid);
                controller.Drafted = false;
                AccessTools.Field(typeof(Thing), "factionInt").SetValue(pawn, null);
                Require(!Owned(pawn) && FindOn(pawn) == mark &&
                    !DesireBeastPath.ShouldDraw(pawn) && !new DesireBeastOrders.Selection(pawn).Valid);
                pawn.health.hediffSet.hediffs.Remove(mark);
                mark.PostRemoved();
                Require(pawn.drafter == null);
                var external = Member();
                var other = external.drafter = new Pawn_DraftController(external);
                var added = (Hediff_DesireBeast)HediffMaker.MakeHediff(def, external);
                added.PostAdd(null);
                added.PostRemoved();
                Require(external.drafter == other);
            });
            Check("欲兽沿用原版菜单：征召状态决定移动、攻击和搬运，保留救援、俘虏及混选过滤", () =>
            {
                var pawn = Member();
                var mark = (Hediff_DesireBeast)HediffMaker.MakeHediff(DesireBeastDefOf.SSC_Hediff_DesireBeast, pawn);
                pawn.health.hediffSet.hediffs.Add(mark);
                mark.PostAdd(null);
                var context = Bare<FloatMenuContext>();
                context.map = map;
                context.allSelectedPawns = new List<Pawn> { pawn };
                var previousProvider = FloatMenuMakerMap.currentProvider;
                void Expect(FloatMenuOptionProvider provider, bool expected)
                {
                    FloatMenuMakerMap.currentProvider = provider;
                    Require(context.ValidSelectedPawns.Contains(pawn) == expected);
                    Require((context.FirstSelectedPawn == pawn) == expected);
                }
                try
                {
                    foreach (bool drafted in new[] { false, true })
                    {
                        pawn.drafter.Drafted = drafted;
                        var team = new DesireBeastOrders.Group(new(pawn));
                        DesireBeastOrders.DuringCommand(team, () =>
                        {
                            DesireBeastOrders.NoteRoster(context.allSelectedPawns);
                            Expect(new FloatMenuOptionProvider_DraftedMove(), drafted);
                            Expect(new FloatMenuOptionProvider_DraftedAttack(), drafted);
                            Expect(new FloatMenuOptionProvider_SSCDesireBeast(), !drafted);
                            Expect(new FloatMenuOptionProvider_RescuePawn(), true);
                            Expect(new FloatMenuOptionProvider_CapturePawn(), true);
                            Expect(new FloatMenuOptionProvider_WorkGivers(), false);
                            if (drafted) Require(!FloatMenuUtility.UseRangedAttack(pawn));
                        });
                    }
                    // 两名成员都需要显式肉体类型，避免精简宿主把未初始化的肉体类型视为机械体。
                    var other = Member(Intelligence.Humanlike);
                    var unmarked = Member();
                    Require(!other.RaceProps.IsMechanoid && other.CanTakeOrder);
                    context.allSelectedPawns = new List<Pawn> { other };
                    FloatMenuMakerMap.currentProvider = new FloatMenuOptionProvider_DraftedMove();
                    DesireBeastOrders.DuringCommand(new(new(pawn)), () =>
                    {
                        DesireBeastMenuContext.RestoreParticipants(context, new() { other, unmarked, pawn });
                        Require(context.allSelectedPawns.SequenceEqual(new[] { other, pawn }));
                        Require(context.ValidSelectedPawns.Single() == pawn && context.FirstSelectedPawn == pawn);
                        FloatMenuMakerMap.currentProvider = new FloatMenuOptionProvider_WorkGivers();
                        Require(context.ValidSelectedPawns.Single() == other && context.FirstSelectedPawn == other);
                    });
                    Require(!DesireBeastOrders.CheckingCommand);
                }
                finally { FloatMenuMakerMap.currentProvider = previousProvider; }
            });
            (Pawn pawn, Hediff_DesireBeast mark) Marked()
            {
                var a = Member();
                var mark = (Hediff_DesireBeast)HediffMaker.MakeHediff(DesireBeastDefOf.SSC_Hediff_DesireBeast, a);
                a.health.hediffSet.hediffs.Add(mark);
                mark.PostAdd(null);
                return (a, mark);
            }
            var canOrder = AccessTools.MethodDelegate<Func<Pawn, bool>>(
                AccessTools.Method(typeof(PawnAttackGizmoUtility), "CanOrderPlayerPawn"));
            Check("欲兽混选近战：殖民者或欲兽作为代表均能指挥全组，已失效成员不再参与", () =>
            {
                var (a, _) = Marked();
                var (b, _) = Marked();
                var human = Member(Intelligence.Humanlike);
                human.drafter = new Pawn_DraftController(human);
                human.drafter.Drafted = a.drafter.Drafted = b.drafter.Drafted = true;
                var members = new List<object> { human, a, b };
                foreach (var representative in new[] { human, a })
                {
                    members.Remove(representative);
                    members.Insert(0, representative);
                    var cmd = Bare<Command_Target>();
                    int hits = 0;
                    cmd.action = _ => hits = members.Cast<Pawn>().Count(canOrder);
                    DesireBeastMeleeGizmo.Bind(cmd, members);
                    cmd.action(default);
                    Require(hits == 1, "其他目标按钮不应获得近战权限");
                    DesireBeastMeleeGizmo.Register(cmd);
                    DesireBeastMeleeGizmo.Bind(cmd, members);
                    cmd.action(default);
                    Require(hits == 3 && !canOrder(a) && !DesireBeastOrders.CheckingCommand);
                    b.drafter.Drafted = false;
                    b.drafter.Drafted = true;
                    cmd.action(default);
                    Require(hits == 2);
                }
            });
            Check("欲兽混选菜单：仅过滤失效成员，单选旧菜单不可复用", () =>
            {
                var (a, _) = Marked();
                var (b, _) = Marked();
                var human = Member(Intelligence.Humanlike);
                human.drafter = new Pawn_DraftController(human);
                human.drafter.Drafted = a.drafter.Drafted = b.drafter.Drafted = true;
                var members = new List<Pawn>{ a, b, human };
                var context = Bare<FloatMenuContext>();
                context.allSelectedPawns = members;
                context.map = map;
                var option = Bare<FloatMenuOption>();
                int accepted = 0;
                option.action = () =>
                {
                    Require(!DesireBeastGroupMove.Capture(null, a));
                    Require(FloatMenuUtility.GetMeleeAttackAction(a, LocalTargetInfo.Invalid, out _) == null);
                    accepted = members.Count(canOrder);
                };
                DesireBeastOrders.Prefix(members, out var previous);
                try { DesireBeastOrders.Postfix(new() { option }, context); }
                finally { DesireBeastOrders.Finalizer(previous); }
                a.drafter.Drafted = false;
                a.drafter.Drafted = true;
                option.action();
                Require(accepted == 2);
                b.drafter.Drafted = false;
                option.action();
                Require(accepted == 1 && !DesireBeastOrders.CheckingCommand);
                context.allSelectedPawns = new() { a };
                option.action = () => accepted++;
                DesireBeastOrders.Prefix(context.allSelectedPawns, out previous);
                try { DesireBeastOrders.Postfix(new() { option }, context); }
                finally { DesireBeastOrders.Finalizer(previous); }
                a.drafter.Drafted = false;
                a.drafter.Drafted = true;
                option.action();
                Require(accepted == 1);
            });
            Check("欲兽被牵引后在原版出队前撤销手动工作，保留非 SSC 工作", () =>
            {
                var (a, mark) = Marked();
                map.reservationManager = new ReservationManager(map);
                map.enrouteManager = new EnrouteManager(map);
                map.physicalInteractionReservationManager = new PhysicalInteractionReservationManager();
                map.attackTargetReservationManager = new AttackTargetReservationManager(map);
                var q = Bare<Job>();
                q.def = new JobDef { defName = "HaulToCell" };
                q.loadID = 423;
                q.playerForced = true;
                a.jobs.jobQueue.EnqueueLast(q);
                var team = new DesireBeastOrders.Group(new(a));
                DesireBeastOrders.DuringCommand(team, () => DesireBeastOrders.TrackOrder(a, q));
                var unrelated = Bare<Job>();
                unrelated.def = new JobDef();
                unrelated.loadID = 424;
                a.jobs.jobQueue.EnqueueLast(unrelated);
                // 精简宿主无图形资源，未初始化追踪器的 ropedTo.Cell 为有效地图原点。
                a.roping = Bare<Pawn_RopeTracker>();
                Require(a.roping.IsRoped && !Available(a) && !team.First.Valid);
                var issued = new ThinkNode_QueuedJob().TryIssueJobPackage(a, default);
                Require(issued.Job == unrelated && a.jobs.jobQueue.Count == 0);
                // 若牵引恰好发生在原版出队与 StartJob 之间，也不能执行旧工作。
                a.roping = null;
                var later = Bare<Job>();
                later.def = new JobDef { defName = "HaulToCell" };
                later.loadID = 425;
                later.playerForced = true;
                a.jobs.jobQueue.EnqueueLast(later);
                DesireBeastOrders.DuringCommand(team, () => DesireBeastOrders.TrackOrder(a, later));
                var next = new ThinkNode_QueuedJob().TryIssueJobPackage(a, default);
                Require(next.Job == later && next.FromQueue);
                a.roping = Bare<Pawn_RopeTracker>();
                a.jobs.StartJob(next.Job, fromQueue: next.FromQueue);
                Require(a.CurJob == null && !mark.Orders.HasOrders);
            });
            Check("欲兽日常指挥：围栏只在查询、接单和执行中放行，完成后保持未征召", () =>
            {
                var pawn = Member();
                var mark = (Hediff_DesireBeast)HediffMaker.MakeHediff(DesireBeastDefOf.SSC_Hediff_DesireBeast, pawn);
                pawn.health.hediffSet.hediffs.Add(mark);
                mark.PostAdd(null);
                var selection = new DesireBeastOrders.Selection(pawn);
                var team = new DesireBeastOrders.Group(selection);
                Require(selection.Valid && pawn.FenceBlocked);
                DesireBeastOrders.DuringCommand(team, () => Require(!pawn.FenceBlocked));
                Require(pawn.FenceBlocked && !pawn.Drafted);
                var haul = Bare<Job>();
                haul.def = new JobDef();
                haul.loadID = 106;
                haul.playerForced = true;
                pawn.jobs.curJob = haul;
                DesireBeastOrders.TrackOrder(pawn, haul);
                Require(!mark.Orders.Contains(pawn.CurJob) && pawn.FenceBlocked);
                DesireBeastOrders.DuringCommand(team, () => DesireBeastOrders.TrackOrder(pawn, haul));
                Require(mark.Orders.Contains(pawn.CurJob) && !pawn.FenceBlocked && !pawn.Drafted);
                pawn.jobs.curJob = null;
                Require(!mark.Orders.Contains(pawn.CurJob) && pawn.FenceBlocked && !pawn.Drafted);
                pawn.health.hediffSet.hediffs.Remove(mark);
                mark.PostRemoved();
                Require(!selection.Valid && !DesireBeastPath.ShouldDraw(pawn));
            });
        }
        finally
        {
            patches.UnpatchAll(patches.Id);
            DesireBeastDefOf.SSC_Hediff_DesireBeast = previousDef;
            maps.SetValue(game, previousMaps);
            currentMap.SetValue(game, previousIndex);
            game.World = previousWorld;
            game.questManager = previousQuests;
        }
    }
}
