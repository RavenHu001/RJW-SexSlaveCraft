// AI 辅助生成。人格模型没有地图、运行中的转化舱或穿戴效果。实际设施行为由原生宿主覆盖。
#if SSC_RW17
using Verse;

namespace SexSlaveCraft
{
    internal static class Building_SSCConversionPod
    {
        internal static void RevokeFor(Pawn pawn) { }
    }

    internal static class MapComponent_SSCMeditationDecorations
    {
        internal static void RefreshEligibility(Pawn pawn) { }
    }

    internal static class MapComponent_SSCCrystalLamps
    {
        internal static void RefreshEligibility(Pawn pawn) { }
    }

    internal static class CompSSCApparelHediff
    {
        internal static void RefreshEligibility(Pawn pawn) { }
    }

    // 与 HediffDef.HasComp 的分类依据一致，避免把设施状态随人格迁移。
    internal sealed class HediffComp_SSCCrystalFacility
    {
        internal static bool IsEffectDef(HediffDef def) =>
            def?.comps?.Exists(props => props?.compClass == typeof(HediffComp_SSCCrystalFacility)) == true;
    }
}
#endif
