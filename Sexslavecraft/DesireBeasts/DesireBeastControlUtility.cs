// AI 辅助生成
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace SexSlaveCraft
{
    // 身份、当前状态和发令资格分别查询。SSC 不修改原版的玩家控制身份。
    internal static class DesireBeastControlUtility
    {
        internal static Hediff_DesireBeast FindOn(Pawn pawn)
            => pawn?.RaceProps?.Animal == true && DesireBeastDefOf.SSC_Hediff_DesireBeast != null
                ? pawn.health?.hediffSet?.GetFirstHediffOfDef(DesireBeastDefOf.SSC_Hediff_DesireBeast) as Hediff_DesireBeast
                : null;

        internal static bool Owned(Pawn p) => p is { Spawned: true, Dead: false, IsColonyAnimal: true }
            && p.RaceProps.IsFlesh && p.HostFaction == null && !p.IsQuestLodger();

        internal static bool Available(Pawn p) => Owned(p) && !p.Downed && !p.InMentalState &&
            !p.Deathresting && !p.IsBurning() && p.roping?.IsRoped != true &&
            !p.IsFormingCaravan() && (p.GetLord()?.AllowsDrafting(p) ?? true);

        // 世界中非当前地图的排队工作也要继续执行。菜单另外检查当前地图与 Lord 的许可。
        internal static bool CanOrder(Hediff_DesireBeast mark, Map map) => mark.pawn.Map == map &&
            FindOn(mark.pawn) == mark && Available(mark.pawn) && FloatMenuMakerMap.ShouldGenerateFloatMenuForPawn(mark.pawn);

        internal static bool ExternalControl(Pawn pawn) => pawn.CanTakeOrder;

        internal static void EnsureController(Hediff_DesireBeast mark)
        {
            Pawn pawn = mark.pawn;
            if (pawn.drafter != null || Scribe.mode != LoadSaveMode.Inactive || !Owned(pawn)) return;
            mark.OwnController = pawn.drafter = new Pawn_DraftController(pawn);
        }

        internal static void Maintain(Hediff_DesireBeast mark)
        {
            var pawn = mark.pawn;
            if (pawn.drafter == null) EnsureController(mark);
            if (pawn.Drafted && !ExternalControl(pawn) && !Available(pawn)) pawn.drafter.Drafted = false;
            else mark.Orders.Maintain(pawn);
        }

        internal static void Release(Hediff_DesireBeast mark)
        {
            var pawn = mark.pawn;
            if (pawn.Dead || pawn.Destroyed || FindOn(pawn) != null) return;
            bool external = ExternalControl(pawn);
            if (!pawn.Drafted || external) mark.Orders.Cancel(pawn);
            if (external) return;
            if (pawn.Drafted) pawn.drafter.Drafted = false;
            if (pawn.drafter == mark.OwnController) pawn.drafter = null;
        }
    }
}
