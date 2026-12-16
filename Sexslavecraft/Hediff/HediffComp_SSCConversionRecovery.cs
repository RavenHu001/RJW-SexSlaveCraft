// AI 辅助生成
using Verse;

namespace SexSlaveCraft
{
    /// <summary>
    /// 原版消失组件负责倒计时、存档、健康栏剩余时间和到期移除。
    /// 只随角色的健康系统推进，进入休眠后不会按地图时间补算恢复。
    /// </summary>
    public sealed class HediffComp_SSCConversionRecovery : HediffComp_Disappears
    {
        internal const string DefName = "SSC_Hediff_ConversionAftereffect";

        /// <summary>
        /// 后遗症附着于角色，换舱时也能查到。仅查询当前健康列表，菜单和报价均不创建状态。
        /// 定义随 Biotech 加载，未加载时查询返回空。到期移除由原版健康系统处理。
        /// </summary>
        internal static HediffComp_SSCConversionRecovery Find(Pawn pawn)
        {
            var def = DefDatabase<HediffDef>.GetNamedSilentFail(DefName);
            return def == null ? null : pawn?.health?.hediffSet?.GetFirstHediffOfDef(def)
                ?.TryGetComp<HediffComp_SSCConversionRecovery>();
        }

        /// <summary>
        /// 由已成功出舱的疗程调用。ticks 为本次实际需要恢复的时间，已包含中止折算。
        /// 此处不再用项目资格做判断，完成后意志等数值可能已经清零。
        /// </summary>
        internal static void Apply(Pawn pawn, SSCConversionSubject owner, int ticks)
        {
            if (ticks <= 0) return;
            var def = DefDatabase<HediffDef>.GetNamedSilentFail(DefName);
            if (def == null)
            {
                Log.Error($"[SSC] Missing conversion aftereffect definition: {DefName}.");
                return;
            }
            // 催眠和 MakeHediff 都可能同步触发其他模组的回调。制作前、挂载前各核对一次，
            // 避免同名记录经原版合并叠加严重度，或用新时长覆盖已经开始的恢复。
            bool Eligible() => owner.IsOwner(pawn) && SSCCorruptionGelEffectUtility.CanReceive(pawn) &&
                pawn.health.hediffSet.GetFirstHediffOfDef(def) == null;
            if (!Eligible()) return;
            var effect = HediffMaker.MakeHediff(def, pawn);
            var timer = effect.TryGetComp<HediffComp_SSCConversionRecovery>();
            if (timer == null)
            {
                Log.Error($"[SSC] Missing recovery timer on {DefName}.");
                return;
            }
            // SetDuration 同时写入原版保存的总时长和剩余时长。仅在创建时调用，
            // 读档直接恢复两者。入表前设置阶段，避免重度出舱短暂按轻度刷新能力。
            timer.SetDuration(ticks);
            effect.Severity = (int)SSCConversionUtility.GetAftereffect(ticks);
            if (Eligible()) pawn.health.AddHediff(effect);
        }

        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);
            // 原版每次扣 1 tick，必须在 base 调用后比较。一次完整恢复最多触发两次降档。
            // 将差值交给 HediffWithComps 统一写回 Severity，跨档时由原版通知健康与能力系统。
            // 到零交给 CompShouldRemove 直接移除，不再额外切换阶段或自行从健康列表删除。
            if (ticksToDisappear == SSCConversionUtility.ModerateLimit || ticksToDisappear == SSCConversionUtility.MildLimit)
                severityAdjustment += (int)SSCConversionUtility.GetAftereffect(ticksToDisappear) - parent.Severity;
        }
    }
}
