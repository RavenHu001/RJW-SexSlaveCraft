// AI 辅助生成
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Status = SexSlaveCraft.SSCBeautyTraitStatus;

namespace SexSlaveCraft
{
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

        // 原版在找不到指定等级时可能退回到首档。旧存档缺少定义时直接展示原键。
        internal static Trait Resolve(SSCBeautyTraitKey key, Pawn pawn)
        {
            var def = key.DefName.NullOrEmpty() ? null : DefDatabase<TraitDef>.GetNamedSilentFail(key.DefName);
            return def?.degreeDatas?.Count(d => d?.degree == key.Degree) == 1 ? new Trait(def, key.Degree) { pawn = pawn } : null;
        }

        internal static string Name(SSCBeautyTraitKey key, Pawn pawn) =>
            Resolve(key, pawn)?.LabelCap ?? $"{key.DefName} ({key.Degree})";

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
            var lines = new List<string>();
            bool Has(SSCBeautyTraitKey key, bool active) => traits.Any(t => t?.def != null &&
                new SSCBeautyTraitKey(t) == key && (!active || !t.Suppressed));
            if (Has(change.Target, true)) lines.Add("+ " + Name(change.Target, pawn));
            foreach (var key in change.Removed)
                if (!Has(key, false)) lines.Add("− " + Name(key, pawn));
            return new(Measure, 0, status == Status.Applied ? null : Reason(status),
                TraitChange: string.Join("\n", lines));
        }
    }
}
