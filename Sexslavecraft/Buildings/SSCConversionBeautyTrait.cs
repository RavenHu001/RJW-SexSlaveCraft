// AI 辅助生成
using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Status = SexSlaveCraft.SSCBeautyTraitStatus;

namespace SexSlaveCraft
{
    // 仅记录本次实际得失。原版标签可能被其他模组改写，结算过程中不调用任何名称或翻译入口。
    internal sealed record SSCBeautyTraitResult(SSCBeautyTraitKey? Target, bool Suppressed, IReadOnlyList<SSCBeautyTraitKey> Lost);

    // 候选、已付款清单和信件共用同一消歧规则。只比较当前展示的键，读档和结算无需重扫候选。
    internal class SSCBeautyTraitLabel
    {
        internal readonly SSCBeautyTraitKey Key;
        internal readonly Trait Trait;
        internal readonly string Name;
        private string suffix;
        private bool failed;

        internal SSCBeautyTraitLabel(Pawn pawn, SSCBeautyTraitKey key)
        {
            Key = key;
            var def = key.DefName.NullOrEmpty() ? null : DefDatabase<TraitDef>.GetNamedSilentFail(key.DefName);
            if (SSCBeautyTraitUtility.ExactDegree(def, key.Degree) != null)
                Trait = new Trait(def, key.Degree) { pawn = pawn };
            Name = ReadLabel().StripTags();
        }

        private string Fallback => $"{Key.DefName} ({Key.Degree})";

        private string ReadLabel()
        {
            if (Trait == null || failed) return Fallback;
            try { return Trait.LabelCap ?? Fallback; }
            catch (Exception e)
            {
                // 个别改色补丁依赖角色实际持有该特质。出错时只降级这个名称，保留其余条目和信件。
                failed = true;
                Log.WarningOnce($"[SSC] Cannot display trait {Fallback}: {e}", Key.GetHashCode() ^ 0x53434254);
                return Fallback;
            }
        }

        // 排序和搜索用纯文本，实际绘制仍实时取 LabelCap，保留其他模组的富文本颜色。
        internal string LabelText => ReadLabel() + suffix;
        internal bool Ambiguous => suffix != null;

        internal static void Disambiguate(IEnumerable<SSCBeautyTraitLabel> labels)
        {
            foreach (var group in labels.GroupBy(e => e.Name))
            {
                var first = group.First();
                if (!group.Any(e => e.Key != first.Key)) continue;
                foreach (var entry in group) entry.suffix = " · " + entry.Fallback;
            }
        }

        internal static string Summary(Pawn pawn, SSCBeautyTraitKey target, IReadOnlyList<SSCBeautyTraitKey> removed)
        {
            var gain = new SSCBeautyTraitLabel(pawn, target);
            if (removed.Count > 0)
                Disambiguate(removed.Select(k => new SSCBeautyTraitLabel(pawn, k)).Prepend(gain));
            return gain.LabelText;
        }
    }

    /// <summary>整项固定价。仅在选择窗内枚举候选，付款和出舱只检查已选目标。</summary>
    internal sealed class ConversionWorker_BeautyTrait : SSCConversionSingleWorker
    {
        internal override SSCConversionMeasure Measure => SSCConversionMeasure.BeautyTrait;

        internal static string Reason(Status status) => status switch
        {
            Status.Ready => null,
            Status.InvalidSubject => "SSC_Beauty_Subject",
            Status.Recovering => "SSC_Beauty_Recovering",
            Status.InvalidTarget => "SSC_Beauty_Unavailable",
            Status.AlreadyOwned => "SSC_Beauty_Owned",
            Status.Protected => "SSC_Beauty_Protected",
            Status.Suppressed => "SSC_Beauty_Suppressed",
            Status.Duplicate => "SSC_Beauty_Duplicate",
            Status.Partial => "SSC_Beauty_Partial",
            _ => "SSC_Pod_LetterChanged"
        };

        internal static string Availability(Pawn pawn, SSCConversionProjectDef project) =>
            SSCConversionUtility.CheckSelection(pawn, new(project)) ??
            Reason(SSCBeautyTraitUtility.Availability(pawn));

        internal static SSCConversionPreview Quote(SSCConversionProjectDef project, SSCBeautyTraitChange change) =>
            new(new(project, TargetTrait: change.Target), SSCConversionMeasure.BeautyTrait, 0, 0, project.pnaCost,
                RemovedTraits: change.Removed, TraitChange: change);

        internal override string Preview(Pawn pawn, SSCConversionSelection selection, out SSCConversionPreview preview)
        {
            preview = default;
            if (selection.TargetTrait is not { } key) return "SSC_Beauty_Unavailable";
            var status = SSCBeautyTraitUtility.Preview(pawn, key, out var change, out _);
            if (status == Status.Ready) preview = Quote(selection.Project, change);
            return Reason(status);
        }

        internal override SSCConversionResult Apply(Pawn pawn, SSCConversionPreview item, SSCConversionSubject subject)
        {
            var change = item.TraitChange;
            if (change == null || change.Pawn != pawn || change.Target != item.Selection.TargetTrait ||
                !subject.IsOwner(pawn) || !subject.HasTracker(pawn, Measure))
                return item.Result("SSC_Pod_LetterChanged");

            var status = SSCBeautyTraitUtility.Apply(change);
            if (status is not (Status.Applied or Status.Partial) || !change.Current)
                return item.Result("SSC_Pod_LetterChanged");

            // 部分恢复时只报告此刻能核实的得失，不推断回调中其他特质的来源。
            var traits = change.Traits.allTraits;
            var target = traits.FirstOrDefault(t => t?.def != null && new SSCBeautyTraitKey(t) == change.Target);
            var lost = change.Removed.Where(key => !traits.Any(t => t?.def != null && new SSCBeautyTraitKey(t) == key)).ToArray();
            return new(Measure, 0, status == Status.Applied ? null : Reason(status),
                TraitChange: new SSCBeautyTraitResult(target == null ? null : change.Target, target?.Suppressed == true, lost));
        }
    }
}
