// AI 辅助生成：复用实际格网、门事件、照灯组件和设施 Hediff，隔离渲染与完整地图生成。
using System.Xml;
using HarmonyLib;
using RimWorld;
using SexSlaveCraft;
using Verse;

internal static partial class Program
{
    private static void CrystalLampTests(string repo, HediffDef effect)
    {
        var xml = new XmlDocument();
        xml.Load(Path.Combine(repo, "1.7/Defs/ThingsDefs/SSC_CorruptionCrystalLamp.xml"));
        var node = xml.DocumentElement["ThingDef"];
        var def = Bare<ThingDef>();
        def.defName = node["defName"].InnerText;
        def.thingClass = typeof(Building);
        def.category = ThingCategory.Building;
        def.building = new BuildingProperties();
        def.size = IntVec2.One;
        def.comps = DirectXmlToObject.ObjectFromXml<List<CompProperties>>(node["comps"], false);
        // 宿主只读取照灯子节点。补回 LampBase 继承的开关。
        def.comps.Insert(0, new CompProperties_Flickable());

        Check("crystal lamp preview merges selected lamps and prioritizes unpowered plans without applying exposure", () =>
        {
            WithCrystalLampMap(def, (map, coverage, pawn, lamp) =>
            {
                SetTestLamp(lamp, power: false);
                coverage.FinalizeInit();
                map.listerThings = new ListerThings(ListerThingsUse.Global);
                map.listerThings.Add(lamp);
                using var preview = new SSCCrystalLampPreview(map, def);
                var second = new IntVec3(16, 0, 10);
                preview.Request(1, lamp.Position, false);
                preview.Request(1, second, false);
                preview.Request(1, lamp.Position, false);
                var union = preview.CellsForFrame(1);
                Require(union.Count > 101 && union.Count < 202 && union.Distinct().Count() == union.Count);
                Require(union.Contains(new IntVec3(5, 0, 10)) && union.Contains(new IntVec3(21, 0, 10)));
                preview.Request(2, second, false);
                var single = preview.CellsForFrame(2);
                Require(single.Count == 101 && !single.Contains(lamp.Position));

                // 布置优先于选中，鼠标换格只换掉上一帧虚影单独贡献的部分。
                var ghost = new IntVec3(21, 0, 21);
                preview.Request(3, second, false);
                preview.Request(3, ghost, true);
                var plan = preview.CellsForFrame(3);
                Require(plan.Contains(lamp.Position) && plan.Contains(ghost) && !plan.Contains(second));
                preview.Request(4, second, true);
                plan = preview.CellsForFrame(4);
                Require(!plan.Contains(ghost) && plan.Contains(lamp.Position) && plan.Contains(second));
                Require(plan.Distinct().Count() == plan.Count);

                // 不经过全图生成，按三种原版派生 Def 登记普通蓝图、安装蓝图与施工框架。
                Thing AddPlan(string name, IntVec3 cell, out ThingDef planDef)
                {
                    planDef = Bare<ThingDef>();
                    planDef.defName = name;
                    planDef.thingClass = typeof(Thing);
                    planDef.comps = new List<CompProperties>();
                    planDef.size = IntVec2.One;
                    planDef.entityDefToBuild = def;
                    var thing = new Thing { def = planDef, Position = cell };
                    map.listerThings.Add(thing);
                    map.events.Notify_ThingSpawned(thing);
                    return thing;
                }
                var blueprint = AddPlan("LampBlueprint", new IntVec3(3, 0, 3), out def.blueprintDef);
                var install = AddPlan("LampInstall", new IntVec3(21, 0, 3), out def.installBlueprintDef);
                var frame = AddPlan("LampFrame", new IntVec3(3, 0, 21), out def.frameDef);
                preview.Request(5, ghost, true);
                plan = preview.CellsForFrame(5);
                Require(plan.Contains(blueprint.Position) && plan.Contains(install.Position) && plan.Contains(frame.Position));
                Require(plan.Distinct().Count() == plan.Count);
                map.listerThings.Remove(blueprint);
                map.events.Notify_ThingDespawned(blueprint);
                preview.Request(6, ghost, true);
                Require(!preview.CellsForFrame(6).Contains(blueprint.Position));

                // 全部断电、鼠标不动时开关门，固定范围和鼠标独有范围均须响应。
                var obstacle = Bare<ThingDef>();
                obstacle.size = IntVec2.One;
                obstacle.fillPercent = 1f;
                var open = AccessTools.Field(typeof(Building_Door), "openInt");
                int renderFrame = 7;
                foreach (var origin in new[] { lamp.Position, ghost })
                {
                    var door = new Building_Door { def = obstacle, Position = origin + new IntVec3(-2, 0, 0) };
                    var behind = origin + new IntVec3(-4, 0, 0);
                    map.edificeGrid.Register(door);
                    map.events.Notify_BuildingSpawned(door);
                    preview.Request(renderFrame, ghost, true);
                    Require(!preview.CellsForFrame(renderFrame++).Contains(behind));
                    open.SetValue(door, true);
                    map.events.Notify_DoorOpened(door);
                    preview.Request(renderFrame, ghost, true);
                    Require(preview.CellsForFrame(renderFrame++).Contains(behind));
                    open.SetValue(door, false);
                    map.events.Notify_DoorClosed(door);
                    preview.Request(renderFrame, ghost, true);
                    Require(!preview.CellsForFrame(renderFrame++).Contains(behind));
                }

                // 收起建造工具但仍有选中请求时，不能把上一帧的规划格带回单选。
                preview.Request(renderFrame, second, false);
                var restored = preview.CellsForFrame(renderFrame++);
                Require(restored.Count == 101 && restored.Contains(second));
                Require(!restored.Contains(ghost) && !restored.Contains(install.Position) && !restored.Contains(lamp.Position));
                Require(preview.CellsForFrame(renderFrame) == null);
                Require(pawn.health.hediffSet.GetFirstHediffOfDef(effect) == null);
                Require(SSCCorruptionGelEffectUtility.Find(pawn) == null);
            });
        });

        Check("crystal lamp sight excludes walls and closed doors and refreshes occupants on map events", () =>
        {
            WithCrystalLampMap(def, (map, coverage, pawn, lamp) =>
            {
                var cells = new List<IntVec3>();
                CompSSCCrystalLamp.CollectCells(map, lamp.Position, lamp.GetComp<CompGlower>().Props.glowRadius, cells);
                Require(cells.Count == 101 && cells.Contains(lamp.Position));
                Require(cells.Contains(lamp.Position + new IntVec3(5, 0, 2)));
                Require(!cells.Contains(lamp.Position + new IntVec3(5, 0, 3)));

                var marker = pawn.health.AddHediff(effect);
                // 模拟读档时来自外部的同类重复记录。保留原来的首条，关门后不能有任何残留。
                pawn.health.hediffSet.hediffs.Add(HediffMaker.MakeHediff(effect, pawn));
                coverage.FinalizeInit();
                Hediff CurrentMarker() => pawn.health.hediffSet.GetFirstHediffOfDef(effect);
                Require(CurrentMarker() == marker && SSCCorruptionGelEffectUtility.Find(pawn) == null);
                Require(pawn.health.hediffSet.hediffs.Count(h => h.def == effect) == 1);
                var obstacle = Bare<ThingDef>();
                obstacle.size = IntVec2.One;
                obstacle.fillPercent = 1f;
                var door = new Building_Door { def = obstacle, Position = new IntVec3(12, 0, 10) };
                map.edificeGrid.Register(door);
                map.events.Notify_BuildingSpawned(door);
                Require(CurrentMarker() == null);
                CompSSCCrystalLamp.CollectCells(map, lamp.Position, lamp.GetComp<CompGlower>().Props.glowRadius, cells);
                Require(!cells.Contains(door.Position));
                var open = AccessTools.Field(typeof(Building_Door), "openInt");
                open.SetValue(door, true);
                map.events.Notify_DoorOpened(door);
                Require(CurrentMarker() != null);
                open.SetValue(door, false);
                map.events.Notify_DoorClosed(door);
                Require(CurrentMarker() == null);
                map.edificeGrid.DeRegister(door);
                map.events.Notify_BuildingDespawned(door);
                Require(CurrentMarker() != null);

                var wall = new Building { def = obstacle, Position = door.Position };
                map.edificeGrid.Register(wall);
                map.events.Notify_BuildingSpawned(wall);
                Require(CurrentMarker() == null);
                map.edificeGrid.DeRegister(wall);
                map.events.Notify_BuildingDespawned(wall);
                obstacle.fillPercent = .4f;
                map.edificeGrid.Register(wall);
                map.events.Notify_BuildingSpawned(wall);
                Require(CurrentMarker() != null);
            });
        });

        Check("crystal lamp overlap preserves one exposure across power, movement, eligibility and despawn", () =>
        {
            WithCrystalLampMap(def, (map, coverage, pawn, lamp) =>
            {
                var need = GelUseNeed(pawn);
                coverage.FinalizeInit();
                Hediff CurrentMarker() => pawn.health.hediffSet.GetFirstHediffOfDef(effect);
                var marker = CurrentMarker();
                Require(marker != null);
                var other = SpawnTestLamp(def, new IntVec3(18, 0, 10));
                Require(CurrentMarker() == marker);
                TickMeditationHediffs(pawn);
                Near(.0048f, SSCCorruptionGelEffectUtility.Find(pawn).Severity);
                Near(.0008f, need.CurLevel);
                SetTestLamp(lamp, power: false);
                Require(CurrentMarker() == marker);
                SetTestLamp(other, switchedOn: false);
                Require(CurrentMarker() == null);
                SetTestLamp(other);
                marker = CurrentMarker();
                Require(marker != null);
                SetTestLamp(lamp);
                other.GetComp<CompSSCCrystalLamp>().PostDeSpawn(map);
                Require(CurrentMarker() == marker);
                // 再次通电后，移动和离图的回调也应重新生效。
                MoveTestPawn(map, pawn, new IntVec3(11, 0, 10));
                Require(CurrentMarker() == marker);
                MoveTestPawn(map, pawn, new IntVec3(16, 0, 10));
                Require(CurrentMarker() == null);
                MoveTestPawn(map, pawn, lamp.Position);
                Require(CurrentMarker() != null);
                Require(SSCIdentityUtility.TrySetIdentity(pawn, PawnIdentity.Master));
                MoveTestPawn(map, pawn, new IntVec3(12, 0, 10));
                Require(CurrentMarker() == null);
                Require(SSCIdentityUtility.TrySetIdentity(pawn, PawnIdentity.Unset));
                Require(CurrentMarker() != null);
                Require(SSCPersonalityRuntimeUtility.TryBeginMutation(pawn, out var mutation));
                using (mutation) Require(CurrentMarker() == null);
                Require(CurrentMarker() != null);
                var index = AccessTools.Field(typeof(Thing), "mapIndexOrState");
                index.SetValue(pawn, (sbyte)-1);
                map.events.Notify_ThingDespawned(pawn);
                Require(CurrentMarker() == null);
                index.SetValue(pawn, (sbyte)0);
                map.events.Notify_ThingSpawned(pawn);
                Require(CurrentMarker() != null);
                // 实时出现的重复记录同样不能在最后一盏灯拆除后继续生效。
                pawn.health.hediffSet.hediffs.Add(HediffMaker.MakeHediff(effect, pawn));
                lamp.GetComp<CompSSCCrystalLamp>().PostDeSpawn(map);
                Require(CurrentMarker() == null);
            });
        });
    }

