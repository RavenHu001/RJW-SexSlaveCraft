// AI 辅助生成
using HarmonyLib;
using RimWorld;
using Verse;

namespace SexSlaveCraft
{
    // 显示层只把两种负荷的原始严重度换算为百分比，不改保存值或当前阶段。
    [HarmonyPatch(typeof(Hediff), nameof(Hediff.SeverityLabel), MethodType.Getter)]
    internal static class SSCPnaSeverityLabelPatch
    {
        private static void Postfix(Hediff __instance, ref string __result)
        {
            if (SSCPnaExposureUtility.IsBodyLoadDef(__instance.def))
                __result = SSCPnaMath.GetLoad(__instance.Severity).ToStringPercent();
        }
    }

    // 直接 AddHediff 也经过免瘾判定。主人拒绝受药状态，其余身体按有效链或已提交的欲兽化选择负荷形态。
    [HarmonyPatch(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.AddHediff),
        new[] { typeof(Hediff), typeof(BodyPartRecord), typeof(DamageInfo?), typeof(DamageWorker.DamageResult) })]
    internal static class SSCPnaHealthAdditionPatch
    {
        private static bool Prefix(Hediff hediff)
        {
            // 其他健康状态及存读档初始化保留原流程；这里只处理运行期 PNA 来件。
            if (hediff == null || !SSCPnaExposureUtility.IsDrugEffectDef(hediff.def) ||
                Scribe.mode != LoadSaveMode.Inactive) return true;
            // 先协调当前身体状态，再判断依赖保护；直接添加不承担满值成瘾判定。
            SSCPnaExposureUtility.RefreshBodyState(hediff.pawn);
            if (SSCPnaExposureUtility.IsLegacyCombatBuffDef(hediff.def) || SSCIdentityUtility.IsMaster(hediff.pawn)) return false;
            if (SSCPnaExposureUtility.IsAddictionDef(hediff.def)) return !SSCPnaExposureUtility.HasAddictionImmunity(hediff.pawn);
            // 废弃 Buff 对所有身体拒绝；非主人抗性快照仍沿用原机制，不新增补丁入口。
            if (!SSCPnaExposureUtility.IsBodyLoadDef(hediff.def)) return true;
            // 来件合并前结算旧载体的半批有效时间，并选择当前应使用的负荷 Def。
            (SSCPnaExposureUtility.GetBodyRecord(hediff.pawn) as HediffWithComps)
                ?.GetComp<HediffComp_SSCPnaLoad>()?.SettlePending();
            // 结算半批可能经健康回调改变主人身份或活化资格，不能继续使用旧准入结果。
            SSCPnaExposureUtility.RefreshBodyState(hediff.pawn);
            if (SSCIdentityUtility.IsMaster(hediff.pawn)) return false;
            HediffDef desired = SSCPnaExposureUtility.IsRooted(hediff.pawn) ? SSCDefOf.SSC_PnaRootedLoad : SSCDefOf.SSC_PnaLoad;
            if (desired == null) return false;
            // 保留调用者的原实例，避免 AddHediff(Def) 返回一份未入健康列表的旧对象。
            hediff.def = desired;
            hediff.Severity = SSCPnaMath.NormalizeSeverity(hediff.Severity);
            return true;
        }

        private static void Postfix(Hediff hediff)
        {
            // 添加负荷或链后重评估形态，覆盖添加过程中的健康回调和链状态变化。
            if (hediff != null && (hediff is Hediff_ChainOfSexSlave || SSCPnaExposureUtility.IsDrugEffectDef(hediff.def)))
                SSCPnaExposureUtility.RefreshBodyState(hediff.pawn, hediff is Hediff_ChainOfSexSlave);
        }
    }

    // 普通挂链和等进度挂链共用此入口。仅更新既有链的主人时也要刷新 PNA，健康添加事件不会覆盖这种改动。
    [HarmonyPatch(typeof(Hediff_ChainOfSexSlave), nameof(Hediff_ChainOfSexSlave.AddToPawnAtSeverity))]
    internal static class SSCPnaChainAdditionPatch
    {
        private static void Postfix(Hediff_ChainOfSexSlave __result)
            => SSCPnaExposureUtility.RefreshBodyState(__result?.pawn, true);
    }

    // 解绑后按剩余活化资格重判负荷；依赖解除即时交给原版撤销对应需求。
    [HarmonyPatch(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.RemoveHediff))]
    internal static class SSCPnaChainRemovalPatch
    {
        private static void Postfix(Hediff hediff)
        {
            // 刷新发生在原版移除完成后，查询使用剩余实例，兼容仍有其他有效链的情况。
            if (hediff is Hediff_ChainOfSexSlave) SSCPnaExposureUtility.RefreshBodyState(hediff.pawn, true);
            else if (SSCPnaExposureUtility.IsAddictionDef(hediff?.def)) hediff.pawn?.needs?.AddOrRemoveNeedsAsAppropriate();
        }
    }

    // 未成瘾的适配物品由满负荷规则建立依赖；已有成瘾直接走原版服药行为。
    [HarmonyPatch(typeof(CompDrug), nameof(CompDrug.PrePostIngested))]
    internal static class SSCPnaRootedDrugPatch
    {
        private static bool Prefix(CompDrug __instance, Pawn ingester)
        {
            // 只处理 PNA。免瘾身体跳过原版组件的成瘾和需求补充，独立摄入结算仍负责有效负荷。
            // 刷新可能同步触发身份、绑定或阶段变化，使用回调后的免瘾结果决定是否放行。
            if (!SSCPnaExposureUtility.IsAddictionDef(__instance.Props.chemical?.addictionHediff)) return true;
            if (SSCPnaExposureUtility.HasAddictionImmunity(ingester))
                SSCPnaExposureUtility.RefreshBodyState(ingester);
            if (SSCPnaExposureUtility.HasAddictionImmunity(ingester)) return false;
            // 已有依赖放行原版严重度增加及化学需求补充，不再保护已有恢复进度。
            // 第三方未适配来源仍走旧入口，不据此宣称完成所有 PNA 来源替换。
            return SSCPnaExposureUtility.GetAddiction(ingester) != null ||
                __instance.parent.def.ingestible?.outcomeDoers == null ||
                !__instance.parent.def.ingestible.outcomeDoers.Exists(doer => doer is IngestionOutcomeDoer_SSCPna);
        }
    }

}
