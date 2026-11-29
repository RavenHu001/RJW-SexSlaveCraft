// 场次收益共用配置、记账及最终写入。
using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace SexSlaveCraft
{
    /// <summary>需求内部用 0～1。Def 的百分点在加载时转换，累计期间保留 double 精度。</summary>
    internal readonly record struct SSCCorruptionGainTerms(double Gain, double SceneLimit);

    public sealed class SSCCorruptionGainStage
    {
        public double gainPerEventPoints;
        public double maxPerScenePoints;
    }

    public sealed class SSCCorruptionGainDef : Def
    {
        public double gainPerEventPoints;
        public double maxPerScenePoints;
        public List<SSCCorruptionGainStage> stages;

        private SSCCorruptionGainTerms flatTerms;
        private List<SSCCorruptionGainTerms> stageTerms;
        // 单次计划量和单场额度独立配置。单次计划量超出当前余额时，由共用记账入口裁剪。
        private static bool ValidAmounts(double gain, double cap) => double.IsFinite(gain) &&
            double.IsFinite(cap) && gain / 100d > 0d && gain <= 100d && cap <= 100d && (float)(cap / 100d) > 0f;
        private bool Valid => stages == null
            ? ValidAmounts(gainPerEventPoints, maxPerScenePoints)
            : stages.Count > 0 && stages.TrueForAll(stage => stage != null && ValidAmounts(stage.gainPerEventPoints, stage.maxPerScenePoints));

        public override void ResolveReferences()
        {
            base.ResolveReferences();
            bool valid = Valid;
            flatTerms = valid && stages == null ? Normalize(gainPerEventPoints, maxPerScenePoints) : default;
            stageTerms = valid && stages != null
                ? stages.ConvertAll(stage => Normalize(stage.gainPerEventPoints, stage.maxPerScenePoints))
                : null;
        }

        private static SSCCorruptionGainTerms Normalize(double gain, double cap) => new(gain / 100d, cap / 100d);

        internal SSCCorruptionGainTerms TermsAt(int stageIndex) => stageTerms == null ? flatTerms :
            (uint)stageIndex < (uint)stageTerms.Count ? stageTerms[stageIndex] : default;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (!Valid)
                yield return "Expected finite, positive gain and scene cap, each at most 100 percentage points.";
            if (stages != null && defName == nameof(SSCCorruptionGainDefOf.SSC_CorruptionGain_Gel) &&
                stages.Count != DefDatabase<HediffDef>.GetNamedSilentFail(SSCCorruptionGelEffectUtility.EffectDefName)?.stages?.Count)
                yield return "Expected one gain stage for each hypnosis Hediff stage.";
        }
    }

    [DefOf]
    public static class SSCCorruptionGainDefOf
    {
        public static SSCCorruptionGainDef SSC_CorruptionGain_Gel;
        public static SSCCorruptionGainDef SSC_CorruptionGain_Partner;
        public static SSCCorruptionGainDef SSC_CorruptionGain_SlaveOrgasm;
        public static SSCCorruptionGainDef SSC_CorruptionGain_DesireInfestation;

        static SSCCorruptionGainDefOf() => DefOfHelper.EnsureInitializedInCtor(typeof(SSCCorruptionGainDefOf));
    }

    /// <summary>一名受益者在一个任务中的已确认增量。保存顺序和认领，读档时只恢复记录。</summary>
    public sealed class SSCCorruptionGainLedger : IExposable
    {
        public sealed class Entry : IExposable
        {
            // 用稳定的 Def 名作为来源标识，换档继续沿用同一累计量。
            internal string Source;
            internal double Amount;

            public void ExposeData()
            {
                Scribe_Values.Look(ref Source, "source");
                Scribe_Values.Look(ref Amount, "amount");
            }
        }

        internal List<Entry> Entries;
        internal bool Settled;

        public void ExposeData()
        {
            Scribe_Collections.Look(ref Entries, "entries", LookMode.Deep);
            Scribe_Values.Look(ref Settled, "settled");
        }
    }

    internal static class SSCCorruptionGainUtility
    {
        // 以本次事件的上限减去该来源的整场累计。降档只耗尽后续余额，原待结算记录继续有效。
        private static double Remaining(SSCCorruptionGainLedger ledger, SSCCorruptionGainDef source, SSCCorruptionGainTerms terms)
        {
            if (ledger == null || ledger.Settled || string.IsNullOrEmpty(source?.defName)) return 0d;
            double remaining = terms.SceneLimit;
            if (ledger.Entries != null)
                foreach (var entry in ledger.Entries)
                    if (entry?.Source == source.defName && Valid(entry)) remaining -= entry.Amount;
            return Math.Max(0d, remaining);
        }

        private static bool Valid(SSCCorruptionGainLedger.Entry entry) =>
            entry != null && !string.IsNullOrEmpty(entry.Source) && entry.Amount > 0d && entry.Amount <= 1d;

        internal static bool HasRoom(SSCCorruptionGainLedger ledger, SSCCorruptionGainDef source, SSCCorruptionGainTerms terms)
            => terms.Gain > 0d && Remaining(ledger, source, terms) > 0d;

        /// <summary>来源适配器先确认事件和受益者资格，再提交捕获的参数与次数。这里处理单场额度。</summary>
        internal static void Record(SSCCorruptionGainLedger ledger, SSCCorruptionGainDef source,
            SSCCorruptionGainTerms terms, long count = 1)
        {
            double amount = Math.Min(terms.Gain * count, Remaining(ledger, source, terms));
            if (count <= 0 || !(amount > 0d)) return;
            var entries = ledger.Entries ??= new List<SSCCorruptionGainLedger.Entry>();
            var last = entries.Count == 0 ? null : entries[entries.Count - 1];
            // 只合并相邻、同来源的记录，保留不同来源占用最后可用空间的先后顺序。
            if (last?.Source == source.defName && Valid(last)) last.Amount += amount;
            else entries.Add(new SSCCorruptionGainLedger.Entry { Source = source.defName, Amount = amount });
        }

        /// <summary>以场末的实际需求值为基准，按记账顺序应用最多至满值，统一通知一次。</summary>
        internal static void Settle(SSCCorruptionGainLedger ledger, Need_Corruption need)
        {
            if (ledger == null || ledger.Settled) return;
            // SetCorruption 会同步触发状态通知。先消费账本，以免通知中的再次清理重复发放。
            ledger.Settled = true;
            var entries = ledger.Entries;
            ledger.Entries = null;
            if (need == null || entries == null || !float.IsFinite(need.CurLevel)) return;

            double total = need.CurLevel;
            foreach (var entry in entries)
            {
                if (!Valid(entry)) continue;
                total = Math.Min(need.MaxLevel, total + entry.Amount);
                if (total >= need.MaxLevel) break;
            }
            if ((float)total > need.CurLevel) need.SetCorruption((float)total);
        }
    }
}
