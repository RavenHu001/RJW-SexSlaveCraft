// AI 辅助生成
using System;
using rjw;
using Verse;

namespace SexSlaveCraft
{
    /// <summary>
    /// 欲兽供给属于当前身体。野化、失去征召权与成长阶段都不影响供给。
    /// 偏好和完成事件共享同一份只读判断，只有后者才会查询实际产量。
    /// </summary>
    internal static class DesireBeastPnaSupplyUtility
    {
        // 只在一次完成事件中持有，既不写存档也不跨任务共享。部位属于 BodyDef，
        // 身体定义变化后不能把另一副身体上的同类器官当成原来的供给来源。
        internal sealed class Supply
        {
            private readonly Hediff_DesireBeast mark;
            private readonly BodyDef body;
            private readonly BodyPartRecord part;
            private readonly Hediff organ;
            internal readonly float Dose;

            internal Supply(Pawn source, Hediff_DesireBeast mark, BodyPartRecord part, Hediff organ)
            {
                this.mark = mark;
                this.part = part;
                this.organ = organ;
                body = source.RaceProps.body;
                Dose = SSCMasterInfestationFluidUtility.CaptureDose(source, part);
            }

            // 暴露入口会在健康回调前后多次调用。常见路径只检查原标记、部位和器官仍有效，
            // 不再遍历整个 BodyDef 定位部位。多器官动物失去其中一个时仍允许其他有效器官供给，
            // 但本次领取量始终使用原结算前的快照，不因中途的增减或替换重新取量。
            internal bool Current(Pawn source)
            {
                if (!SSCPnaExposureUtility.IsValidTarget(source) || source.RaceProps.body != body ||
                    !mark.IsActiveOn(source) || DesireBeastControlUtility.FindOn(source) != mark) return false;
                var health = source.health.hediffSet;
                if (health.PartIsMissing(part)) return false;
                return (health.hediffs.Contains(organ) && Eligible(organ, source, part)) ||
                    FindOrgan(source, part) != null;
            }
        }

        internal static Supply Capture(Pawn source)
        {
            var mark = FindSource(source, out var part, out var organ);
            return mark == null ? null : new Supply(source, mark, part, organ);
        }

        // 吸引偏好只读资格，避免在评价候选时产生供给快照或计算产量。
        internal static Hediff_DesireBeast FindSource(Pawn pawn) => FindSource(pawn, out _, out _);

        private static Hediff_DesireBeast FindSource(Pawn pawn, out BodyPartRecord part, out Hediff organ)
        {
            part = null;
            organ = null;
            var mark = DesireBeastControlUtility.FindOn(pawn);
            // FindOn 已核对健康列表。施放还未正式提交期间，即使外部补丁触发评价也不提供资格。
            if (mark == null || !mark.IsActiveOn(pawn) || !SSCPnaExposureUtility.IsValidTarget(pawn) ||
                pawn.RaceProps.body == null) return null;

            // 沿用 RJW 的身体部位选择和分类，直接读当前健康列表。避免评价时填充 RJW 缓存，
            // 也不会把拆下的旧器官或刚换入其他身体的器官算进本场。缺少可确认的部位时无保底。
            part = Genital_Helper.get_genitalsBPR(pawn);
            if (part == null || pawn.health.hediffSet.PartIsMissing(part)) return null;
            organ = FindOrgan(pawn, part);
            return organ != null ? mark : null;
        }

        private static Hediff FindOrgan(Pawn pawn, BodyPartRecord part)
        {
            foreach (var organ in pawn.health.hediffSet.hediffs)
                if (Eligible(organ, pawn, part)) return organ;
            return null;
        }

        // RJW 同时承认 Penis 与 MaleOvipositor。
        private static bool Eligible(Hediff organ, Pawn pawn, BodyPartRecord part) =>
            organ is ISexPartHediff && organ.pawn == pawn && organ.Part == part && Genital_Helper.is_penis(organ);

        /// <summary>仅补充已有需求。先在归一化尺度上封顶，避免异常大的 XML 倍率造成溢出。</summary>
        internal static float NeedRefill(float dose, float maximum)
        {
            float factor = DesireBeastDefOf.SSC_Hediff_DesireBeast?.GetModExtension<DesireBeastGrowth>()
                ?.pnaNeedRefillFactor ?? 1f;
            return float.IsFinite(factor) && factor > 0f ? Math.Min(1f, dose * factor) * maximum : 0f;
        }
    }
}
