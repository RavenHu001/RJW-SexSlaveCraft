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

        /// <summary>
        /// 从当前身体取得已提交的改造。施放期间 PostAdd 先于冷却入账，此时 FindOn 已能看到记录，
        /// 却不能据此减缓衰老或发放 PNA。放生不影响身体效果，故这里不检查玩家归属。
        /// 已在遍历健康列表的调用者直接对当前项使用 IsActiveOn，避免从头重查。
        /// </summary>
        internal static Hediff_DesireBeast ActiveOn(Pawn pawn)
        {
            var mark = FindOn(pawn);
            return mark != null && mark.IsActiveOn(pawn) ? mark : null;
        }

        // 接近、预热阶段频繁调用的检查不遍历任务列表。正式选择、开读条和提交另查托管及借用。
        internal static bool ColonyAnimal(Pawn p) => p is { Spawned: true, Dead: false, IsColonyAnimal: true }
            && p.RaceProps.IsFlesh && p.HostFaction == null;

        // 已改造动物沿用原来的指挥条件。当前属于玩家也可能只是任务托管，不能直接开放命令。
        internal static bool Owned(Pawn p) => ColonyAnimal(p) && !p.IsQuestLodger();

        // 组建远行队和独立撤离走不同的 Lord。原版 ExitMap 等任务仍可能允许征召，
        // 因此在共同入口显式让路，旧菜单、排队任务和执行中的 SSC 命令也沿用这个判断。
        // RJW 配种目标不接收 SSC 指令，不能用这组条件决定其能否参与互动。
        internal static bool Available(Pawn p) => Owned(p) && !p.Downed && !p.InMentalState &&
            !p.Deathresting && !p.IsBurning() && p.roping?.IsRoped != true &&
            !p.IsFormingCaravan() && !PawnUtility.IsExitingMap(p) && (p.GetLord()?.AllowsDrafting(p) ?? true);

        /// <summary>
        /// 只在创建新命令时取当前标记。把查找和菜单准入放在一起，避免先查标记再按同一个 Def 扫第二遍。
        /// 任务执行仍用 Available，玩家切换视角不应中断另一张地图上已排队的工作。
        /// </summary>
        internal static Hediff_DesireBeast OrderableMark(Pawn actor, Map map)
        {
            var mark = FindOn(actor);
            return mark != null && mark.pawn == actor && actor.Map == map &&
                Available(actor) && FloatMenuMakerMap.ShouldGenerateFloatMenuForPawn(actor) ? mark : null;
        }

        // 旧按钮和延迟回调必须认原实例。即便同一动物立刻重新改造，也不能把旧授权转给新标记。
        internal static bool CanOrder(Hediff_DesireBeast mark, Map map) =>
            mark != null && OrderableMark(mark.pawn, map) == mark;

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
