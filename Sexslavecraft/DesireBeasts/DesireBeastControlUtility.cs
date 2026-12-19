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
        /// <summary>只读身体标记。放生、失去阵营或暂时离图都不删除成长记录。</summary>
        internal static Hediff_DesireBeast FindOn(Pawn pawn)
            => pawn?.RaceProps?.Animal == true && DesireBeastDefOf.SSC_Hediff_DesireBeast != null
                ? pawn.health?.hediffSet?.GetFirstHediffOfDef(DesireBeastDefOf.SSC_Hediff_DesireBeast) as Hediff_DesireBeast
                : null;

        // 接近、预热阶段频繁调用的检查不遍历任务列表。正式选择、开读条和提交另查托管及借用。
        internal static bool ColonyAnimal(Pawn p) => p is { Spawned: true, Dead: false, IsColonyAnimal: true }
            && p.RaceProps.IsFlesh && p.HostFaction == null;

        // 已改造动物沿用原来的指挥条件。当前属于玩家也可能只是任务托管，不能直接开放命令。
        internal static bool Owned(Pawn p) => ColonyAnimal(p) && !p.IsQuestLodger();

        /// <summary>允许下令时仍服从原版强制行为。牵引和商队启程期间不能抢回正在执行的任务。</summary>
        internal static bool Available(Pawn p) => Owned(p) && !p.Downed && !p.InMentalState &&
            !p.Deathresting && !p.IsBurning() && p.roping?.IsRoped != true &&
            !p.IsFormingCaravan() && (p.GetLord()?.AllowsDrafting(p) ?? true);

        // 世界中非当前地图的排队工作也要继续执行。菜单另外检查当前地图与 Lord 的许可。
        internal static bool CanOrder(Hediff_DesireBeast mark, Map map) => mark.pawn.Map == map &&
            FindOn(mark.pawn) == mark && Available(mark.pawn) && FloatMenuMakerMap.ShouldGenerateFloatMenuForPawn(mark.pawn);

        // SSC 从不改写 CanTakeOrder，所以这里能识别 VEF 等模组独立授予的有效控制权。
        internal static bool ExternalControl(Pawn pawn) => pawn.CanTakeOrder;

        /// <summary>只填空缺的控制器。加载期间等待原版恢复 Pawn.drafter，防止建出第二份实例。</summary>
        internal static void EnsureController(Hediff_DesireBeast mark)
        {
            Pawn pawn = mark.pawn;
            if (pawn.drafter != null || Scribe.mode != LoadSaveMode.Inactive || !Owned(pawn)) return;
            mark.OwnController = pawn.drafter = new Pawn_DraftController(pawn);
        }

        /// <summary>周期兜底处理读档、重新驯服和临时失控。正常的入队、出队校验不依赖本周期。</summary>
        internal static void Maintain(Hediff_DesireBeast mark)
        {
            var pawn = mark.pawn;
            if (pawn.drafter == null) EnsureController(mark);
            if (pawn.Drafted && !ExternalControl(pawn) && !Available(pawn)) pawn.drafter.Drafted = false;
            else mark.Orders.Maintain(pawn);
        }

        /// <summary>
        /// 移除改造或施放回滚时，只撤销 SSC 独有的命令与创建的控制器。
        /// 解除征召本身会清理任务，若外部仍能控制则保留该征召并逐项取消 SSC 工作。
        /// </summary>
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
