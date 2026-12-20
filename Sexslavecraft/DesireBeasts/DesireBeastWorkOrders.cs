// AI 辅助生成
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace SexSlaveCraft
{
    // 单选未征召工作仅接入搬运扫描器和 RJW 配种菜单，不开放全部人类工作。
    public sealed class FloatMenuOptionProvider_SSCDesireBeast : FloatMenuOptionProvider
    {
        protected override bool Drafted => false;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;

        public override bool SelectedPawnValid(Pawn pawn, FloatMenuContext context)
        {
            if (!base.SelectedPawnValid(pawn, context) || pawn.Map != context.map) return false;
            // 原版可能在同一次菜单构造中多次取合法成员。若其他提供器在此期间替换了
            // 标记，不能用新实例替原菜单续权。VEF 独立控制的动物可能没有 SSC 快照。
            return DesireBeastOrders.TryCaptured(pawn, out var captured)
                ? captured.Mark != null && captured.Valid
                : DesireBeastControlUtility.OrderableMark(pawn, context.map) != null;
        }

        // 优先沿用菜单开始时的地图、征召状态和版本号。这里只取快照，预览和点击
        // 仍各自检查 Valid。没有 SSC 上下文时才为原版已筛选的独立可控动物创建快照。
        private static DesireBeastOrders.Selection Selected(Pawn actor)
        {
            // 原版会重新过滤 FirstSelectedPawn。资格刚刚失效时可能已经没有首选成员。
            if (actor == null) return default;
            return DesireBeastOrders.TryCaptured(actor, out var captured) ? captured : new DesireBeastOrders.Selection(actor);
        }

        // 只在 Pawn 重载生成两个方向的入口。Thing 重载仍只处理搬运，避免同一动物出现两套菜单。
        public override IEnumerable<FloatMenuOption> GetOptionsFor(Pawn clickedPawn, FloatMenuContext context)
            => DesireBeastMatingMenu.Options(Selected(context.FirstSelectedPawn), clickedPawn);

        protected override FloatMenuOption GetSingleOptionFor(Thing clickedThing, FloatMenuContext context)
        {
            if (clickedThing is Pawn || !clickedThing.def.EverHaulable || !clickedThing.Spawned) return null;
            var s = Selected(context.FirstSelectedPawn);
            if (!s.Valid || s.WasDrafted || s.Mark == null) return null;
            var giver = clickedThing is Corpse ? DesireBeastDefOf.HaulCorpses : DesireBeastDefOf.HaulGeneral;
            if (!giver.directOrderable || !(giver.Worker is WorkGiver_Scanner scanner)) return null;
            // 预览和点击分别调用一次。点击时储区、预约、数量和可达性都可能变化，不能提交预览生成的旧 Job。
            Job TryHaul()
            {
                if (!s.Valid || !clickedThing.Spawned || clickedThing.Map != context.map ||
                    s.Actor.carryTracker == null || s.Actor.carryTracker.MaxStackSpaceEver(clickedThing.def) <= 0 ||
                    scanner.ShouldSkip(s.Actor, forced: true) ||
                    (!scanner.PotentialWorkThingRequest.Accepts(clickedThing) &&
                     scanner.PotentialWorkThingsGlobal(s.Actor)?.Contains(clickedThing) != true)) return null;
                if (clickedThing.IsForbidden(s.Actor))
                {
                    JobFailReason.Is("CannotPrioritizeForbidden".Translate(clickedThing.Label, clickedThing));
                    return null;
                }
                return scanner.JobOnThing(s.Actor, clickedThing, forced: true);
            }

            // 在原版搬运扫描器查询期间临时开放围栏通行。失败原因沿用原版菜单格式。
            JobFailReason.Clear();
            Job preview;
            using (new DesireBeastOrders.Scope(s)) preview = TryHaul();
            if (preview == null)
            {
                if (!JobFailReason.HaveReason) return null;
                var failure = "CannotGenericWork".Translate(giver.verb, clickedThing.Label).CapitalizeFirst();
                return new FloatMenuOption(failure + ": " + JobFailReason.Reason.CapitalizeFirst(), null);
            }
            string gerund = PreviewGerund(s.Actor, scanner, preview);
            var label = "PrioritizeGeneric".Translate(gerund, clickedThing.Label).CapitalizeFirst();
            return FloatMenuUtility.DecoratePrioritizedTask(new FloatMenuOption(label, () =>
            {
                using var scope = new DesireBeastOrders.Scope(s);
                Job job = TryHaul();
                if (job == null || job.count <= 0) return;
                job.workGiverDef = giver;
                s.Actor.jobs.TryTakeOrderedJobPrioritizedWork(job, scanner, context.ClickedCell);
            }), s.Actor, clickedThing);
        }

        // 原版搬运扫描器会从对象池取出 Job 来描述储区和数量。菜单只需要工作名，
        // 立即取出字符串并归还临时实例，点击时不能再引用它（同一对象可能已被复用）。
        // 若第三方扫描器返回了受令者已有的任务，仍由原版任务跟踪器负责其生命周期。
        internal static string PreviewGerund(Pawn actor, WorkGiver_Scanner scanner, Job preview)
        {
            try { return scanner.PostProcessedGerund(preview); }
            finally
            {
                if (!DesireBeastOrders.Accepted(actor, preview)) JobMaker.ReturnToPool(preview);
            }
        }
    }
}
