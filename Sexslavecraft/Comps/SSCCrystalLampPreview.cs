// AI 辅助生成：照灯布置和选中预览只读取几何覆盖，不参与实际照射或健康结算。
using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace SexSlaveCraft
{
    /// <summary>
    /// 当前地图的一次预览。原版先逐个绘制选中对象，再绘制建造虚影，最后调用 MapComponentDraw。
    /// 收齐本帧请求后只提交一次边界，重新安装时的虚影优先于原位置的选中请求。
    /// </summary>
    internal sealed class SSCCrystalLampPreview : IDisposable
    {
        // #E0529C，边线不透明度 85%。只给合并后的原版边界材质着色。
        internal static readonly Color EdgeColor = new(224f / 255f, 82f / 255f, 156f / 255f, .85f);

        private readonly Map map;
        private readonly ThingDef lampDef;
        private readonly float radius;
        private readonly HashSet<IntVec3> selected = new();
        private IntVec3 ghost = IntVec3.Invalid;
        private int requestFrame = -1;

        // origins 是上次重建时的灯位快照，selected 是本帧请求。分开保存才能跨帧判断选区变化。
        // cells 的前 fixedCells.Count 项与 fixedCells 一一对应，尾部只放虚影独有格。
        // scratch 每次只暂存一盏灯的可见格，避免在鼠标移动时反复分配列表。
        private readonly HashSet<IntVec3> origins = new();
        private readonly HashSet<IntVec3> fixedCells = new();
        private readonly List<IntVec3> cells = new();
        private readonly List<IntVec3> scratch = new();
        private IntVec3 cachedGhost = IntVec3.Invalid;
        private bool planning;
        private bool dirty = true;

        internal SSCCrystalLampPreview(Map map, ThingDef lampDef)
        {
            this.map = map;
            this.lampDef = lampDef;
            radius = lampDef.GetCompProperties<CompProperties_Glower>().glowRadius;
            // 实际照射在最后一盏灯熄灭时停止监听。预览期间仍需跟踪断电灯和未完工建筑。
            map.events.ThingSpawned += SourceChanged;
            map.events.ThingDespawned += SourceChanged;
            map.events.BuildingSpawned += BlockerChanged;
            map.events.BuildingDespawned += BlockerChanged;
            map.events.DoorOpened += BlockerChanged;
            map.events.DoorClosed += BlockerChanged;
        }

        public void Dispose()
        {
            map.events.ThingSpawned -= SourceChanged;
            map.events.ThingDespawned -= SourceChanged;
            map.events.BuildingSpawned -= BlockerChanged;
            map.events.BuildingDespawned -= BlockerChanged;
            map.events.DoorOpened -= BlockerChanged;
            map.events.DoorClosed -= BlockerChanged;
        }

        internal void Request(int frame, IntVec3 center, bool placing)
        {
            // 游戏暂停时鼠标和选区仍能变化，使用渲染帧号，不依赖游戏 tick。
            if (requestFrame != frame)
            {
                requestFrame = frame;
                selected.Clear();
                ghost = IntVec3.Invalid;
            }
            if (placing) ghost = center;
            else selected.Add(center);
        }

        /// <summary>
        /// 在本帧请求收齐后调用。返回的列表只供立即绘制，调用方不能修改或跨帧持有。
        /// 空列表表示预览仍在进行但没有可画的格子，null 表示本帧没有请求，可以释放订阅。
        /// </summary>
        internal List<IntVec3> CellsForFrame(int frame)
        {
            if (requestFrame != frame) return null;
            // 有虚影就按全图规划，忽略同帧选区，避免重装时同时绘制两套边界。
            // 离开布置模式须重建，即使选区未变，也要剔除蓝图、框架和旧虚影。
            bool placing = ghost.IsValid;
            if (dirty || planning != placing || (!placing && !selected.SetEquals(origins)))
            {
                planning = placing;
                RebuildFixedCells();
                dirty = false;
            }

            if (placing && cachedGhost != ghost)
            {
                // 每次只替换一个半径内的尾部。固定区域即使有数千格，也不需要复制或重新计算。
                cells.RemoveRange(fixedCells.Count, cells.Count - fixedCells.Count);
                CompSSCCrystalLamp.CollectCells(map, ghost, radius, scratch);
                foreach (IntVec3 cell in scratch)
                    if (!fixedCells.Contains(cell)) cells.Add(cell);
                cachedGhost = ghost;
            }
            return cells;
        }

        private void RebuildFixedCells()
        {
            origins.Clear();
            if (planning)
            {
                // 按 Def 直接取地图索引，包括已关闭、未通电的灯，以及安装和重装的蓝图。
                AddSources(lampDef);
                AddSources(lampDef.blueprintDef);
                AddSources(lampDef.installBlueprintDef);
                AddSources(lampDef.frameDef);
            }
            else origins.UnionWith(selected);

            fixedCells.Clear();
            cells.Clear();
            foreach (IntVec3 center in origins)
            {
                CompSSCCrystalLamp.CollectCells(map, center, radius, scratch);
                foreach (IntVec3 cell in scratch)
                    if (fixedCells.Add(cell)) cells.Add(cell);
            }
            // 固定并集变化会改变虚影的独有格，即使鼠标没动也要重算尾部。
            cachedGhost = IntVec3.Invalid;
        }

        private void AddSources(ThingDef def)
        {
            if (def == null) return;
            foreach (Thing thing in map.listerThings.ThingsOfDef(def))
                origins.Add(thing.Position);
        }

        private void SourceChanged(Thing thing)
        {
            // 单选和多选由本帧选区决定。全图规划才需要监听灯位增删，
            // 连续的蓝图、框架和成品变更只置一次失效标记，下次绘制时读取最终布局。
            if (!planning || dirty) return;
            ThingDef def = thing.def;
            if (def == lampDef || def == lampDef.blueprintDef || def == lampDef.installBlueprintDef || def == lampDef.frameDef)
                dirty = true;
        }

        private void BlockerChanged(Building building)
        {
            if (dirty || building.def.Fillage != FillCategory.Full) return;
            CellRect rect = building.OccupiedRect();
            float limit = radius * radius;
            // 关闭的门本身不在可见格中，打开后仍要扩展边界。按占地矩形最近格判断，
            // 也能覆盖中心在范围外、边缘伸入范围内的多格建筑。
            // 同一处遮挡可能同时影响虚影与固定灯，失效虚影后仍需继续检查固定灯。
            if (cachedGhost.IsValid && cachedGhost.DistanceToSquared(rect.ClosestCellTo(cachedGhost)) <= limit)
                cachedGhost = IntVec3.Invalid;
            foreach (IntVec3 center in origins)
            {
                if (center.DistanceToSquared(rect.ClosestCellTo(center)) > limit) continue;
                dirty = true;
                return;
            }
        }
    }
}
