// AI 辅助生成：照灯沿用原版照明状态，地图按格维护有效照射，剂量由设施 Hediff 统一结算。
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace SexSlaveCraft
{
    /// <summary>
    /// 使用同一份 Glower 配置控制普通照明与结晶照射的半径。原版按 comps 的顺序分发信号，
    /// 所以照灯组件必须排在 Glower 后面，避免在断电或操作开关时读到上一次的状态。
    /// </summary>
    public sealed class CompProperties_SSCCrystalLamp : CompProperties_SSCCrystalGlow
    {
        public CompProperties_SSCCrystalLamp() => compClass = typeof(CompSSCCrystalLamp);

        public override void DrawGhost(IntVec3 center, Rot4 rot, ThingDef thingDef, Color ghostCol,
            AltitudeLayer drawAltitude, Thing thing = null)
        {
            // 建造和重装都走 GhostDrawer，后者还可能传入待安装的实体。
            // 只认当前工具和鼠标格，排除其他系统绘制的虚影。照灯占一格，旋转不改变圆心。
            if (Find.DesignatorManager.SelectedDesignator is Designator_Place placing && placing.PlacingDef == thingDef &&
                center == UI.MouseCell())
                Find.CurrentMap?.GetComponent<MapComponent_SSCCrystalLamps>()?.RequestPreview(thingDef, center, placing: true);
        }

        public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
        {
            foreach (string error in base.ConfigErrors(parentDef)) yield return error;
            var glower = parentDef.GetCompProperties<CompProperties_Glower>();
            if (glower == null || !float.IsFinite(glower.glowRadius) || glower.glowRadius <= 0f)
                yield return "Crystal lamps require a positive finite glowRadius.";
            else if (parentDef.comps.IndexOf(glower) > parentDef.comps.IndexOf(this))
                yield return "Place the crystal lamp component after the glower so it observes the updated light state.";
        }
    }

    /// <summary>
    /// 单盏灯负责绘制宝石泛光，向地图报告亮灭和进出地图。其他光源不改变此灯的覆盖。
    /// 同类灯之间的重叠由地图汇总，催眠与恶堕的实际写入由角色的设施 Hediff 负责。
    /// </summary>
    public sealed class CompSSCCrystalLamp : ThingComp
    {
        private CompGlower glower;
        private MapComponent_SSCCrystalLamps coverage;
        internal float Radius => glower.Props.glowRadius;

        public override void PostDraw()
        {
            // Glows 是原版已维护的亮灯状态。绘制时只读缓存，不扫描覆盖格或检查附近角色。
            // 灯芯随供电和开关直接亮灭，传 1 表示使用配置亮度，不套用冥想雕饰的渐变。
            if (parent.Spawned && !parent.BeingTransportedOnGravship && glower?.Glows == true)
                ((CompProperties_SSCCrystalLamp)props).DrawGlow(parent, 1f);
        }

        public override void PostDrawExtraSelectionOverlays()
        {
            // 原版对每个选中对象各调用一次。这里只登记位置，逐盏描边会在重叠区留下内部边线。
            // 断电时仍可查看几何范围，因此不以实际照射是否启用为条件。
            if (parent.Spawned && parent.Map == Find.CurrentMap)
                coverage?.RequestPreview(parent.def, parent.Position, placing: false);
        }

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            glower = parent.GetComp<CompGlower>();
            coverage = parent.Map.GetComponent<MapComponent_SSCCrystalLamps>();
            Refresh();
        }

        // XML 中位于原版 Glower 之后，供电和开关信号到这里时原版已经更新了 Glows。
        // 读档及飞船登图还会刷新一次原版灯光。相同状态的重复通知不重算覆盖。
        public override void ReceiveCompSignal(string signal) => Refresh();
        public override void PostMapInit() => Refresh();
        public override void PostSwapMap() => Refresh();

        private void Refresh()
        {
            // 覆盖由事件更新，与镜头是否能看到灯具无关。不要从 PostDraw 调用 SetActive。
            if (parent.Spawned && !parent.BeingTransportedOnGravship)
                coverage?.SetActive(this, glower?.Glows == true);
        }

        public override void PostDeSpawn(Map map, DestroyMode mode = DestroyMode.Vanish)
        {
            // 原版此时已清空 parent.Map。先断开旧引用，避免卸载标记的通知重入时误用原地图。
            var previous = coverage;
            coverage = null;
            previous?.SetActive(this, false);
        }

        /// <summary>
        /// 清空并复用调用方的格子列表。以建筑所在格为圆心，包含圆心，开门时可以跨房间。
        /// GenSight 不检查终点，所以先用 CanBeSeenOver 排除地图外、墙体和关门自身所在格。
        /// 实际照射与规划预览共用此方法，不读取运行状态或修改健康记录。
        /// </summary>
        internal static void CollectCells(Map map, IntVec3 center, float radius, List<IntVec3> cells)
        {
            cells.Clear();
            int count = GenRadial.NumCellsInRadius(radius);
            for (int i = 0; i < count; i++)
            {
                IntVec3 cell = center + GenRadial.RadialPattern[i];
                if (cell.CanBeSeenOver(map) && GenSight.LineOfSight(center, cell, map, skipFirstCell: true))
                    cells.Add(cell);
            }
        }
    }

    /// <summary>
    /// 地图上的照灯、格子计数和在场角色均为派生数据，不写入存档。
    /// 原版保存角色已有的 Hediff，读档时在各建筑完成初始化后重建覆盖。
    /// </summary>
    public sealed class MapComponent_SSCCrystalLamps : MapComponent
    {
        private const string EffectName = "SSC_Hediff_CorruptionCrystalLamp";
        // 移动是高频入口。只登记有运行照灯的地图，避免逐次遍历地图组件或查找建筑。
        private static readonly ConditionalWeakTable<Map, MapComponent_SSCCrystalLamps> activeMaps = new();
        // 每盏亮灯保留上次贡献的格子。关灯或移走时按旧列表扣回，不能用已经变化的墙门重新推算。
        private readonly Dictionary<CompSSCCrystalLamp, List<IntVec3>> lamps = new();
        // counts 只保留正数。changes 暂存同一次事件引起的增减，先抵消未变化的部分。
        private readonly Dictionary<IntVec3, int> counts = new();
        private readonly Dictionary<IntVec3, int> changes = new();
        // 记录处在范围内的所有角色，包含主人等不受效者。范围内移动不用重复查询资格，
        // 也不会将暂时没有 Hediff 的角色误判成刚进入照射区。
        private readonly HashSet<Pawn> occupants = new();
        private HediffDef effect;
        private bool ready;
        private bool listening;
        private SSCCrystalLampPreview preview;

        public MapComponent_SSCCrystalLamps(Map map) : base(map) { }

        internal void RequestPreview(ThingDef def, IntVec3 center, bool placing)
        {
            // 只有收到首个请求才建立本地图的预览缓存和事件订阅。它们不随存档保存。
            preview ??= new SSCCrystalLampPreview(map, def);
            preview.Request(Time.frameCount, center, placing);
        }

        public override void MapComponentDraw()
        {
            if (preview == null) return;
            // 1.7 在选区和建造虚影之后调用此处。原版按整批格子的四邻接关系画边，
            // 因而每帧只提交一次并集。缓存只省去视线计算，画线仍需逐帧提交。
            var cells = preview.CellsForFrame(Time.frameCount);
            if (cells == null) EndPreview();
            else if (cells.Count > 0) GenDraw.DrawFieldEdges(cells, SSCCrystalLampPreview.EdgeColor);
        }

        public override void MapComponentUpdate()
        {
            // 切图后旧地图收不到绘制回调。进入世界地图时 CurrentMap 还可能保留，
            // 但地图界面已停止绘制，两种情况下都要在更新回调中解除临时订阅。
            if (preview != null && (map != Find.CurrentMap || !WorldRendererUtility.DrawingMap)) EndPreview();
        }

        private void EndPreview()
        {
            preview?.Dispose();
            preview = null;
        }

        public override void FinalizeInit()
        {
            // 生成期间只登记亮灯。到这里墙、门和角色已在格网中，原版也已完成 PostMapInit。
            // 一次性对账保存的标记，连续受照者保留原实例，不在恢复时发放剂量。
            if (ready) return;
            effect = DefDatabase<HediffDef>.GetNamedSilentFail(EffectName);
            ready = true;
            foreach (var pair in lamps)
                Rebuild(pair.Key, pair.Value);
            ApplyChanges(refreshPawns: false);
            foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned.ToArray())
                RefreshPawn(pawn, reconcile: true);
        }

        internal void SetActive(CompSSCCrystalLamp lamp, bool active)
        {
            // 生成、读档和供电通知的先后次序不固定。同一组件重复报告时只能贡献一次。
            if (active)
            {
                if (lamps.ContainsKey(lamp)) return;
                var cells = new List<IntVec3>();
                lamps.Add(lamp, cells);
                if (ready) Rebuild(lamp, cells);
            }
            else
            {
                if (!lamps.Remove(lamp, out var cells)) return;
                Accumulate(cells, -1);
            }
            if (ready) ApplyChanges();
        }

        private void SetListening(bool enabled)
        {
            // 按运行灯数控制订阅。即使暂时没有可见格，也要能收到拆墙或开门的恢复通知。
            if (listening == enabled) return;
            listening = enabled;
            if (enabled)
            {
                activeMaps.Add(map, this);
                map.events.BuildingSpawned += BlockerChanged;
                map.events.BuildingDespawned += BlockerChanged;
                map.events.DoorOpened += BlockerChanged;
                map.events.DoorClosed += BlockerChanged;
                map.events.ThingSpawned += ThingSpawned;
                map.events.ThingDespawned += ThingDespawned;
            }
            else
            {
                activeMaps.Remove(map);
                map.events.BuildingSpawned -= BlockerChanged;
                map.events.BuildingDespawned -= BlockerChanged;
                map.events.DoorOpened -= BlockerChanged;
                map.events.DoorClosed -= BlockerChanged;
                map.events.ThingSpawned -= ThingSpawned;
                map.events.ThingDespawned -= ThingDespawned;
            }
        }

        private void BlockerChanged(Building building)
        {
            // 与 GenGrid.CanBeSeenOver 的完全遮挡条件一致。开门也必须重算原先被挡住的格子。
            if (building.def.Fillage != FillCategory.Full) return;
            CellRect rect = building.OccupiedRect();
            // 多格建筑的定位格可能在半径外。按最近占用格筛选，只有可能相交的灯才重算视线。
            foreach (var pair in lamps)
            {
                IntVec3 center = pair.Key.parent.Position;
                float radius = pair.Key.Radius;
                if (center.DistanceToSquared(rect.ClosestCellTo(center)) <= radius * radius)
                    Rebuild(pair.Key, pair.Value);
            }
            ApplyChanges();
        }

        private void Rebuild(CompSSCCrystalLamp lamp, List<IntVec3> cells)
        {
            Accumulate(cells, -1);
            CompSSCCrystalLamp.CollectCells(map, lamp.parent.Position, lamp.Radius, cells);
            Accumulate(cells, 1);
        }

        private void Accumulate(List<IntVec3> cells, int delta)
        {
            foreach (IntVec3 cell in cells)
                changes[cell] = changes.GetValueOrDefault(cell) + delta;
        }

        private void ApplyChanges(bool refreshPawns = true)
        {
            // 合并一次建筑变化涉及的所有灯，只有 0 ↔ 有覆盖才触碰健康记录。
            // 先完成计数，再通知角色。健康回调可能同步改变地图，不能持有正在遍历的格网列表。
            List<Pawn> affected = null;
            foreach (var pair in changes)
            {
                if (pair.Value == 0) continue;
                int old = counts.GetValueOrDefault(pair.Key);
                int next = old + pair.Value;
                if (next == 0) counts.Remove(pair.Key);
                else counts[pair.Key] = next;
                if (!refreshPawns || (old > 0 && next > 0)) continue;
                foreach (Thing thing in map.thingGrid.ThingsListAtFast(pair.Key))
                    if (thing is Pawn pawn) (affected ??= new()).Add(pawn);
            }
            changes.Clear();
            SetListening(lamps.Count != 0);
            if (affected != null)
                foreach (Pawn pawn in affected)
                    RefreshPawn(pawn);
        }

        private void ThingSpawned(Thing thing)
        {
            if (thing is Pawn pawn) RefreshPawn(pawn, reconcile: true);
        }

        private void ThingDespawned(Thing thing)
        {
            // 此时 pawn.Map 已为空。直接在原地图撤销，避免进入运输容器后继续受照。
            if (thing is Pawn pawn && occupants.Remove(pawn))
                SetEffect(pawn, false);
        }

        internal static void PositionChanged(Pawn pawn)
        {
            // Position 的后置回调只能看到新坐标。用先前登记的范围状态判断是否穿越并集边界，
            // 从一盏灯直接走到另一盏灯时保持原标记，传送也遵循相同规则。
            if (pawn.Map is { } map && activeMaps.TryGetValue(map, out var coverage) &&
                coverage.counts.ContainsKey(pawn.Position) != coverage.occupants.Contains(pawn))
                coverage.RefreshPawn(pawn);
        }

        internal static void RefreshEligibility(Pawn pawn)
        {
            // 身份、空壳和人格变化可能发生在原地，不能使用移动回调的边界过滤。
            if (Scribe.mode == LoadSaveMode.Inactive && pawn?.Map is { } map && activeMaps.TryGetValue(map, out var coverage))
                coverage.RefreshPawn(pawn);
        }

        // 生成和读档时，角色可能携带已有标记，范围外也要核对一次。普通移动只处理已登记者的退出。
        private void RefreshPawn(Pawn pawn, bool reconcile = false)
        {
            if (effect == null || pawn.health == null || pawn.Map != map) return;
            if (!counts.ContainsKey(pawn.Position))
            {
                if (occupants.Remove(pawn) || reconcile) SetEffect(pawn, false);
                return;
            }

            occupants.Add(pawn);
            SetEffect(pawn, SSCCorruptionGelEffectUtility.CanReceive(pawn));
        }

        // 只操作照灯专属 Def，离开时保留冥想标记和已经获得的共用催眠。
        private void SetEffect(Pawn pawn, bool enabled)
        {
            var health = pawn.health;
            if (health == null || effect == null) return;
            Hediff first = null;
            List<Hediff> duplicates = null;
            foreach (Hediff record in health.hediffSet.hediffs)
            {
                if (record.def != effect) continue;
                if (first == null) first = record;
                else (duplicates ??= new()).Add(record);
            }

            // 正常情况下只有一份。存档或外部修改留下重复记录时，先移除副本再决定是否保留首条。
            // 只删除本次收集到的实例，不能把健康通知中新挂的记录当作旧副本一并删除。
            if (duplicates != null)
                foreach (Hediff duplicate in duplicates)
                    if (pawn.health == health && health.hediffSet.hediffs.Contains(duplicate))
                        health.RemoveHediff(duplicate);

            if (pawn.health != health) return;
            if (enabled && first == null) health.AddHediff(effect);
            else if (!enabled && first != null && (duplicates == null || health.hediffSet.hediffs.Contains(first)))
                health.RemoveHediff(first);
        }

        public override void MapRemoved()
        {
            EndPreview();
            SetListening(false);
            counts.Clear();
            lamps.Clear();
            // 已经转入另一张地图的角色由新地图接管，原地图不能再撤掉其新标记。
            foreach (Pawn pawn in occupants.ToArray())
                if (pawn.Map == map || !pawn.Spawned) SetEffect(pawn, false);
            occupants.Clear();
        }
    }
}