    private static void WithCrystalLampMap(ThingDef def, Action<Map, MapComponent_SSCCrystalLamps, Pawn, Building> exercise)
    {
        var map = Bare<Map>();
        map.info = new MapInfo { Size = new IntVec3(25, 1, 25) };
        map.cellIndices = new CellIndices(map);
        map.thingGrid = new ThingGrid(map);
        map.edificeGrid = new EdificeGrid(map);
        map.events = new MapEvents(map);
        map.mapPawns = new MapPawns(map);
        var coverage = new MapComponent_SSCCrystalLamps(map);
        map.components = new List<MapComponent> { coverage };
        var pawn = GelConsumer(true);
        pawn.Position = new IntVec3(14, 0, 10);
        AttachToggleTraining(pawn).ReplaceMasterQualification(true);
        var maps = AccessTools.Field(typeof(Game), "maps");
        var previous = maps.GetValue(Current.Game);
        var originalSize = pawn.def.size;
        try
        {
            // 宿主的精简人类 Def 未经过原版构造，需补上单格尺寸才能真正登记到 ThingGrid。
            pawn.def.size = IntVec2.One;
            maps.SetValue(Current.Game, new List<Map> { map });
            AccessTools.Field(typeof(Thing), "mapIndexOrState").SetValue(pawn, (sbyte)0);
            ((List<Pawn>)map.mapPawns.AllPawnsSpawned).Add(pawn);
            map.thingGrid.Register(pawn);
            Require(map.thingGrid.ThingsListAtFast(pawn.Position).Contains(pawn));
            var lamp = SpawnTestLamp(def, new IntVec3(10, 0, 10));
            exercise(map, coverage, pawn, lamp);
        }
        finally
        {
            coverage.MapRemoved();
            pawn.def.size = originalSize;
            maps.SetValue(Current.Game, previous);
        }
    }

