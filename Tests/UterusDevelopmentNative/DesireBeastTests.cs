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
    private static float shapeAimFactor;

    // 保留原版送回奴隶床菜单、目标筛选、无床禁用和 Job 创建。宿主没有有效的
    // 房间、寻路和教学界面，只给明确按奴隶身份查床的请求返回当前测试床位。
    private static Building_Bed beastSlaveBed;
    private static bool FindBeastSlaveBed(GuestStatus? guestStatus, ref Building_Bed __result)
    {
        Require(guestStatus == GuestStatus.Slave);
        __result = beastSlaveBed;
        return false;
    }

    private static bool QueueBeastRescue(Pawn ___pawn, Job job, ref bool __result)
    {
        job.playerForced = true;
        ___pawn.jobs.jobQueue.EnqueueLast(job);
        __result = true;
        return false;
    }

    // 保留原版 EndCurrentJob 的预约清理和丢下携带物的决定。无图形宿主没有落点
    // 网格及下一轮 AI，故只隔离最后的地图放置与重新找工作。
    private static Thing beastDropRequest;
    private static bool RecordBeastDrop(Thing __0, ThingPlaceMode __3, ref bool __result)
    {
        Require(__3 == ThingPlaceMode.Near);
        beastDropRequest = __0;
        // 无地图时只确认向原版请求放下的对象，不伪造一个已经生成在地图上的物品。
        __result = false;
        return false;
    }
    private static void StopAfterBeastCleanup(ref bool startNewJob) => startNewJob = false;

    // 模拟其他模组已把年龄推进速度减半。只在兼容性用例内安装，并先于 SSC 执行。
    private static void HalfAgingRate(ref float __result) => __result *= .5f;

    private static bool SimulateAimedWarmup(Verb_CastAbility __instance, LocalTargetInfo castTarg, ref bool __result)
    {
        if (__instance is not Verb_ShapeDesireBeast) return true;
        int ticks = (__instance.WarmupTime * shapeAimFactor).SecondsToTicks();
        __instance.ability.pawn.stances.SetStance(new Stance_Warmup(ticks, castTarg, __instance));
        __result = true;
        return false;
    }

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
        var previousSkill = DesireBeastDefOf.SSC_ShapeDesireBeast;
        var previousMaster = SSCDefOf.SSC_Hediff_MasterProgression;
        var previousStats = (StatDefOf.ArmorRating_Sharp, StatDefOf.ArmorRating_Blunt, StatDefOf.ArmorRating_Heat,
            StatDefOf.MeleeDamageFactor, StatDefOf.IncomingDamageFactor, StatDefOf.CarryingCapacity);
        var oldCold = DefDatabase<StatDef>.GetNamedSilentFail("ComfyTemperatureMin");
        bool oldColdCache = oldCold?.cacheable ?? false;
        var startTick = Find.TickManager.TicksGame;
        var previousContact = skillContactAllowed;
        var previousSkillPawns = skillPawns.ToArray();
        var patches = new Harmony("ssc.tests.desirebeasts");
        try
        {
            game.World = Bare<World>();
            game.World.worldPawns = new WorldPawns();
            game.questManager = new QuestManager();
            game.World.factionManager = new FactionManager();
            var colony = new Faction { def = new FactionDef { defName = "DesireBeastColony", isPlayer = true } };
            AccessTools.Field(typeof(FactionManager), "ofPlayer").SetValue(game.World.factionManager, colony);
            var map = new Map();
            maps.SetValue(game, new List<Map> { map });
            currentMap.SetValue(game, (sbyte)0);
            map.pawnDestinationReservationManager = new PawnDestinationReservationManager();
            // 配种即时派单回退与普通工作撤销都会进入原版 QueuedJob.Cleanup。
            map.reservationManager = new ReservationManager(map);
            map.enrouteManager = new EnrouteManager(map);
            map.physicalInteractionReservationManager = new PhysicalInteractionReservationManager();
            map.attackTargetReservationManager = new AttackTargetReservationManager(map);
            // 独立宿主不加载完整 Core 和 RJW 数据库。只提供真实阶段 XML 所引用的目标，
            // 仍由 DirectXmlCrossRefLoader 解析引用，属性读取走游戏的 HediffStatsUtility。
            StatDef Stat(string name)
            {
                var stat = DefDatabase<StatDef>.GetNamedSilentFail(name);
                if (stat == null) DefDatabase<StatDef>.Add(stat = new StatDef { defName = name });
                return stat;
            }
            StatDefOf.ArmorRating_Sharp = Stat("ArmorRating_Sharp");
            StatDefOf.ArmorRating_Blunt = Stat("ArmorRating_Blunt");
            StatDefOf.ArmorRating_Heat = Stat("ArmorRating_Heat");
            StatDefOf.MeleeDamageFactor = Stat("MeleeDamageFactor");
            StatDefOf.IncomingDamageFactor = Stat("IncomingDamageFactor");
            StatDefOf.CarryingCapacity = Stat("CarryingCapacity");
            foreach (string name in new[] { "InjuryHealingFactor", "SexFrequency", "ComfyTemperatureMin",
                         "ComfyTemperatureMax", "ToxicResistance", "Wildness" }) Stat(name);
            // 模拟 Core 在加载 Def 时即声明舒适温度可缓存。测试必须在首次查询前设置，
            // 否则 StatWorker 没有建立短期缓存，验证跨档清理会得到假阳性。
            Stat("ComfyTemperatureMin").cacheable = true;
            foreach (string name in new[] { "Consciousness", "Moving", "Manipulation", "Sight", "Hearing",
                         "Breathing", "BloodPumping", "BloodFiltration", "Metabolism", "Eating" })
                if (DefDatabase<PawnCapacityDef>.GetNamedSilentFail(name) == null)
                    DefDatabase<PawnCapacityDef>.Add(new PawnCapacityDef { defName = name });
            foreach (var (name, rank) in new[] { ("None", 0), ("Intermediate", 20), ("Advanced", 30) })
                if (DefDatabase<TrainabilityDef>.GetNamedSilentFail(name) == null)
                    DefDatabase<TrainabilityDef>.Add(new TrainabilityDef { defName = name, intelligenceOrder = rank });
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
                // RJW 在判断成熟资格前会按肉体类型和尸体分类识别机械种族。
                var corpses = Bare<ThingCategoryDef>();
                corpses.defName = "CorpsesAnimal";
                AccessTools.Field(typeof(RaceProperties), "fleshType").SetValue(p.RaceProps,
                    new FleshTypeDef { defName = "Normal", isOrganic = true, corpseCategory = corpses });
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
            // 手动准入现在直接调用 xxx.can_do_loving。专项单跑时也要在首次查询前初始化
            // RJW 静态表，仅在初始化期间忽略宿主未装载的无关 Def，实际测试保留全部错误。
            bootstrap = true;
            try { System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(rjw.xxx).TypeHandle); }
            finally { bootstrap = false; }

            Check("欲兽配种：双方冷却仅限制自主行为，手动准入不改写冷却", () =>
            {
                // 使用真实 RJW 判定作对照。不同的未来时刻也能检出误清零、互换或复制冷却。
                Pawn CoolingAnimal(int until)
                {
                    var pawn = Member();
                    PrepareMatureAnimal(pawn);
                    pawn.mindState.canLovinTick = until;
                    return pawn;
                }

                int now = Find.TickManager.TicksGame;
                var actor = CoolingAnimal(now + 60000);
                var target = CoolingAnimal(now + 881943);
                Require(DesireBeastMating.ReadyForManualMating(actor, target));
                Require(!rjw.SexUtility.ReadyForLovin(actor) && !rjw.SexUtility.ReadyForLovin(target));
                Require(actor.mindState.canLovinTick == now + 60000 && target.mindState.canLovinTick == now + 881943);
            });

            Check("欲兽配种：可选同图野生动物，发起方仍须是我方未征召欲兽", () =>
            {
                var actor = Member();
                var target = Member();
                var mark = actor.health.AddHediff(DesireBeastDefOf.SSC_Hediff_DesireBeast);
                var selection = new DesireBeastOrders.Selection(actor);
                Require(DesireBeastMating.CanPair(selection, target));
                Require(!DesireBeastMating.CanPair(selection, actor));
                Require(!DesireBeastMating.CanPair(selection, Member(Intelligence.Humanlike)));
                Require(!DesireBeastMating.CanPair(new DesireBeastOrders.Selection(target), actor));
                actor.drafter.Drafted = true;
                Require(!DesireBeastMating.CanPair(new DesireBeastOrders.Selection(actor), target));
                actor.drafter.Drafted = false;
                selection = new DesireBeastOrders.Selection(actor);
                AccessTools.Field(typeof(Thing), "factionInt").SetValue(target, null);
                Require(DesireBeastMating.CanPair(selection, target) && !Owned(target));
                AccessTools.Field(typeof(Thing), "factionInt").SetValue(actor, null);
                Require(!DesireBeastMating.CanPair(selection, target));
                AccessTools.Field(typeof(Thing), "factionInt").SetValue(actor, colony);
                actor.health.RemoveHediff(mark);
                Require(!DesireBeastMating.CanPair(selection, Member()));
            });

            Check("欲兽配种：敌对阵营、寄居及任务托管只放宽目标范围，不授予指挥权", () =>
            {
                var actor = Member();
                actor.health.AddHediff(DesireBeastDefOf.SSC_Hediff_DesireBeast);
                var selection = new DesireBeastOrders.Selection(actor);
                var target = Member();
                var visitors = new Faction { def = new FactionDef { defName = "Visitors" } };
                var relation = new FactionRelation { other = colony, kind = FactionRelationKind.Ally };
                AccessTools.Field(typeof(Faction), "relations").SetValue(visitors, new List<FactionRelation> { relation });
                var faction = AccessTools.Field(typeof(Thing), "factionInt");
                faction.SetValue(target, visitors);
                Require(DesireBeastMating.CanPair(selection, target) && !Available(target));
                relation.kind = FactionRelationKind.Hostile;
                Require(target.Faction.HostileTo(actor.Faction) && DesireBeastMating.CanPair(selection, target));

                // 分开构造寄居和任务借用，避免一种状态掩盖另一种。借用动物名义上属于玩家，
                // 必须由真实的任务附加阵营记录阻止它取得玩家控制权。
                faction.SetValue(target, colony);
                target.guest = new Pawn_GuestTracker(target);
                AccessTools.Field(typeof(Pawn_GuestTracker), "hostFactionInt").SetValue(target.guest, visitors);
                Require(target.HostFaction == visitors && !Owned(target) && DesireBeastMating.CanPair(selection, target));
                target.guest = null;
                var loan = new QuestPart_ExtraFaction
                {
                    quest = new Quest { acceptanceTick = 0 },
                    extraFaction = new ExtraFaction { faction = visitors, factionType = ExtraFactionType.HomeFaction },
                    affectedPawns = new List<Pawn> { target }
                };
                var parts = game.questManager.ExtraFactionQuestParts;
                parts.Add(loan);
                try
                {
                    Require(target.IsQuestLodger() && !Owned(target) && DesireBeastMating.CanPair(selection, target));
                    loan.affectedPawns.Add(actor);
                    Require(!selection.Valid && !DesireBeastMating.CanPair(selection, target));
                }
                finally { parts.Remove(loan); }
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
                            Expect(new FloatMenuOptionProvider_ReturnSlaveToBed(), true);
                            Expect(new FloatMenuOptionProvider_CapturePawn(), true);
                            Expect(new FloatMenuOptionProvider_OfferHelp(), false);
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
            Check("欲兽救援：原版奴隶床入口按身份和床位筛选，撤权后旧菜单与排队任务失效", () =>
            {
                var (actor, mark) = Marked();
                var target = Member(Intelligence.Humanlike);
                target.guest = new Pawn_GuestTracker(target);
                var context = Bare<FloatMenuContext>();
                context.map = map;
                context.allSelectedPawns = new() { actor };
                var provider = new FloatMenuOptionProvider_ReturnSlaveToBed();
                var previous = FloatMenuMakerMap.currentProvider;
                var rescue = JobDefOf.Rescue;
                var boundary = new Harmony("ssc.tests.desirebeasts.slavebed");
                FloatMenuOption Preview()
                {
                    // 像原版那样在构造时筛选成员，点击则发生在构造作用域结束之后。
                    DesireBeastOrders.Prefix(context.allSelectedPawns, out var outer);
                    try
                    {
                        FloatMenuMakerMap.currentProvider = provider;
                        DesireBeastOrders.NoteRoster(context.allSelectedPawns);
                        if (context.FirstSelectedPawn != actor) return null;
                        var entries = provider.GetOptionsFor(target, context).ToList();
                        DesireBeastOrders.Postfix(entries, context);
                        return entries.SingleOrDefault();
                    }
                    finally
                    {
                        FloatMenuMakerMap.currentProvider = previous;
                        DesireBeastOrders.Finalizer(outer);
                    }
                }
                try
                {
                    JobDefOf.Rescue ??= new JobDef { defName = "Rescue", driverClass = typeof(JobDriver_TakeToBed) };
                    boundary.Patch(AccessTools.Method(typeof(RestUtility), nameof(RestUtility.FindBedFor),
                        new[] { typeof(Pawn), typeof(Pawn), typeof(bool), typeof(bool), typeof(GuestStatus?) }),
                        prefix: new HarmonyMethod(typeof(Program), nameof(FindBeastSlaveBed)));
                    boundary.Patch(AccessTools.Method(typeof(FloatMenuUtility), nameof(FloatMenuUtility.DecoratePrioritizedTask)),
                        prefix: new HarmonyMethod(typeof(Program), nameof(BeastDecorate)));
                    boundary.Patch(AccessTools.Method(typeof(PlayerKnowledgeDatabase), nameof(PlayerKnowledgeDatabase.KnowledgeDemonstrated)),
                        prefix: new HarmonyMethod(typeof(Program), nameof(Skip)));
                    boundary.Patch(AccessTools.Method(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.TryTakeOrderedJob)),
                        prefix: new HarmonyMethod(typeof(Program), nameof(QueueBeastRescue)));
                    var health = AccessTools.Field(typeof(Pawn_HealthTracker), "healthState");
                    health.SetValue(target.health, PawnHealthState.Down);
                    Require(Preview() == null); // 普通殖民者不重复显示奴隶入口。
                    AccessTools.Field(typeof(Pawn_GuestTracker), "guestStatusInt").SetValue(target.guest, GuestStatus.Slave);
                    health.SetValue(target.health, PawnHealthState.Mobile);
                    Require(Preview() == null);
                    health.SetValue(target.health, PawnHealthState.Down);
                    Require(Preview() is { Disabled: true });
                    beastSlaveBed = Bare<Building_Bed>();
                    var stale = Preview();
                    actor.drafter.Drafted = true;
                    stale.action();
                    Require(actor.jobs.jobQueue.Count == 0);
                    var order = Preview();
                    // 点击时应重新查床，即使预览时的那张床已经不可用。
                    beastSlaveBed = Bare<Building_Bed>();
                    order.action();
                    var job = actor.jobs.jobQueue[0].job;
                    Require(job.def == JobDefOf.Rescue && job.targetA.Pawn == target &&
                        job.targetB.Thing == beastSlaveBed && mark.Orders.Contains(job));
                    actor.roping = Bare<Pawn_RopeTracker>();
                    mark.Orders.Maintain(actor);
                    Require(actor.jobs.jobQueue.Count == 0 && !mark.Orders.HasOrders && target.IsSlaveOfColony);
                }
                finally
                {
                    boundary.UnpatchAll(boundary.Id);
                    JobDefOf.Rescue = rescue;
                    beastSlaveBed = null;
                }
            });
            DesireBeastPoseTests(repo, patches, Marked, () => Member());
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
            Check("欲兽工作菜单：同一只动物更换改造实例后，内层新菜单可用，外层旧菜单不能续权", () =>
            {
                var (actor, original) = Marked();
                var context = Bare<FloatMenuContext>();
                context.map = map;
                context.allSelectedPawns = new() { actor };
                var provider = new FloatMenuOptionProvider_SSCDesireBeast();
                var oldProvider = FloatMenuMakerMap.currentProvider;
                DesireBeastOrders.Prefix(context.allSelectedPawns, out var outer);
                try
                {
                    FloatMenuMakerMap.currentProvider = provider;
                    Require(provider.SelectedPawnValid(actor, context));
                    Require(DesireBeastOrders.TryCaptured(actor, out var old) && old.Mark == original);
                    // 模拟外部健康回调直接替换记录，刻意不调用 PostRemoved。
                    // 地图、阵营、征召状态及版本号均不变化，只有原始实例能区分这两次授权。
                    var replacement = (Hediff_DesireBeast)HediffMaker.MakeHediff(original.def, actor);
                    var records = actor.health.hediffSet.hediffs;
                    records[records.IndexOf(original)] = replacement;
                    Require(ActiveOn(actor) == replacement && !old.Valid && !provider.SelectedPawnValid(actor, context));
                    // 此时原版会把首选成员过滤为空，继续构造选项也不能抛异常或派发工作。
                    Require(context.FirstSelectedPawn == null && !provider.GetOptionsFor(Member(), context).Any());
                    DesireBeastOrders.Prefix(context.allSelectedPawns, out var previous);
                    try
                    {
                        Require(DesireBeastOrders.TryCaptured(actor, out var fresh) && fresh.Mark == replacement);
                        Require(provider.SelectedPawnValid(actor, context));
                    }
                    finally { DesireBeastOrders.Finalizer(previous); }
                    // 内层菜单结束后要恢复原快照，不能看到刚刚成功下令的那份权限。
                    Require(!provider.SelectedPawnValid(actor, context));
                }
                finally
                {
                    DesireBeastOrders.Finalizer(outer);
                    FloatMenuMakerMap.currentProvider = oldProvider;
                }
                Require(!DesireBeastOrders.CheckingCommand && provider.SelectedPawnValid(actor, context));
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
            Check("欲兽搬运：只回收临时预览，执行中和排队中的任务保留", () =>
            {
                var (actor, _) = Marked();
                var scanner = new WorkGiver_HaulGeneral { def = new WorkGiverDef { gerund = "hauling" } };
                var def = new JobDef { defName = "HaulToCell" };
                var preview = JobMaker.MakeJob(def);
                string Describe(Job job) => FloatMenuOptionProvider_SSCDesireBeast.PreviewGerund(actor, scanner, job);
                Require(Describe(preview) == scanner.def.gerund && preview.def == null);
                // 池可立即复用刚才的对象。业务上按目前持有者决定能否归还，不能靠上次编号。
                var running = actor.jobs.curJob = JobMaker.MakeJob(def);
                var queued = JobMaker.MakeJob(def);
                actor.jobs.jobQueue.EnqueueLast(queued);
                Describe(running);
                Describe(queued);
                Require(running.def == def && queued.def == def && running != queued);
            });
            Check("欲兽搬运：中途撤权通过原版清理预约并请求放下物品或角色", () =>
            {
                // 完整宿主中 CarryTracker 的薄包装可能已内联，拦截实际的容器放置入口。
                var drop = AccessTools.Method(typeof(ThingOwner), nameof(ThingOwner.TryDrop),
                    new[] { typeof(Thing), typeof(IntVec3), typeof(Map), typeof(ThingPlaceMode),
                        typeof(Thing).MakeByRefType(), typeof(Action<Thing, int>), typeof(Predicate<IntVec3>), typeof(bool) });
                var end = AccessTools.Method(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.EndCurrentJob));
                var record = new HarmonyMethod(typeof(Program), nameof(RecordBeastDrop));
                var stop = new HarmonyMethod(typeof(Program), nameof(StopAfterBeastCleanup));
                patches.Patch(drop, prefix: record);
                patches.Patch(end, prefix: stop);
                try
                {
                    // 救援和俘虏共用 TakeToBed。这里核对中断时的共同清理路径，
                    // 不在宿主模拟收押、床位选择或重新分配身份。
                    var item = new Thing { def = Bare<ThingDef>() };
                    item.def.category = ThingCategory.Item;
                    foreach (Thing carried in new Thing[] { item, Member() })
                    {
                        var (actor, mark) = Marked();
                        actor.stances = new Pawn_StanceTracker(actor);
                        actor.carryTracker = new Pawn_CarryTracker(actor);
                        actor.carryTracker.innerContainer.InnerListForReading.Add(carried);
                        var job = actor.jobs.curJob = JobMaker.MakeJob(new JobDef
                            { defName = carried is Pawn ? "Rescue" : "HaulToCell" }, carried);
                        job.playerForced = true;
                        mark.Orders.Remember(job);
                        var reservations = map.reservationManager.ReservationsReadOnly;
                        var claim = new ReservationManager.Reservation(actor, job, 1, -1, carried, null);
                        reservations.Add(claim);
                        beastDropRequest = null;
                        actor.roping = Bare<Pawn_RopeTracker>();
                        Maintain(mark);
                        Require(!mark.Orders.HasOrders && actor.CurJob == null && !reservations.Contains(claim));
                        Require(beastDropRequest == carried);
                    }
                }
                finally
                {
                    patches.Unpatch(drop, record.method);
                    patches.Unpatch(end, stop.method);
                    beastDropRequest = null;
                }
            });
            Check("欲兽被牵引后在原版出队前撤销手动工作，保留非 SSC 工作", () =>
            {
                var (a, mark) = Marked();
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
                var (pawn, mark) = Marked();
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

            errors.Clear();
            var beast = Read<HediffDef>("HediffDefs");
            var masterXml = new XmlDocument();
            masterXml.Load(Path.Combine(repo, "1.7/Defs/HediffDefs/SSC_MasterProgression.xml"));
            // 只解析成长阶段阈值，独立宿主不加载所有身体能力与训练属性。
            foreach (XmlNode node in masterXml.SelectNodes("//capMods|//statOffsets|//statFactors|//makeImmuneTo").Cast<XmlNode>().ToList())
                node.ParentNode.RemoveChild(node);
            var master = DirectXmlToObject.ObjectFromXml<HediffDef>(masterXml.SelectSingleNode("/Defs/HediffDef"), false);
            var jobDef = Read<JobDef>("JobDefs");
            DefDatabase<JobDef>.Add(jobDef);
            DefDatabase<HediffDef>.Add(beast);
            DefDatabase<HediffDef>.Add(master);
            patches.Patch(typeof(BaseContent).TypeInitializer, prefix: new HarmonyMethod(typeof(Program), nameof(Skip)));
            var skill = Read<AbilityDef>("AbilityDefs");
            DirectXmlCrossRefLoader.ResolveAllWantedCrossReferences(FailMode.LogErrors);
            Require(errors.Count == 0, string.Join('\n', errors));
            SSCDefOf.SSC_Hediff_MasterProgression = master;
            DesireBeastDefOf.SSC_Hediff_DesireBeast = beast;
            DesireBeastDefOf.SSC_ShapeDesireBeast = skill;
            var growth = beast.GetModExtension<DesireBeastGrowth>();
            var clock = AccessTools.Field(typeof(TickManager), "ticksGameInt");
            patches.Patch(AccessTools.PropertyGetter(typeof(Thing), nameof(Thing.MapHeld)), prefix: new HarmonyMethod(typeof(Program), nameof(SkillMapHeld)));
            patches.Patch(AccessTools.Method(typeof(ReachabilityImmediate), nameof(ReachabilityImmediate.CanReachImmediate),
                new[] { typeof(IntVec3), typeof(LocalTargetInfo), typeof(Map), typeof(PathEndMode), typeof(Pawn) }),
                prefix: new HarmonyMethod(typeof(Program), nameof(SkillTouch)));

            Check("欲兽成长：实际 XML、幼兽保底、异常体型上限、进度存读与最后一刻跨档", () =>
            {
                Require(DesireBeastSettings.Valid && skill.jobDef == jobDef && !jobDef.abilityCasting);
                Near(5f, growth.GrowthSize(.5f, 5f));
                Near(1f, growth.GrowthSize(float.NaN, -1));
                Near(5f, growth.GrowthSize(float.PositiveInfinity, 1));
                var (animal, mark) = Enhanced(1f, beast.initialSeverity);
                AccessTools.Field(typeof(Thing), "factionInt").SetValue(animal, null);
                mark.TickInterval(1);
                Require(mark.Severity > .01f && !Owned(animal));
                // 用一次区间推进跨档，再在高严重度下连续写回 float。少量逐刻更新已足以
                // 暴露丢失小数余量的累计误差，后面仍逐刻验证读档换体型后的满级边界。
                const int shortTicks = 256;
                mark.Advance(90000 - 1 - shortTicks, 1);
                for (int i = 0; i < shortTicks; i++) mark.Advance(1, 1);
                Require(mark.Severity == .505f, $"halfway severity={mark.Severity:R}");
                Require(mark.CurStageIndex == 2 && mark.TryMergeWith(HediffMaker.MakeHediff(beast, animal)));
                mark = FindOn(Load(Save(animal), Member()));
                Near(.505f, mark.Severity);
                mark.Advance(299999, 5);
                Require(mark.CurStageIndex == 3 && mark.Severity < 1f);
                mark.Advance(1, 5);
                Require(mark.CurStageIndex == 4 && mark.Severity == 1f);
            });

            void SetAnimalSize(Pawn animal, float size)
            {
                animal.ageTracker = new Pawn_AgeTracker(animal);
                animal.RaceProps.baseBodySize = size;
                animal.RaceProps.lifeStageAges = new() { new LifeStageAge { def = new LifeStageDef { bodySizeFactor = 1 } } };
                AccessTools.Field(typeof(Pawn_AgeTracker), "cachedLifeStageIndex").SetValue(animal.ageTracker, 0);
            }

            (Pawn animal, Hediff_DesireBeast mark) Enhanced(float size, float severity)
            {
                var (animal, mark) = Marked();
                SetAnimalSize(animal, size);
                mark.Severity = severity;
                return (animal, mark);
            }
            float Offset(Hediff h, StatDef stat) =>
                HediffStatsUtility.GetStatOffsetForSeverity(stat, h.CurStage, h.pawn, h.Severity);
            float Multiplier(Hediff h, StatDef stat) =>
                HediffStatsUtility.GetStatFactorForSeverity(stat, h.CurStage, h.pawn, h.Severity);

            patches.CreateClassProcessor(typeof(DesireBeastAging)).Patch();

            // 以半岁作为本测试物种的成年点，既能跨过真实 Adult 边界，又不触发整岁生日的地图通知。
            // 保留原版年龄 setter、分数累积、地图及世界更新，不在宿主复制年龄推进算法。
            Pawn_AgeTracker SetAge(Pawn animal, int relativeTicks = 0)
            {
                animal.RaceProps.lifeStageAges[0].minAge = .5f;
                var age = animal.ageTracker;
                age.AgeBiologicalTicks = age.AdultMinAgeTicks + relativeTicks;
                return age;
            }

            Check("欲兽延寿：满级幼兽原速达到物种成年点，地图和离图更新共用生理年龄余量", () =>
            {
                var (animal, _) = Enhanced(1f, 1f);
                var age = SetAge(animal, -10);
                long birthday = age.BirthAbsTicks;
                Require(!age.Adult);
                Near(1f, age.BiologicalTicksPerTick);
                age.AgeTickInterval(10);
                Require(age.Adult && age.AgeBiologicalTicks == age.AdultMinAgeTicks);
                Near(.2f, age.BiologicalTicksPerTick);
                age.AgeTickInterval(2);
                Require(age.AgeBiologicalTicks == age.AdultMinAgeTicks);
                age.AgeTickMothballed(3);
                Require(age.AgeBiologicalTicks == age.AdultMinAgeTicks + 1 && age.BirthAbsTicks == birthday);
            });

            Check("欲兽延寿：跨档即时切换，不倒退年龄，放生和解除只影响后续增量", () =>
            {
                var (animal, mark) = Enhanced(5f, beast.initialSeverity);
                var age = SetAge(animal, 100);
                long start = age.AgeBiologicalTicks;
                Near(1f, age.BiologicalTicksPerTick);
                mark.Severity = .5f;
                Near(.6f, age.BiologicalTicksPerTick);
                mark.Severity = 1f;
                AccessTools.Field(typeof(Thing), "factionInt").SetValue(animal, null);
                Require(age.AgeBiologicalTicks == start);
                age.AgeTickMothballed(100);
                Require(age.AgeBiologicalTicks == start + 20);
                animal.health.RemoveHediff(mark);
                Near(1f, age.BiologicalTicksPerTick);
                age.AgeTickInterval(100);
                Require(age.AgeBiologicalTicks == start + 120);
            });

            Check("欲兽延寿：读档重取阶段，外部倍率相乘，未提交和同种普通动物不减速", () =>
            {
                var (animal, _) = Enhanced(1f, .75f);
                var loaded = Load(Save(animal), Member());
                SetAnimalSize(loaded, 1f);
                var age = SetAge(loaded);
                var ordinary = Member();
                ordinary.def = loaded.def;
                ordinary.ageTracker = new Pawn_AgeTracker(ordinary);
                AccessTools.Field(typeof(Pawn_AgeTracker), "cachedLifeStageIndex").SetValue(ordinary.ageTracker, 0);
                var other = SetAge(ordinary);
                var getter = AccessTools.PropertyGetter(typeof(Pawn_AgeTracker), nameof(Pawn_AgeTracker.BiologicalTicksPerTick));
                var half = new HarmonyMethod(typeof(Program), nameof(HalfAgingRate)) { priority = Priority.First };
                patches.Patch(getter, postfix: half);
                try
                {
                    Near(.5f, other.BiologicalTicksPerTick);
                    Near(.2f, age.BiologicalTicksPerTick);
                    FindOn(loaded).BeginApplication();
                    Near(.5f, age.BiologicalTicksPerTick);
                }
                finally { patches.Unpatch(getter, half.method); }
            });

            Check("欲兽进度：最后一个未满浮点值不提前显示完全共生", () =>
            {
                // 按真实体型和 XML 计算最后一次未完成更新。默认体型 1.66 对应 263241.0198 ticks。
                var (_, h) = Enhanced(1.66f, beast.initialSeverity);
                h.Advance((int)Math.Floor(growth.Days(1.66f) * GenDate.TicksPerDay), 1.66f);
                Require(h.Severity == MathF.BitDecrement(1f) && h.CurStageIndex == 3);
                Require(h.SeverityLabel == 99.9d.ToString() + "%", $"severity={h.Severity:R}, label={h.SeverityLabel}");
                h.Advance(1, 1.66f);
                Require(h.Severity == 1f && h.CurStageIndex == 4 && h.SeverityLabel == "100%");
            });

            Check("手脚与欲兽：VEF 可选，手脚按部位叠加，欲兽固定阶段倍率不再随体型缩放", () =>
            {
                const string package = "oskarpotocki.vanillafactionsexpanded.core";
                const string name = "VEF_MassCarryCapacity";
                var active = (HashSet<string>)AccessTools.Field(typeof(ModsConfig), "activeModsHashSet").GetValue(null);
                // MayRequire 先按无后缀包名查找模组，再检查它是否处于启用状态。两处都需登记。
                var mods = (Dictionary<string, List<ModMetaData>>)AccessTools.Field(typeof(ModLister),
                    "modsByPackageIdIgnorePostfix").GetValue(null);
                var carry = StatDefOf.CarryingCapacity;
                // 只保留本次要解析的两项属性。使用游戏自己的 MayRequire 判断和交叉引用解析，
                // 避免把其他训练效果及其依赖一起引入无图形宿主。
                HediffDef Limb(string limb)
                {
                    var doc = new XmlDocument();
                    doc.Load(Path.Combine(repo, "1.7/Defs/HediffDefs/HediffOfTrain.xml"));
                    var stages = doc.SelectSingleNode($"/Defs/HediffDef[defName='SSC_Exp_{limb}']/stages");
                    foreach (var node in stages.SelectNodes("li/*[not(self::minSeverity or self::statOffsets)] | " +
                        "li/statOffsets/*[not(self::CarryingCapacity or self::VEF_MassCarryCapacity)]").Cast<XmlNode>().ToArray())
                        node.ParentNode.RemoveChild(node);
                    var def = new HediffDef { defName = "SSC_Exp_" + limb, maxSeverity = 1f,
                        stages = DirectXmlToObject.ObjectFromXml<List<HediffStage>>(stages, false) };
                    DirectXmlCrossRefLoader.ResolveAllWantedCrossReferences(FailMode.LogErrors);
                    return def;
                }

                Require(!active.Contains(package) && !mods.ContainsKey(package) && DefDatabase<StatDef>.GetNamedSilentFail(name) == null);
                var foot = Limb("Foot");
                Require(Limb("Hand").stages.All(s => s.statOffsets.NullOrEmpty()));
                Require(foot.stages.Last().statOffsets.Single().stat == carry);
                Near(30f, foot.stages.Last().statOffsets.Single().value);
                // 未启用 VEF 的大型个体也只能获得本档搬运倍率，不能再乘战斗体型系数。
                var (_, plain) = Enhanced(5f, 1f);
                Near(2f, Multiplier(plain, carry));
                Require(plain.CurStage.statFactors.All(m => m.stat != null));

                // 宿主只提供可选 StatDef，验证 SSC 交给 VEF 的偏移和倍率，不模拟其 Harmony 补丁。
                var vef = Bare<ModMetaData>();
                AccessTools.Field(typeof(ModMetaData), "packageIdLowerCase").SetValue(vef, package);
                var mass = Stat(name);
                mods.Add(package, new() { vef });
                active.Add(package);
                try
                {
                    var hand = Limb("Hand");
                    foot = Limb("Foot");
                    var person = Member(Intelligence.Humanlike);
                    foreach (var def in new[] { hand, hand, foot, foot })
                        person.health.hediffSet.hediffs.Add(new Hediff { def = def, pawn = person });
                    foreach (var (severity, kg, hauling) in new[] { (.01f, 0f, 0f), (.3f, 6f, 10f), (.7f, 16f, 30f), (1f, 30f, 60f) })
                    {
                        foreach (var h in person.health.hediffSet.hediffs) h.Severity = severity;
                        Near(kg, person.health.hediffSet.hediffs.Sum(h => Offset(h, mass)));
                        Near(hauling, person.health.hediffSet.hediffs.Sum(h => Offset(h, carry)));
                    }

                    // MayRequire 在加载阶段模板时解析。启用后必须重读 XML，否则仍会使用无 VEF 的阶段。
                    // 只临时替换生成测试 Hediff 的入口，不把重名定义注册到全局数据库。
                    DesireBeastDefOf.SSC_Hediff_DesireBeast = Read<HediffDef>("HediffDefs");
                    DirectXmlCrossRefLoader.ResolveAllWantedCrossReferences(FailMode.LogErrors);
                    var (animal, mark) = Enhanced(5f, .01f);
                    foreach (var (severity, hauling, load) in new[] { (.01f, 1f, 1f), (.25f, 1.1f, 1.15f),
                        (.5f, 1.25f, 1.35f), (.75f, 1.5f, 1.75f), (1f, 2f, 2.5f) })
                    {
                        mark.Severity = severity;
                        Near(hauling, Multiplier(mark, carry));
                        Near(load, Multiplier(mark, mass));
                    }
                    Require(!MassUtility.CanEverCarryAnything(animal));
                    animal.RaceProps.packAnimal = true;
                    var life = animal.ageTracker.CurLifeStage;
                    // 同一个体留在满级，改变生命阶段体型。原版基础公斤数和 SSC 护甲都应变化，
                    // XML 的两个倍率保持原值。超大物种的基础负重也不应被战斗曲线的体型上限截断。
                    Near(437.5f, MassUtility.Capacity(animal) * Multiplier(mark, mass));
                    Near(1.5f, Offset(mark, StatDefOf.ArmorRating_Sharp));
                    life.bodySizeFactor = .05f;
                    Near(.5f, Offset(mark, StatDefOf.ArmorRating_Sharp));
                    Near(2f, Multiplier(mark, carry));
                    Near(21.875f, MassUtility.Capacity(animal) * Multiplier(mark, mass));
                    life.bodySizeFactor = 2f;
                    Near(2f, Multiplier(mark, carry));
                    Near(875f, MassUtility.Capacity(animal) * Multiplier(mark, mass));
                }
                finally
                {
                    DesireBeastDefOf.SSC_Hediff_DesireBeast = beast;
                    active.Remove(package);
                    mods.Remove(package);
                    AccessTools.Method(typeof(DefDatabase<StatDef>), "Remove").Invoke(null, new object[] { mass });
                }
            });

            Check("欲兽强化：同档个体独立，满级幼兽随实际体型变化，三甲同值且不重复缩放", () =>
            {
                var (animal, large) = Enhanced(5f, 1f);
                var (_, small) = Enhanced(1f, 1f);
                var first = small.CurStage;
                Near(1.75f, Multiplier(large, StatDefOf.MeleeDamageFactor));
                Near(.7f, Multiplier(large, StatDefOf.IncomingDamageFactor));
                Require(first == small.CurStage && large.CurStage != first);
                foreach (var stat in new[] { StatDefOf.ArmorRating_Sharp, StatDefOf.ArmorRating_Blunt, StatDefOf.ArmorRating_Heat })
                {
                    Near(1.5f, Offset(large, stat));
                    Near(1f, Offset(small, stat));
                    Near(0f, beast.stages[4].statOffsets.GetStatOffsetFromList(stat));
                }
                // 成年基础体型始终是 5。成长已经结束，战斗阶段仍要响应生命阶段变化。
                var life = animal.ageTracker.CurLifeStage;
                var original = large.CurStage;
                var offsets = original.statOffsets.ToArray();
                var factors = original.statFactors.ToArray();
                life.bodySizeFactor = .05f;
                Near(.5f, Offset(large, StatDefOf.ArmorRating_Sharp));
                Near(1.25f, Multiplier(large, StatDefOf.MeleeDamageFactor));
                Near(.90f, Multiplier(large, StatDefOf.IncomingDamageFactor));
                Require(ReferenceEquals(original, large.CurStage), "Only size changed, stage should be reused.");
                life.bodySizeFactor = .8f;
                Near(1.375f, Offset(large, StatDefOf.ArmorRating_Sharp));
                life.bodySizeFactor = 1000f;
                Near(1.5f, Offset(large, StatDefOf.ArmorRating_Sharp));
                Near(1.75f, Multiplier(large, StatDefOf.MeleeDamageFactor));
                Near(.70f, Multiplier(large, StatDefOf.IncomingDamageFactor));
                Require(offsets.Length == original.statOffsets.Count && factors.Length == original.statFactors.Count &&
                    offsets.Zip(original.statOffsets, ReferenceEquals).All(same => same) &&
                    factors.Zip(original.statFactors, ReferenceEquals).All(same => same));
                var loaded = FindOn(Load(Save(animal), Enhanced(1, .01f).animal));
                Near(1f, Offset(loaded, StatDefOf.ArmorRating_Sharp));
            });

            Check("欲兽强化：原版属性结算应用护甲上限和野性下限，缩小后解除封顶", () =>
            {
                var (animal, _) = Enhanced(5f, 1f);
                var armor = StatDefOf.ArmorRating_Sharp;
                var wild = Stat("Wildness");
                var previous = (armor.maxValue, wild.minValue);
                try
                {
                    // 宿主只补齐 Core 的上下限，实际加成和最终截断全部经原版 StatWorker。
                    armor.maxValue = 2f;
                    wild.minValue = 0f;
                    animal.def.statBases = new() { new StatModifier { stat = armor, value = .8f },
                        new StatModifier { stat = wild, value = .75f } };
                    Near(2.3f, armor.Worker.GetValueUnfinalized(StatRequest.For(animal)));
                    Near(2f, animal.GetStatValue(armor));
                    Near(0f, animal.GetStatValue(wild));
                    animal.ageTracker.CurLifeStage.bodySizeFactor = .2f;
                    Near(1.8f, animal.GetStatValue(armor));
                }
                finally { (armor.maxValue, wild.minValue) = previous; }
            });

            Check("欲兽强化：跨档与移除都在同一刻清掉已缓存的舒适温度", () =>
            {
                var (animal, h) = Enhanced(1f, 1f);
                var cold = Stat("ComfyTemperatureMin");
                var previous = cold.minValue;
                // 完整游戏在初始化 StatDef 时另行调用 SetCacheability。独立宿主只读部分 XML，
                // 这里用隔离的原版 Worker 建立真实缓存，退出后恢复共享 Worker 及其原有内容。
                var workerField = AccessTools.Field(typeof(StatDef), "workerInt");
                var previousWorker = workerField.GetValue(cold);
                try
                {
                    workerField.SetValue(cold, null);
                    cold.Worker.SetCacheability(false);
                    cold.minValue = -2000f;
                    var basis = new StatModifier { stat = cold, value = -20f };
                    animal.def.statBases = new() { basis };
                    float ReadCold() => animal.GetStatValue(cold, cacheStaleAfterTicks: 600);
                    Near(-50f, ReadCold());
                    basis.value = -15f;
                    Near(-50f, ReadCold()); // 先确认真的命中缓存。
                    h.Severity = .25f;
                    Near(-20f, ReadCold());
                    animal.health.RemoveHediff(h);
                    Near(-15f, ReadCold());
                }
                finally { workerField.SetValue(cold, previousWorker); cold.minValue = previous; }
            });

            Check("欲兽强化：跨档替换固定修正，改造不改变原版移动速度倍率", () =>
            {
                var (_, mark) = Enhanced(5f, .7499f);
                Near(-.4f, Offset(mark, Stat("Wildness")));
                Require(mark.DebugAdvanceStage() && mark.Severity == .75f);
                Near(.75f, Offset(mark, StatDefOf.ArmorRating_Blunt));
                Near(-.6f, Offset(mark, Stat("Wildness")));
                Require(mark.DebugAdvanceStage() && !mark.DebugAdvanceStage() && mark.Severity == 1f);
                Near(.25f, mark.CapMods.Single(m => m.capacity.defName == "Moving").offset);
                Near(.20f, mark.CapMods.Single(m => m.capacity.defName == "Consciousness").offset);
                Require(mark.CapMods.Count == 10 && mark.CurStage.statFactors.All(x => x.stat.defName != "MoveSpeed"));
                // 保留不同种类的代表值。舒适温度缓存、野性截断和动态护甲另走真实 StatWorker。
                Near(.5f, mark.CurStage.totalBleedFactor);
                Near(3f, Multiplier(mark, Stat("SexFrequency")));
            });

            Check("欲兽强化：外部同名属性只合并一次，拒绝承伤降到零的配置", () =>
            {
                var stage = new HediffStage_DesireBeast { armorOffset = .5f, meleeDamageBonus = .5f,
                    statOffsets = new() { new StatModifier { stat = StatDefOf.ArmorRating_Sharp, value = .1f } },
                    statFactors = new() { new StatModifier { stat = StatDefOf.MeleeDamageFactor, value = 2f } } };
                var instance = new HediffStage_DesireBeast.Instance(stage);
                var result = instance.Stage;
                // 在两种体型之间往返，验证加值和倍率始终从外部 XML 的原始基值重新计算。
                instance.Update(1.5f);
                instance.Update(.5f);
                Near(.35f, result.statOffsets.Single(x => x.stat == StatDefOf.ArmorRating_Sharp).value);
                Near(2.5f, result.statFactors.Single(x => x.stat == StatDefOf.MeleeDamageFactor).value);
                instance.Update(1.5f);
                Near(.85f, result.statOffsets.Single(x => x.stat == StatDefOf.ArmorRating_Sharp).value);
                Near(3.5f, result.statFactors.Single(x => x.stat == StatDefOf.MeleeDamageFactor).value);
                Near(.1f, stage.statOffsets.Single().value);
                Near(2f, stage.statFactors.Single().value);
                stage.incomingDamageReduction = .7f;
                Require(stage.Error(1.5f) == "incomingDamageReduction");
            });

            Check("欲兽训练：原版查询保底，野化仍保留，移除恢复且不降低外部高等级", () =>
            {
                patches.CreateClassProcessor(typeof(DesireBeastTrainability)).Patch();
                var (animal, mark) = Enhanced(1f, .49f);
                var original = animal.RaceProps.trainability = DefDatabase<TrainabilityDef>.GetNamed("None");
                Require(TrainableUtility.GetTrainability(animal) == original);
                mark.Severity = .50f;
                Require(TrainableUtility.GetTrainability(animal).defName == "Intermediate");
                AccessTools.Field(typeof(Thing), "factionInt").SetValue(animal, null);
                mark.Severity = 1f;
                Require(TrainableUtility.GetTrainability(animal).defName == "Advanced" && animal.RaceProps.trainability == original);
                animal.RaceProps.trainability = new TrainabilityDef { intelligenceOrder = 50 };
                Require(TrainableUtility.GetTrainability(animal).intelligenceOrder == 50);
                animal.RaceProps.trainability = original;
                animal.health.RemoveHediff(mark);
                Require(TrainableUtility.GetTrainability(animal) == original);
            });

            Check("欲兽印记：实际绘制调用各替换一次，双名册限定、名称留白及满值换色", () =>
            {
                void Hook(Type patch, Type owner, string method, string replacement)
                {
                    patches.CreateClassProcessor(patch).Patch();
                    var il = PatchProcessor.GetCurrentInstructions(AccessTools.Method(owner, method));
                    Require(il.Count(i => i.Calls(AccessTools.Method(patch, replacement))) == 1);
                }
                Hook(typeof(DesireBeastMapMark), typeof(PawnUIOverlay), nameof(PawnUIOverlay.DrawPawnGUIOverlay), "DrawMarkAndCheckName");
                Hook(typeof(DesireBeastTableMark), typeof(PawnColumnWorker_Label), nameof(PawnColumnWorker_Label.DoCell), "DrawLabel");
                var (a, mark) = Marked();
                Require(DesireBeastTableMark.MarkFor(a, Bare<PawnTable_Animals>()) == mark);
                Require(DesireBeastTableMark.MarkFor(a, Bare<PawnTable>()) == null);
                AccessTools.Field(typeof(Thing), "factionInt").SetValue(a, null);
                Require(DesireBeastTableMark.MarkFor(a, Bare<PawnTable_Wildlife>()) == mark);
                Require(DesireBeastTableMark.MarkFor(Member(), Bare<PawnTable_Animals>()) == null);
                var area = new UnityEngine.Rect(20, 2, 80, 24);
                var icon = DesireBeastTableMark.ReserveIcon(ref area);
                Require(icon.x == 20 && icon.xMax < area.x && area.xMax == 100);
                var early = DesireBeastMark.Tint(.99999f, .5f);
                var full = DesireBeastMark.Tint(1f, .5f);
                Require(early.r != full.r && early.a == full.a && full.a == .5f);
            });

            Check("欲兽地图：有姓名时居左，无姓名或野化时仍能在原名称行显示，关闭显示时隐藏", () =>
            {
                var (animal, mark) = Marked();
                var named = AnimalNameDisplayMode.TameNamed;
                Require(named.ShouldDisplayAnimalName(animal) && DesireBeastMapMark.MarkFor(named, animal) == mark);
                animal.Name = null;
                Require(!named.ShouldDisplayAnimalName(animal) && DesireBeastMapMark.MarkFor(named, animal) == mark);
                AccessTools.Field(typeof(Thing), "factionInt").SetValue(animal, null);
                Require(!AnimalNameDisplayMode.TameAll.ShouldDisplayAnimalName(animal));
                Require(DesireBeastMapMark.MarkFor(AnimalNameDisplayMode.TameAll, animal) == mark);
                Require(DesireBeastMapMark.MarkFor(AnimalNameDisplayMode.None, animal) == null);
                Require(DesireBeastMapMark.MarkFor(named, Member()) == null);
                // 坐标使用姓名栏上沿中点。左侧符号要避开文字两侧的原版背景内边距。
                var row = new UnityEngine.Vector2(200, 240);
                var anonymous = DesireBeastMapMark.Placement(row, 0f, false);
                var shortName = DesireBeastMapMark.Placement(row, 20f, false);
                var longName = DesireBeastMapMark.Placement(row, 120f, true);
                Require(anonymous.center.x == row.x && anonymous.center.y == row.y + 6f);
                Require(shortName.center.y == anonymous.center.y && shortName.xMax < row.x - 10f - 4f);
                Require(longName.center.y == row.y + 8f && longName.xMax < row.x - 60f - 6f);
            });

            Pawn Caster(int experience, int legacyTicks = 0)
            {
                var pawn = Member(Intelligence.Humanlike);
                pawn.abilities = new Pawn_AbilityTracker(pawn);
                pawn.stances = new Pawn_StanceTracker(pawn);
                skillPawns.Add(pawn);
                AttachToggleTraining(pawn).pawnIdentity = PawnIdentity.Master;
                // 模拟第二批初版读档。能力自带冷却，成长记录还没有截止时刻，运行期关联尚未建立。
                if (legacyTicks > 0)
                {
                    pawn.abilities.GainAbility(skill);
                    pawn.abilities.GetAbility(skill).StartCooldown(legacyTicks);
                }
                var record = (Hediff_MasterProgression)HediffMaker.MakeHediff(master, pawn);
                record.Severity = experience;
                pawn.health.hediffSet.hediffs.Add(record);
                SSCMasterProgressionUtility.RefreshActivation(pawn);
                return pawn;
            }

            Ability_ShapeDesireBeast Prepare(Pawn pawn, Pawn animal)
            {
                skillPawns.Add(animal);
                var ability = (Ability_ShapeDesireBeast)pawn.abilities.GetAbility(skill);
                var job = ability.GetJob(animal, LocalTargetInfo.Invalid);
                pawn.jobs.curJob = job;
                pawn.jobs.curDriver = new JobDriver_ShapeDesireBeast { job = job, pawn = pawn, Ready = true };
                return ability;
            }

            Check("塑造欲兽：旧档主人与升阶、接触中断、原目标复核和两人竞争只扣一次", () =>
            {
                var a = Caster(39);
                Require(a.abilities.GetAbility(skill) == null);
                SSCMasterProgressionUtility.GetRecord(a).Severity = 40;
                var animal = Member();
                var first = Prepare(a, animal);
                var second = Prepare(Caster(40), animal);
                Require(first.verb is Verb_ShapeDesireBeast && first.CanApplyOn(new LocalTargetInfo(animal)));
                skillContactAllowed = false;
                Require(!first.Activate(animal, default) && !first.OnCooldown && FindOn(animal) == null);
                skillContactAllowed = true;
                Require(!first.Activate(Member(), default) && !first.OnCooldown);
                Require(first.Activate(animal, default) && first.CooldownTicksRemaining == 300000);
                Require(!second.Activate(animal, default) && !second.OnCooldown);
                Near(.01f, FindOn(animal).Severity);
            });

            Check("塑造欲兽：离任暂停、旧请求撤权、剩余冷却随成长快照复制和复任", () =>
            {
                var a = Caster(40);
                var target = Member();
                var old = Prepare(a, target);
                a.jobs.jobQueue.EnqueueLast(a.CurJob);
                a.jobs.curJob = null;
                a.jobs.curDriver = null;
                var identity = a.TryGetComp<CompSexSlaveTraining>();
                void Role(PawnIdentity role)
                {
                    identity.pawnIdentity = role;
                    SSCMasterProgressionUtility.NotifyIdentityChanged(a, false);
                }
                Role(PawnIdentity.Unset);
                Require(a.jobs.jobQueue.Count == 0);
                Role(PawnIdentity.Master);
                Require(!old.Activate(target, default) && FindOn(target) == null);
                var current = a.abilities.GetAbility(skill);
                Require(current != old);
                current.StartCooldown(300000);
                clock.SetValue(Find.TickManager, startTick + 120000);
                Role(PawnIdentity.Unset);
                Role(PawnIdentity.Unset);
                Require(a.abilities.GetAbility(skill) == null);
                var snapshot = new CompPersonalityStore();
                snapshot.CaptureMasterProgression(a);
                var copy = new CompPersonalityStore();
                copy.CopyMasterProgressionSnapshot(snapshot);
                Require(copy.pausedShapeTicks == 180000 && copy.masterGrowthPoints == 40);
                clock.SetValue(Find.TickManager, startTick + 600000);
                Role(PawnIdentity.Master);
                Role(PawnIdentity.Master);
                Require(a.abilities.GetAbility(skill).CooldownTicksRemaining == 180000);
            });

            Check("塑造欲兽：快慢瞄准都按 XML 预热，进度条与原版暂停时间一致", () =>
            {
                // 只隔离原版的绘制、瞄准属性和眩晕。返回一个已经按瞄准倍率缩放的真实预热姿态。
                var method = AccessTools.Method(typeof(Verb_CastAbility), nameof(Verb_CastAbility.TryStartCastOn),
                    new[] { typeof(LocalTargetInfo), typeof(LocalTargetInfo), typeof(bool), typeof(bool), typeof(bool), typeof(bool) });
                patches.Patch(method, prefix: new HarmonyMethod(typeof(Program), nameof(SimulateAimedWarmup)));
                try
                {
                    foreach (float factor in new[] { .5f, 1.25f })
                    {
                        shapeAimFactor = factor;
                        var target = Member();
                        var ability = Prepare(Caster(40), target);
                        var driver = (JobDriver_ShapeDesireBeast)ability.pawn.jobs.curDriver;
                        driver.Ready = false;
                        skillContactAllowed = true;
                        Require(ability.verb.TryStartCastOn(target, LocalTargetInfo.Invalid));
                        Require(driver.Ready);
                        Require(ability.verb.WarmupTicksLeft == skill.verbProperties.warmupTime.SecondsToTicks(),
                            $"aim factor {factor}, actual {ability.verb.WarmupTicksLeft}");
                        Near(0f, ability.verb.WarmupProgress);
                        Require(!ability.OnCooldown && FindOn(target) == null);
                    }
                }
                finally { patches.Unpatch(method, HarmonyPatchType.Prefix, patches.Id); }
            });

            Check("塑造欲兽：能力独立重建、存读成长记录和重复同步都保留剩余冷却", () =>
            {
                var owner = Caster(40);
                var animal = Member();
                var old = Prepare(owner, animal);
                skillContactAllowed = true;
                Require(old.Activate(animal, default));
                owner.jobs.curJob = null;
                owner.jobs.curDriver = null;
                int now = Find.TickManager.TicksGame;
                clock.SetValue(Find.TickManager, now + 120000);
                owner.abilities.RemoveAbility(skill);
                SSCMasterProgressionUtility.RefreshActivation(owner);
                var rebuilt = owner.abilities.GetAbility(skill);
                Require(rebuilt != null && old != rebuilt && rebuilt.CooldownTicksRemaining == 180000 && !rebuilt.CanCast,
                    "The replacement ability must keep the remaining three days.");
                var body = Member(Intelligence.Humanlike);
                body.abilities = new Pawn_AbilityTracker(body);
                AttachToggleTraining(body).pawnIdentity = PawnIdentity.Master;
                Load(Save(owner), body);
                clock.SetValue(Find.TickManager, now + 120001);
                SSCMasterProgressionUtility.RefreshActivation(body);
                SSCMasterProgressionUtility.RefreshActivation(body);
                Require(body.abilities.GetAbility(skill).CooldownTicksRemaining == 179999);

                var legacy = Caster(40, legacyTicks: 72000);
                legacy.abilities.RemoveAbility(skill);
                SSCMasterProgressionUtility.RefreshActivation(legacy);
                Require(legacy.abilities.GetAbility(skill).CooldownTicksRemaining == 72000);
            });

            Check("塑造欲兽：外部直接替换成长记录后旧实例失效，新实例可以提交", () =>
            {
                var owner = Caster(40);
                var animal = Member();
                var old = Prepare(owner, animal);
                var before = SSCMasterProgressionUtility.GetRecord(owner);
                owner.jobs.jobQueue.EnqueueLast(owner.CurJob);
                owner.jobs.curJob = null;
                owner.jobs.curDriver = null;
                // 有些编辑器直接删列表，只发健康通知，不调用原记录的 PostRemoved。
                owner.health.hediffSet.hediffs.Remove(before);
                owner.health.Notify_HediffChanged(before);
                var replacement = (Hediff_MasterProgression)HediffMaker.MakeHediff(master, owner);
                replacement.Severity = 40;
                owner.health.AddHediff(replacement);
                SSCMasterProgressionUtility.RefreshActivation(owner);
                var current = Prepare(owner, animal);
                Require(current != old && current.Owner == replacement && owner.jobs.jobQueue.Count == 0);
                skillContactAllowed = true;
                Require(!old.CanCast && !old.Activate(animal, default) && current.Activate(animal, default));
                owner.jobs.curJob = null;
                owner.jobs.curDriver = null;
                // 同一人格再次替换记录时，已经开始的冷却也要跟过去。
                owner.health.hediffSet.hediffs.Remove(replacement);
                owner.health.Notify_HediffChanged(replacement);
                owner.health.AddHediff(before);
                SSCMasterProgressionUtility.RefreshActivation(owner);
                Require(owner.abilities.GetAbility(skill).CooldownTicksRemaining == 300000);
            });

            Pawn PnaMember(Intelligence intelligence)
            {
                var pawn = Member(intelligence);
                if (intelligence == Intelligence.Animal) SetAnimalSize(pawn, 1f);
                return pawn;
            }
            DesireBeastPnaTests(repo, patches, Stat, PnaMember, () => Caster(40), Prepare);
        }
        finally
        {
            skillPawns.Clear();
            skillPawns.UnionWith(previousSkillPawns);
            skillContactAllowed = previousContact;
            AccessTools.Field(typeof(TickManager), "ticksGameInt").SetValue(Find.TickManager, startTick);
            SSCDefOf.SSC_Hediff_MasterProgression = previousMaster;
            var coldDef = DefDatabase<StatDef>.GetNamedSilentFail("ComfyTemperatureMin");
            if (coldDef != null) coldDef.cacheable = oldColdCache;
            (StatDefOf.ArmorRating_Sharp, StatDefOf.ArmorRating_Blunt, StatDefOf.ArmorRating_Heat,
                StatDefOf.MeleeDamageFactor, StatDefOf.IncomingDamageFactor, StatDefOf.CarryingCapacity) = previousStats;
            DesireBeastDefOf.SSC_ShapeDesireBeast = previousSkill;
            patches.UnpatchAll(patches.Id);
            DesireBeastDefOf.SSC_Hediff_DesireBeast = previousDef;
            maps.SetValue(game, previousMaps);
            currentMap.SetValue(game, previousIndex);
            game.World = previousWorld;
            game.questManager = previousQuests;
        }
    }
}
