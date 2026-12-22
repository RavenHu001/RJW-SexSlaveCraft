// AI 辅助生成
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace SexSlaveCraft
{
    /// <summary>候选属于当前世界。名称、菜单位置和派系主文化都不能用来恢复已付目标。</summary>
    internal sealed class ConversionWorker_Ideology : SSCConversionSingleWorker
    {
        internal override SSCConversionMeasure Measure => SSCConversionMeasure.Ideology;

        private static IdeoManager Manager => ModsConfig.IdeologyActive ? Current.Game?.World?.ideoManager : null;

        internal static Ideo Resolve(string id) => string.IsNullOrEmpty(id) ? null :
            Manager?.IdeosListForReading.FirstOrDefault(i => i.GetUniqueLoadID() == id);

        internal static string DisplayName(Ideo ideo)
        {
            if (ideo == null) return "SSC_Conversion_IdeologyUnavailable".Translate();
            bool duplicate = Manager.IdeosListForReading.Any(i => i != ideo && !i.hidden && i.name == ideo.name);
            return duplicate ? $"{ideo.name} #{ideo.id}" : ideo.name;
        }

        internal string Availability(Pawn pawn)
        {
            if (Manager is not { classicMode: false } manager) return "SSC_Conversion_IdeologyInactive";
            // 婴儿的 Certainty getter 会写入状态，且 SetIdeo 会拒绝改信。预览必须只读。
            if (pawn.ideo?.Ideo is not { id: >= 0 } source || pawn.DevelopmentalStage.Baby() ||
                !manager.IdeosListForReading.Contains(source)) return "SSC_Conversion_NoIdeology";
            return null;
        }

        private static bool Candidate(Ideo target, Ideo source) =>
            target is { id: >= 0, hidden: false, solid: false, classicMode: false } && target != source;

        internal IEnumerable<SSCConversionPreview> Options(Pawn pawn, SSCConversionProjectDef project)
        {
            var tracker = pawn.ideo;
            foreach (var target in Manager.IdeosInViewOrder)
                if (Candidate(target, tracker.Ideo))
                    yield return MakePreview(tracker, new SSCConversionSelection(project, TargetIdeoId: target.GetUniqueLoadID()));
        }

        private SSCConversionPreview MakePreview(Pawn_IdeoTracker tracker, SSCConversionSelection selection) =>
            new(selection, Measure, tracker.Certainty, 1f, selection.Project.pnaCost,
                SourceIdeoId: tracker.Ideo.GetUniqueLoadID());

        internal override string Preview(Pawn pawn, SSCConversionSelection selection, out SSCConversionPreview preview)
        {
            preview = default;
            string reason = Availability(pawn);
            if (reason != null) return reason;
            if (!Candidate(Resolve(selection.TargetIdeoId), pawn.ideo.Ideo)) return "SSC_Conversion_IdeologyUnavailable";
            preview = MakePreview(pawn.ideo, selection);
            return null;
        }

        internal override SSCConversionResult Apply(Pawn pawn, SSCConversionPreview item, SSCConversionSubject subject)
        {
            var tracker = pawn.ideo;
            var target = Resolve(item.Selection.TargetIdeoId);
            bool Current() => pawn.Spawned && !pawn.Dead && !pawn.Suspended && subject.IsOwner(pawn) &&
                subject.HasTracker(pawn, Measure) && tracker.Ideo == target && Manager is { classicMode: false } &&
                Resolve(item.Selection.TargetIdeoId) == target;
            if (!Candidate(target, tracker.Ideo) || tracker.Ideo != Resolve(item.SourceIdeoId))
                return item.Result("SSC_Pod_LetterChanged");

            // SetIdeo 负责成员关系、历史和需求等原版通知。回调若换人、换载体或再次改信，
            // 不能把确信度补给新对象。用实际出舱值报告，付款时的确信度可能已经过时。
            string source = DisplayName(tracker.Ideo);
            float before = tracker.Certainty;
            tracker.SetIdeo(target);
            if (!Current()) return item.Result("SSC_Pod_LetterChanged");
            // 1.7 原版改信后至少有 60%，正增量经年龄修正后至少保留一半，原版自行封顶。
            if (tracker.Certainty < 1f) tracker.OffsetCertainty(1f);
            if (!Current()) return item.Result("SSC_Pod_LetterChanged");
            return new SSCConversionResult(Measure, before, null,
                IdeologyChange: $"{source} ({before.ToStringPercent()}) → {DisplayName(target)} ({tracker.Certainty.ToStringPercent()})");
        }
    }
}
