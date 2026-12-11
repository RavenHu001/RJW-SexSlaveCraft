// AI 辅助生成：冥想覆盖同时决定设施 Hediff 与装饰的常亮状态。
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace SexSlaveCraft
{
    public sealed class CompProperties_SSCMeditationDecoration : CompProperties
    {
        public GraphicData glowGraphic;

        public CompProperties_SSCMeditationDecoration() => compClass = typeof(CompSSCMeditationDecoration);
    }

    public sealed class CompSSCMeditationDecoration : ThingComp
    {
        // 运行时计数由地图组件随冥想覆盖维护，读档后按恢复的步骤重建。
        private int eligibleMeditatorCount;

        internal static ThingDef DecorationDef =>
            DefDatabase<ThingDef>.GetNamedSilentFail("SSC_CorruptionCrystalMeditationDecoration");

        internal bool IsGlowing => eligibleMeditatorCount > 0;

        internal void ChangeEligibleMeditatorCount(int delta)
        {
            bool wasGlowing = IsGlowing;
            eligibleMeditatorCount += delta;
            // 同一装饰附近的冥想者共用发光网格，只在首次点亮或最后熄灭时重建。
            if (wasGlowing != IsGlowing && parent.Map is Map map)
                parent.DirtyMapMesh(map);
        }

        public override void PostPrintOnto(SectionLayer layer)
        {
            // 叠层与底图按同一建筑位置印入静态网格，沿用人物和前景物件的深度遮挡。
            if (IsGlowing)
                ((CompProperties_SSCMeditationDecoration)props).glowGraphic?.Graphic.Print(layer, parent, 0f);
        }

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            // 地图加载完成后统一恢复，届时其他装饰和角色也已经生成。
            if (!respawningAfterLoad)
                parent.Map.GetComponent<MapComponent_SSCMeditationDecorations>().RefreshNearby(parent.Position);
        }

        public override void PostDeSpawn(Map map, DestroyMode mode = DestroyMode.Vanish)
        {
            base.PostDeSpawn(map, mode);
            // 原版先从 ThingGrid 移除建筑，再通知组件。剩余覆盖可直接从格网求得。
            map.GetComponent<MapComponent_SSCMeditationDecorations>().RefreshNearby(parent.Position);
        }
    }

    public sealed class MapComponent_SSCMeditationDecorations : MapComponent
    {
        // 设施效果按角色和装饰的地面距离判定。焦点选择及装饰互助范围由原版另行计算。
        private const float Radius = 3.9f;
        private static readonly HashSet<CompSSCMeditationDecoration> NoSources = new();
        private readonly Dictionary<Pawn, Meditation> meditators = new();

        private sealed class Meditation
        {
            public JobDriver_Meditate Driver;
            public HashSet<CompSSCMeditationDecoration> Sources = NoSources;
        }

        public MapComponent_SSCMeditationDecorations(Map map) : base(map) { }

        internal static void RefreshEligibility(Pawn pawn)
        {
            // 主人的冥想步骤也保留登记，退出主人身份可以直接刷新当事人。
            if (Scribe.mode == LoadSaveMode.Inactive && pawn?.jobs?.curDriver is JobDriver_Meditate)
                pawn.Map?.GetComponent<MapComponent_SSCMeditationDecorations>()?.RefreshRegisteredPawn(pawn);
        }

        public override void FinalizeInit()
        {
            base.FinalizeInit();
            // SetupToils 会在读档时重建步骤，但不会重新执行步骤的开始动作。
            // 建筑和角色都已生成后，根据恢复的步骤校正已保存的 Hediff 与运行期登记。
            foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned.ToArray())
            {
                if (pawn.jobs?.curDriver is JobDriver_Meditate driver && SSCMeditationToilPatch.IsMeditating(driver))
                    Begin(driver);
                else
                    SetEffect(pawn, false);
            }
        }

        internal void Begin(JobDriver_Meditate driver)
        {
            Pawn pawn = driver.pawn;
            if (!meditators.TryGetValue(pawn, out Meditation meditation))
                meditators.Add(pawn, meditation = new Meditation());
            meditation.Driver = driver;
            RefreshRegisteredPawn(pawn);
        }

        internal void End(JobDriver_Meditate driver)
        {
            Pawn pawn = driver.pawn;
            // 结束动作只清理这次登记，避免旧任务清掉同一角色的新任务效果。
            if (meditators.TryGetValue(pawn, out Meditation meditation) && meditation.Driver == driver)
            {
                meditators.Remove(pawn);
                UpdateCoverage(pawn, meditation, NoSources);
            }
        }

        internal void RefreshNearby(IntVec3 center)
        {
            if (meditators.Count == 0)
                return;

            // 健康回调可能结束任务，先取得本次变动涉及的角色再更新健康记录。
            foreach (Pawn pawn in meditators.Keys.Where(pawn => pawn.Position.InHorDistOf(center, Radius)).ToArray())
                RefreshRegisteredPawn(pawn);
        }

        internal void RefreshRegisteredPawn(Pawn pawn)
        {
            if (meditators.TryGetValue(pawn, out Meditation meditation))
                UpdateCoverage(pawn, meditation, FindSources(pawn));
        }

        private HashSet<CompSSCMeditationDecoration> FindSources(Pawn pawn)
        {
            if (!SSCCorruptionGelEffectUtility.CanReceive(pawn) ||
                CompSSCMeditationDecoration.DecorationDef is not ThingDef decoration)
                return NoSources;

            HashSet<CompSSCMeditationDecoration> sources = null;
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(pawn.Position, Radius, useCenter: true))
            {
                if (cell.InBounds(map) && cell.GetFirstThing(map, decoration)?.TryGetComp<CompSSCMeditationDecoration>() is { } source)
                    (sources ??= new()).Add(source);
            }
            return sources ?? NoSources;
        }

        private static void UpdateCoverage(Pawn pawn, Meditation meditation, HashSet<CompSSCMeditationDecoration> sources)
        {
            // 健康通知可能同步结束原任务。先更新登记和点亮贡献，结束动作就能撤销正确的来源。
            HashSet<CompSSCMeditationDecoration> previous = meditation.Sources;
            meditation.Sources = sources;
            foreach (var source in previous)
                if (!sources.Contains(source))
                    source.ChangeEligibleMeditatorCount(-1);
            foreach (var source in sources)
                if (!previous.Contains(source))
                    source.ChangeEligibleMeditatorCount(1);

            SetEffect(pawn, sources.Count > 0);
        }

        private static void SetEffect(Pawn pawn, bool covered)
        {
            HediffDef def = HediffComp_SSCMeditationDecoration.EffectDef;
            if (def == null || pawn.health == null)
                return;

            Hediff effect = pawn.health.hediffSet.GetFirstHediffOfDef(def);
            if (covered && effect == null)
                pawn.health.AddHediff(def);
            else if (!covered && effect != null)
                pawn.health.RemoveHediff(effect);
        }
    }
}
