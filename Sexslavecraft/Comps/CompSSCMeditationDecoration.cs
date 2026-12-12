// AI 辅助生成：冥想覆盖同时决定设施 Hediff 与装饰的常亮状态。
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace SexSlaveCraft
{
    public sealed class CompProperties_SSCMeditationDecoration : CompProperties
    {
        public GraphicData glowGraphic;
        private Mesh glowMesh;

        public CompProperties_SSCMeditationDecoration() => compClass = typeof(CompSSCMeditationDecoration);

        internal Mesh GlowMesh => glowMesh ??= CreateGlowMesh(glowGraphic.drawSize);

        private static Mesh CreateGlowMesh(Vector2 size)
        {
            float halfWidth = size.x * .5f;
            float halfHeight = size.y * .5f;
            // 与原版 Printer_Plane 相同的顶点坡度，配合 Def 中已验收的深度偏移。
            const float topAltitudeBias = .01f;
            var mesh = new Mesh
            {
                name = "SSC crystal ornament halo",
                vertices = new[]
                {
                    new Vector3(-halfWidth, 0f, -halfHeight),
                    new Vector3(-halfWidth, topAltitudeBias, halfHeight),
                    new Vector3(halfWidth, topAltitudeBias, halfHeight),
                    new Vector3(halfWidth, 0f, -halfHeight)
                },
                uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right },
                colors = new[] { Color.white, Color.white, Color.white, Color.white }
            };
            mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    public sealed class CompSSCMeditationDecoration : ThingComp
    {
        private const int FadeInTicks = 20;
        private const int FadeOutTicks = 30;
        private static MaterialPropertyBlock glowProperties;

        // 运行时计数由地图组件随冥想覆盖维护，读档后按恢复的步骤重建。
        private int eligibleMeditatorCount;
        private int transitionStartTick;
        private float transitionStartBrightness;

        internal static ThingDef DecorationDef =>
            DefDatabase<ThingDef>.GetNamedSilentFail("SSC_CorruptionCrystalMeditationDecoration");

        internal bool HasEligibleMeditator => eligibleMeditatorCount > 0;

        internal void ChangeEligibleMeditatorCount(int delta, bool animateGlow = true)
        {
            int nextCount = eligibleMeditatorCount + delta;
            bool willGlow = nextCount > 0;
            if (HasEligibleMeditator != willGlow)
            {
                int now = Find.TickManager.TicksGame;
                // 从改变资格前的可见亮度接续，半途反转时维持亮度连续。
                transitionStartBrightness = animateGlow ? GlowBrightnessAt(now) : (willGlow ? 1f : 0f);
                transitionStartTick = now;
            }
            eligibleMeditatorCount = nextCount;
        }

        internal float GlowBrightnessAt(int tick)
        {
            float target = HasEligibleMeditator ? 1f : 0f;
            if (transitionStartBrightness == target)
                return target;

            int duration = HasEligibleMeditator ? FadeInTicks : FadeOutTicks;
            return Mathf.SmoothStep(transitionStartBrightness, target, (tick - transitionStartTick) / (float)duration);
        }

        public override void PostDraw()
        {
            if (!parent.Spawned || (!HasEligibleMeditator && transitionStartBrightness == 0f))
                return;

            float brightness = GlowBrightnessAt(Find.TickManager.TicksGame);
            if (brightness == (HasEligibleMeditator ? 1f : 0f))
                transitionStartBrightness = brightness;
            if (brightness <= 0f)
                return;

            var properties = (CompProperties_SSCMeditationDecoration)props;
            if (properties.glowGraphic?.Graphic is not Graphic graphic)
                return;

            Material material = graphic.MatSingle;
            Color color = material.color;
            color.a *= brightness;
            glowProperties ??= new MaterialPropertyBlock();
            glowProperties.SetColor(ShaderPropertyIDs.Color, color);

            // 原装饰不可旋转，使用与静态叠图相同的中心、UV 和深度。
            Vector3 center = parent.TrueCenter() + graphic.DrawOffset(parent.Rotation);
            Graphics.DrawMesh(properties.GlowMesh, Matrix4x4.Translate(center), material, 0, null, 0, glowProperties);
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
            transitionStartBrightness = 0f;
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
                    Begin(driver, animateGlow: false);
                else
                    SetEffect(pawn, false);
            }
        }

        internal void Begin(JobDriver_Meditate driver, bool animateGlow = true)
        {
            Pawn pawn = driver.pawn;
            if (!meditators.TryGetValue(pawn, out Meditation meditation))
                meditators.Add(pawn, meditation = new Meditation());
            meditation.Driver = driver;
            RefreshRegisteredPawn(pawn, animateGlow);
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

        internal void RefreshRegisteredPawn(Pawn pawn, bool animateGlow = true)
        {
            if (meditators.TryGetValue(pawn, out Meditation meditation))
                UpdateCoverage(pawn, meditation, FindSources(pawn), animateGlow);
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

        private static void UpdateCoverage(Pawn pawn, Meditation meditation, HashSet<CompSSCMeditationDecoration> sources, bool animateGlow = true)
        {
            // 健康通知可能同步结束原任务。先更新登记和点亮贡献，结束动作就能撤销正确的来源。
            HashSet<CompSSCMeditationDecoration> previous = meditation.Sources;
            meditation.Sources = sources;
            foreach (var source in previous)
                if (!sources.Contains(source))
                    source.ChangeEligibleMeditatorCount(-1, animateGlow);
            foreach (var source in sources)
                if (!previous.Contains(source))
                    source.ChangeEligibleMeditatorCount(1, animateGlow);

            SetEffect(pawn, sources.Count > 0);
        }

        private static void SetEffect(Pawn pawn, bool covered)
        {
            HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail("SSC_Hediff_CorruptionCrystalMeditationDecoration");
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
