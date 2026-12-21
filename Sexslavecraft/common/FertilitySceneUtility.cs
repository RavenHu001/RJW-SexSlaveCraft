// AI 辅助生成
using System.Runtime.CompilerServices;
using HarmonyLib;
using rjw;
using Verse;

namespace SexSlaveCraft
{
    /// <summary>按本场SexProps实例隔离原生受孕，弱引用防止迟到回调且不持有永久场景存储。</summary>
    internal static class FertilitySceneUtility
    {
        private static readonly ConditionalWeakTable<SexProps, object> protectedProps = new();

        // 两个专属驱动都由同一次技能创建。普通任务即使由同一对角色立即发起也不会匹配。
        internal static bool IsSkillDriver(JobDriver_Sex driver) =>
            driver is JobDriver_FertilityConception or JobDriver_FertilityReceiver;

        /// <summary>登记本场实际使用的数据实例；只要迟到回调还持有它，取消后也不能触发普通受孕。</summary>
        internal static void Protect(SexProps props)
        { if (props != null) protectedProps.GetValue(props, _ => new object()); }

        /// <summary>只阻断已登记实例或专属当前驱动持有的数据；不按一对Pawn全局禁止后来的自然受孕。</summary>
        internal static bool BlocksNaturalPregnancy(SexProps props)
        {
            if (props == null) return false;
            if (protectedProps.TryGetValue(props, out _)) return true;
            // 原生Start回调及读档时尚未登记的数据，仅可按实际驱动自己的Sexprops识别。
            bool Own(JobDriver_Sex d) => IsSkillDriver(d) && ReferenceEquals(d.Sexprops, props);
            if (!Own(props.pawn?.jobs?.curDriver as JobDriver_Sex) && !Own(props.partner?.jobs?.curDriver as JobDriver_Sex))
                return false;
            // 动作替换或读档数据首次命中后也登记，避免取消后持相同引用的迟到回调漏过。
            Protect(props);
            return true;
        }

        /// <summary>由驱动先核对当前任务归属；取消及读档取消也回收本人的动画和裸绘制状态。</summary>
        internal static void ClearAppearance(Pawn pawn)
        {
            if (pawn == null) return;
            pawn.TryGetComp<Rimworld_Animations.CompExtendedAnimator>()?.StopAnimating();
            var comp = pawn.GetCompRJW();
            if (comp == null) return;
            comp.drawNude = false;
            pawn.Drawer.renderer.SetAllGraphicsDirty();
        }
    }

    /// <summary>
    /// 月经周期另在 SexTick 的 Postfix 中直接写入周期组件，不经过 PregnancyHelper.impregnate。
    /// 只跳过这个外部回调。保留 RJW 的计时、其他模组的后置处理和技能之外的自然周期数据。
    /// 中断时不能按角色清空周期组件，否则会误删技能开始前的记录。
    /// </summary>
    internal static class FertilityCycleTickHook
    {
        internal static void Register(Harmony harmony)
        {
            SSCOptionalPatchGroup.Install(harmony, "RJW Menstruation skill tick", () =>
            {
                var patch = AccessTools.TypeByName("RJW_Menstruation.SexTick_Patch");
                if (patch == null && AccessTools.TypeByName("RJW_Menstruation.MenstruationUtility") == null)
                    return null;
                var callback = SSCOptionalPatchGroup.RequireTarget(patch, "Postfix", typeof(void), true,
                    typeof(JobDriver_Sex), typeof(Pawn), typeof(Thing));
                return new[] { (callback, typeof(FertilityCycleTickHook), HarmonyPatchType.Prefix) };
            });
        }

        // 被补方法本身是静态 Postfix。用位置读取第一个实参，不能把它当成 Harmony 的实例参数。
        internal static bool Prefix(JobDriver_Sex __0) => !FertilitySceneUtility.IsSkillDriver(__0);
    }
    [HarmonyPatch(typeof(PregnancyHelper), nameof(PregnancyHelper.impregnate))]
    internal static class FertilityScenePregnancyHook
    {
        /// <summary>在普通受孕及月经前缀之前拦截本场；技能完成后直接提交单次妊娠，不经过此处。</summary>
        [HarmonyPriority(Priority.First)]
        public static bool Prefix(SexProps props) => !FertilitySceneUtility.BlocksNaturalPregnancy(props);
    }
}