    private static Building SpawnTestLamp(ThingDef def, IntVec3 cell)
    {
        var lamp = new Building { def = def, Position = cell };
        lamp.InitializeComps();
        AccessTools.Field(typeof(Thing), "mapIndexOrState").SetValue(lamp, (sbyte)0);
        lamp.GetComp<CompSSCCrystalLamp>().PostSpawnSetup(false);
        SetTestLamp(lamp);
        return lamp;
    }

    private static void SetTestLamp(Building lamp, bool power = true, bool switchedOn = true)
    {
        // 由原版 ShouldBeLitNow 判定是否应亮灯，只跳过注册渲染网格的步骤。
        var glower = lamp.GetComp<CompGlower>();
        AccessTools.Field(typeof(CompPowerTrader), "powerOnInt").SetValue(lamp.GetComp<CompPowerTrader>(), power);
        AccessTools.Field(typeof(CompFlickable), "switchOnInt").SetValue(lamp.GetComp<CompFlickable>(), switchedOn);
        var lit = AccessTools.PropertyGetter(typeof(CompGlower), "ShouldBeLitNow").Invoke(glower, null);
        AccessTools.Field(typeof(CompGlower), "glowOnInt").SetValue(glower, lit);
        lamp.GetComp<CompSSCCrystalLamp>().ReceiveCompSignal(!power ? "PowerTurnedOff" : !switchedOn ? "FlickedOff" : "PowerTurnedOn");
    }

    private static void MoveTestPawn(Map map, Pawn pawn, IntVec3 target)
    {
        map.thingGrid.Deregister(pawn, doEvenIfDespawned: true);
        AccessTools.Field(typeof(Thing), "positionInt").SetValue(pawn, target);
        map.thingGrid.Register(pawn);
        MapComponent_SSCCrystalLamps.PositionChanged(pawn);
    }
}
