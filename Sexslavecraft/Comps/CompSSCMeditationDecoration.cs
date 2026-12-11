// AI 辅助生成：装饰变动只刷新附近正在执行冥想步骤的角色。
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace SexSlaveCraft
{
    public sealed class CompProperties_SSCMeditationDecoration : CompProperties
    {
        public CompProperties_SSCMeditationDecoration() => compClass = typeof(CompSSCMeditationDecoration);
    }

    public sealed class CompSSCMeditationDecoration : ThingComp
    {
        internal static ThingDef DecorationDef =>
            DefDatabase<ThingDef>.GetNamedSilentFail("SSC_CorruptionCrystalMeditationDecoration");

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
        private readonly Dictionary<Pawn, JobDriver_Meditate> meditators = new();

        public MapComponent_SSCMeditationDecorations(Map map) : base(map) { }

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
            meditators[driver.pawn] = driver;
            RefreshRegisteredPawn(driver.pawn);
        }

        internal void End(JobDriver_Meditate driver)
        {
            Pawn pawn = driver.pawn;
            // 结束动作只清理这次登记，避免旧任务清掉同一角色的新任务效果。
            if (meditators.TryGetValue(pawn, out JobDriver_Meditate current) && current == driver)
            {
                meditators.Remove(pawn);
                SetEffect(pawn, false);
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
            if (meditators.ContainsKey(pawn))
                SetEffect(pawn, IsCovered(pawn.Position));
        }

        private bool IsCovered(IntVec3 position)
        {
            ThingDef decoration = CompSSCMeditationDecoration.DecorationDef;
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(position, Radius, useCenter: true))
            {
                if (cell.InBounds(map) && cell.GetFirstThing(map, decoration) != null)
                    return true;
            }
            return false;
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
