// AI 辅助生成：现役 PNA 武器共用意识抗性、归一化剂量与快照管理，物理流程由各入口保留。
using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace SexSlaveCraft
{
    /// <summary>一次调用的只读抗性样本；无全局状态，也不随存档保存。</summary>
    internal readonly struct SSCPnaWeaponResistanceSample
    {
        internal readonly float Divisor;
        internal readonly float NewSnapshotSeverity;

        // 保存采样时实际使用的实例。回调可能换入同 Def 的另一份记录，不能凭 Def 名认领。
        internal readonly Hediff ExistingRecord;

        internal SSCPnaWeaponResistanceSample(float divisor, float newSnapshotSeverity, Hediff existingRecord = null)
        {
            Divisor = divisor;
            ExistingRecord = existingRecord;
            NewSnapshotSeverity = newSnapshotSeverity;
        }
    }

    /// <summary>取样与提交分离：涂覆入口确认开放伤口，太空入口确认可投送后，才建立新快照。</summary>
    internal static class SSCPnaWeaponDoseUtility
    {
        /// <summary>只读取既有快照或命中前意识；准入、身体协调和提交时点由调用者决定。</summary>
        internal static SSCPnaWeaponResistanceSample Capture(Pawn pawn, HediffDef recordDef)
        {
            Hediff record = pawn.health.hediffSet.GetFirstHediffOfDef(recordDef);
            if (record != null) return new SSCPnaWeaponResistanceSample(record.Severity, 0f, record);

            float consciousness = pawn.health.capacities.GetLevel(PawnCapacityDefOf.Consciousness);
            // 非有限读数用正常意识计算，不为损坏读数建立快照。
            if (!SSCPnaMath.IsFinite(consciousness))
                return new SSCPnaWeaponResistanceSample(1f, 0f);
            if (consciousness > 2f)
                return new SSCPnaWeaponResistanceSample(consciousness, consciousness);
            return new SSCPnaWeaponResistanceSample(Math.Max(consciousness, .2f), 0f);
        }

        /// <summary>输入、输出均为归一化负荷；单次上限 0.5，不先乘严重度尺度以免溢出。</summary>
        internal static float FromLoad(float baseLoad, SSCPnaWeaponResistanceSample sample)
        {
            float divisor = sample.Divisor;
            if (!SSCPnaMath.IsFinite(divisor) || divisor <= 0f) divisor = 1f;
            float dose = baseLoad / divisor;
            return dose > .5f ? .5f : dose;
        }

        // 仅追踪仍在同步提交中的新快照。内层命中实际使用后即解除外层的撤销权。
        [ThreadStatic] private static HashSet<Hediff> pendingSnapshots;

        /// <summary>两类武器在各自的投送条件成立后调用一次，保留取样时的剂量。</summary>
        internal static SSCPnaExposureResult Deliver(Pawn pawn, float dose, HediffDef recordDef,
            SSCPnaWeaponResistanceSample sample, Func<bool> guard, bool refreshAfterSnapshot)
        {
            // 既有记录、普通意识以及物理回调中已建快照的情况均不新建。
            if (!(sample.NewSnapshotSeverity > 0f) || pawn.health.hediffSet.GetFirstHediffOfDef(recordDef) != null)
            {
                var result = SSCPnaExposureUtility.ApplyExposure(pawn, dose, SSCPnaExposureSource.Weapon, guard);
                if (result.Accepted && sample.ExistingRecord != null)
                    pendingSnapshots?.Remove(sample.ExistingRecord);
                return result;
            }

            Hediff record = HediffMaker.MakeHediff(recordDef, pawn);
            record.Severity = sample.NewSnapshotSeverity;
            // 必须先登记再 AddHediff。添加通知里可能同步触发第二次攻击，内层投送成功
            // 会从集合中移除这份记录。外层 finally 只有仍持有撤销权且自身失败时才清理。
            (pendingSnapshots ??= new HashSet<Hediff>()).Add(record);
            SSCPnaExposureResult exposure = default;
            try
            {
                pawn.health.AddHediff(record);
                // 涂覆保留原有的伤后协调时点。太空入口按其身体／人格凭据复查。
                if (refreshAfterSnapshot) SSCPnaExposureUtility.RefreshBodyState(pawn);
                if (!guard() || !pawn.health.hediffSet.hediffs.Contains(record)) return default;
                exposure = SSCPnaExposureUtility.ApplyExposure(pawn, dose, SSCPnaExposureSource.Weapon, guard);
                return exposure;
            }
            finally
            {
                if (pendingSnapshots.Remove(record) && !exposure.Accepted &&
                    pawn.health?.hediffSet?.hediffs.Contains(record) == true)
                    pawn.health.RemoveHediff(record);
            }
        }
    }
}
