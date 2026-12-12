using RimWorld;
using Verse;
using Verse.AI;

namespace SexSlaveCraft
{
    /// <summary>
    /// 首次自行进入由 Building_Enterable.SelectPawn 直接下令。若命令被打断而指派仍在，
    /// 原版 WorkGiver_EnterBuilding 可为被指派者重新创建 EnterBuilding 任务。
    /// </summary>
    /// <remarks>
    /// 两项工作与舱体一同受 Biotech 条件限制。仅在工作查询时解析建筑定义，避免未启用 DLC
    /// 时提前加载。按单一 ThingDef 查询地图索引，不对其他可进入建筑执行本舱的资格检查。
    /// </remarks>
    public sealed class WorkGiver_SSCEnterConversionPod : WorkGiver_EnterBuilding
    {
        public override ThingRequest PotentialWorkThingRequest =>
            ThingRequest.ForDef(DefDatabase<ThingDef>.GetNamed("SSC_ConversionPod"));
    }

    /// <summary>
    /// 搬运工按舱体寻找任务。基类从 SelectedPawn 取得目标，检查是否为囚犯或需要协助，
    /// 复核预留与可达性，再创建 CarryToBuilding。清醒囚犯也走这条路径，无需额外打倒或麻醉。
    /// </summary>
    public sealed class WorkGiver_SSCCarryToConversionPod : WorkGiver_CarryToBuilding
    {
        public override ThingRequest PotentialWorkThingRequest =>
            ThingRequest.ForDef(DefDatabase<ThingDef>.GetNamed("SSC_ConversionPod"));
    }
}
