// AI 辅助生成
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace SexSlaveCraft
{
    /// <summary>仅由本次开窗持有。切换档位替换原选择，关闭时不向舱体或角色保存任何数据。</summary>
    internal sealed class SSCConversionDraft
    {
        private readonly Building_SSCConversionPod pod;
        private readonly Pawn occupant;
        private readonly long occupancyVersion;
        private readonly SSCConversionSubject original;
        // 一个项目只保留一个档位。这里不缓存累计价格，所有合计随完整报价一起替换。
        private readonly Dictionary<SSCConversionProjectDef, SSCConversionSelection> selected = new();
        // 所有标签页共用开窗时的预览。重算总价不能顺带更新另一页已经展示过的部位或档位。
        private readonly Dictionary<SSCConversionProjectDef, (SSCConversionSelection Selection,
            SSCConversionPreview Preview, string ReasonKey)[]> options = new();

        internal SSCConversionPreview? ConfirmedTrait { get; private set; }

        // 未选时 Quote 还没有特质行，子窗口仍须核对开窗时的原始载体。
        internal bool CanChooseTrait => IsCurrent && original.HasTracker(occupant, SSCConversionMeasure.BeautyTrait);

        internal bool ChooseTrait(SSCConversionPreview shown)
        {
            var choice = shown.Selection;
            if (!CanChooseTrait || choice.Project?.Worker is not ConversionWorker_BeautyTrait ||
                !SSCConversionUtility.TryQuote(occupant, new[] { choice }, out var current, out _) ||
                !shown.Matches(current.Items[0]) || !CanChooseTrait) return false;
            ConfirmedTrait = shown;
            ChangeSelection(choice.Project, choice);
            return true;
        }

        internal Map OriginalMap { get; }
        internal SSCConversionQuote Quote { get; private set; }
        internal string ReasonKey { get; private set; } = "SSC_Conversion_Empty";
        internal int Count => selected.Count;

        /// <summary>
        /// 必须先于选项查询捕获原舱、地图和受术者。原版 SelectedPawn 是待入舱者，
        /// 人员进入容器后便会清空，不能用它判断谁拥有这份草稿。
        /// </summary>
        internal SSCConversionDraft(Building_SSCConversionPod pod, Pawn occupant)
        {
            this.pod = pod;
            this.occupant = occupant;
            occupancyVersion = pod.OccupancyVersion;
            OriginalMap = pod.Map;
            original = new SSCConversionSubject(occupant);
        }

        // 同一个 Pawn 仍在原舱也可能已经换过人格或需求对象；反过来，原角色也可能已经出舱。
        // 后遗症可在健康跟踪器未替换的情况下挂入。窗口绘制、改选和扣料前都核对当前状态，
        // 使旧草稿立即失效。缺电、缺料只影响启动，不阻止查看或试选。
        internal bool IsCurrent => pod.OccupancyVersion == occupancyVersion && pod.Map == OriginalMap &&
            pod.CanConfigureConversion(occupant) &&
            original.IsCurrent(occupant, Quote?.Items);

        // 0 表示已选无档项目，包含按肢体计费的凝胶化。只有 null 才表示未选。
        internal int? Tier(SSCConversionProjectDef project) =>
            selected.TryGetValue(project, out var selection) ? selection.Tier : null;

        internal string TargetIdeoId(SSCConversionProjectDef project) =>
            selected.TryGetValue(project, out var selection) ? selection.TargetIdeoId : null;

        internal (SSCConversionSelection Selection, SSCConversionPreview Preview, string ReasonKey)[]
            OptionsFor(SSCConversionProjectDef project)
        {
            if (!options.TryGetValue(project, out var rows))
                options[project] = rows = SSCConversionUtility.GetOptions(occupant, project).ToArray();
            return rows;
        }

        // 付款前整单复核。不能静默接受调价、改档、效果变化，或把旧窗口交给另一座舱。
        internal bool Matches(Building_SSCConversionPod target, Pawn pawn)
        {
            var shown = Quote;
            return pod == target && pawn == occupant && shown != null && IsCurrent &&
                SSCConversionUtility.TryQuote(pawn, selected.Values, out var current, out _) &&
                shown == Quote && IsCurrent && shown.PnaCost == current.PnaCost &&
                shown.Items.Count == current.Items.Count &&
                shown.Items.Zip(current.Items, (a, b) => a.Matches(b)).All(match => match);
        }

        /// <summary>仅在操作项目时重新核价。清空最后一项时同样走空方案判定，避免留下上一轮的工时与后效。</summary>
        internal void Change(SSCConversionProjectDef project, int? tier)
        {
            // 文化和魅力特质没有默认目标，普通的整行切换只负责撤选。
            if (tier.HasValue && project.Worker is ConversionWorker_Ideology or ConversionWorker_BeautyTrait) return;
            if (!tier.HasValue && project == ConfirmedTrait?.Selection.Project) ConfirmedTrait = null;
            ChangeSelection(project, tier.HasValue ? new SSCConversionSelection(project, tier.Value) : null);
        }

        // 只接收打开菜单时的具体选项。已关闭菜单、换人、换载体和已移除目标均不得自动改选。
        internal void ChooseIdeology(SSCConversionSelection choice)
        {
            if (!IsCurrent || !original.HasTracker(occupant, SSCConversionMeasure.Ideology) ||
                choice.Project?.Worker is not ConversionWorker_Ideology ||
                !options.TryGetValue(choice.Project, out var rows) ||
                !rows.Any(row => row.ReasonKey == null && row.Selection == choice)) return;
            ChangeSelection(choice.Project, choice);
        }

        private void ChangeSelection(SSCConversionProjectDef project, SSCConversionSelection? choice)
        {
            // 先撤掉上一次报价。即便新人员的项目和数值完全相同，也不能沿用此窗口的选择。
            Quote = null;
            ReasonKey = "SSC_Conversion_Ineligible";
            if (!IsCurrent) return;
            if (choice.HasValue) selected[project] = choice.Value;
            else selected.Remove(project);

            bool WasShown(SSCConversionPreview item)
            {
                if (!original.HasTracker(occupant, item.Measure)) return false;
                // TryQuote 已对比特质清单并保留原预览。其余项目沿用开窗时的选项。
                if (item.Measure == SSCConversionMeasure.BeautyTrait) return ConfirmedTrait.HasValue;
                return OptionsFor(item.Selection.Project)
                    .Any(option => option.ReasonKey == null && option.Preview.Matches(item));
            }
            if (SSCConversionUtility.TryQuote(occupant, selected.Values, out var quote, out var reason, ConfirmedTrait) &&
                !quote.Items.All(WasShown))
            {
                // 例如同一部位更换了器官，价格和进度仍可能与旧行完全一致。
                ReasonKey = "SSC_Pod_Changed";
                return;
            }
            // 报价中的项目查询可能经过其他模组的回调。即使新报价自身有效，也要再核对开窗时的舱位。
            if (!IsCurrent) return;
            Quote = quote;
            ReasonKey = reason;
        }
    }
}
