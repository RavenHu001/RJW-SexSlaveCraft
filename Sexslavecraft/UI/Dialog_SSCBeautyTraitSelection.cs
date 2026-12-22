// AI 辅助生成
using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using static SexSlaveCraft.SSCTrainingWindowTheme;
using static SexSlaveCraft.Dialog_SSCConversionPod;
using Worker = SexSlaveCraft.ConversionWorker_BeautyTrait;

namespace SexSlaveCraft
{
    /// <summary>选择状态只在本窗口内变化。关闭时不提交，查看已付款项目时不枚举候选或重算冲突。</summary>
    internal sealed class Dialog_SSCBeautyTraitSelection : Window
    {
        private sealed class Entry : SSCBeautyTraitLabel
        {
            internal readonly string Mod;
            internal readonly bool Positive;
            private (string Reason, SSCBeautyTraitChange Change, SSCBeautyTraitLabel Blocker)? preview;
            internal Rect Bounds;
            internal string Tip;
            internal float TipHeight;
            private string measured;
            private float width;

            internal Entry(Pawn pawn, SSCBeautyTraitKey key) : base(pawn, key)
            {
                Mod = Trait?.def.modContentPack?.Name ?? key.DefName;
                Positive = Trait?.CurrentData.statOffsets?.Any(s => s?.stat == StatDefOf.PawnBeauty && s.value > 0) == true;
            }

            // 标签和详情标题均使用母窗口字号。只有富文本或消歧后缀变化时才重新测量。
            internal float Width(string label)
            {
                if (measured != label)
                {
                    measured = label;
                    width = Text.CalcSize(label).x;
                }
                return width;
            }

            // 搜索和正负筛选只读名称及偏移。可见行和“可选”筛选才需要核对角色，
            // 同一窗口内复用首次预览。确认时由草稿重新核对，不能更新原替换授权。
            internal (string Reason, SSCBeautyTraitChange Change, SSCBeautyTraitLabel Blocker) Preview(Pawn pawn)
            {
                if (preview.HasValue) return preview.Value;
                var status = SSCBeautyTraitUtility.Preview(pawn, Key, out var change, out var blocker);
                preview = (Worker.Reason(status), change,
                    blocker == null ? null : new SSCBeautyTraitLabel(pawn, new SSCBeautyTraitKey(blocker)));
                return preview.Value;
            }
        }

        private readonly Pawn pawn;
        private readonly Func<bool> current;
        private readonly Func<SSCConversionPreview, bool> choose;
        private readonly SSCConversionProjectDef project;
        private readonly Entry[] entries;
        private readonly int price;
        private readonly List<Entry> lost = new();
        private Entry gain;

        private readonly string[] filters = { "SSC_Beauty_All", "SSC_Beauty_Available", "SSC_Beauty_Positive", "SSC_Beauty_Negative" };
        private List<Entry> visible;
        private Entry selected;
        private SSCConversionPreview? shown;
        private string search = "", error;
        private int filter;
        private bool filterOpen;
        private Vector2 candidates, conflicts, detail;
        private Rect candidateView, conflictView;
        private Entry tip, hover;
        private bool onLeft, pinned, hovered;
        private float hoverStart;
        private const float TagHeight = 34f;
        private const float TagPadding = 8f;
        private static readonly Color Accent = CorruptionAccent(1, 1);
        private static readonly Color Gain = new(.60f, .87f, .75f);
        private static readonly Color Loss = new(.99f, .68f, .60f);
        private static readonly Color Gold = Color.Lerp(CopperColor, PrimaryText, .60f);

        internal Dialog_SSCBeautyTraitSelection(Pawn pawn, SSCConversionProjectDef project,
            SSCConversionPreview? previous, Func<bool> current, Func<SSCConversionPreview, bool> choose)
        {
            this.pawn = pawn;
            this.project = project;
            this.current = current;
            this.choose = choose;
            forcePause = absorbInputAroundWindow = closeOnCancel = true;
            closeOnAccept = false;
            price = project?.pnaCost ?? previous.Value.PnaCost;
            if (choose == null)
            {
                shown = previous;
                if (shown?.Selection.TargetTrait is { } key) gain = new Entry(pawn, key);
                UpdateLosses();
                return;
            }

            entries = SSCBeautyTraitUtility.Candidates().Select(k => new Entry(pawn, k))
                .OrderBy(e => e.Name).ThenBy(e => e.Mod).ThenBy(e => e.Key.DefName).ThenBy(e => e.Key.Degree).ToArray();
            SSCBeautyTraitLabel.Disambiguate(entries);
            visible = entries.ToList();
            Select(entries.FirstOrDefault(e => e.Key == previous?.Selection.TargetTrait) ?? entries.FirstOrDefault());
        }

        public override Vector2 InitialSize => new(Mathf.Min(780, UI.screenWidth - 24), Mathf.Min(520, UI.screenHeight - 24));

        private void Select(Entry entry)
        {
            ClearTip();
            gain = selected = entry;
            var change = entry?.Preview(pawn).Change;
            shown = change == null ? null : Worker.Quote(project, change);
            error = null;
            UpdateLosses();
        }

        private void UpdateLosses()
        {
            lost.Clear();
            if (shown?.RemovedTraits is { } keys)
                foreach (var key in keys) lost.Add(new Entry(pawn, key));
            if (gain != null && lost.Count > 0)
            {
                // 被替换的特质可以没有魅力偏移，因此还要检查候选集合之外的重名。
                bool wasAmbiguous = gain.Ambiguous;
                SSCBeautyTraitLabel.Disambiguate(lost.Prepend(gain));
                if (gain.Ambiguous != wasAmbiguous) candidateView = default;
            }
            conflicts = Vector2.zero;
            conflictView = default;
        }

        private void Filter()
        {
            var term = search.Trim();
            visible = entries.Where(e =>
                (e.Name.IndexOf(term, StringComparison.CurrentCultureIgnoreCase) >= 0 ||
                 e.Mod.IndexOf(term, StringComparison.CurrentCultureIgnoreCase) >= 0) &&
                (filter == 0 || filter == 1 && e.Preview(pawn).Reason == null ||
                 filter == 2 && e.Positive || filter == 3 && !e.Positive)).ToList();
            candidates = Vector2.zero;
            candidateView = default;
            Select(visible.Contains(selected) ? selected : visible.FirstOrDefault());
        }

        public override void DoWindowContents(Rect rect)
        {
            if (!current()) { Close(false); return; }
            var oldFont = Text.Font;
            var oldAnchor = Text.Anchor;
            bool wrap = Text.WordWrap;
            try
            {
                Text.Anchor = TextAnchor.UpperLeft;
                Text.WordWrap = false;
                Text.Font = PodFont;
                Label(new Rect(0, 0, rect.width * .68f, 36), "SSC_Pod_BeautyTrait".Translate(), PrimaryText);
                Label(new Rect(rect.width * .69f, 0, rect.width * .31f, 36), pawn.LabelShortCap,
                    Gold, TextAnchor.MiddleRight);
                var left = new Rect(0, 44, Mathf.Floor((rect.width - 12) * .5f), rect.height - 104);
                var right = new Rect(left.xMax + 12, left.y, left.width, left.height);
                hovered = false;
                Widgets.DrawBoxSolidWithOutline(left, ControlColor, DividerColor);
                Widgets.DrawBoxSolidWithOutline(right, ControlColor, DividerColor);
                // 浮层占用对侧区域，下面的滚动条和按钮不会同时接收输入。
                if (tip == null || onLeft)
                {
                    if (choose == null) DrawGain(left.ContractedBy(9), true);
                    else DrawCandidates(left.ContractedBy(9));
                }
                if (tip == null || !onLeft) DrawChanges(right.ContractedBy(9));
                if (Event.current.type == EventType.Repaint && !hovered && !pinned) ClearTip();
                if (tip != null) DrawTip(onLeft ? right : left);
                DrawActions(new Rect(0, rect.yMax - 44, rect.width, 44));
            }
            finally
            {
                Text.Font = oldFont;
                Text.Anchor = oldAnchor;
                Text.WordWrap = wrap;
            }
        }

        private void DrawCandidates(Rect area)
        {
            float split = area.width * .59f;
            var query = new Rect(area.x, area.y, split - 6, 40);
            var button = new Rect(query.xMax + 6, area.y, area.width - split, 40);
            var menu = new Rect(button.x, button.yMax + 3, button.width, filters.Length * 40);
            if (filterOpen && Event.current.type == EventType.MouseDown &&
                !Mouse.IsOver(menu) && !Mouse.IsOver(button))
            {
                filterOpen = false;
                Event.current.Use();
            }
            var value = Widgets.TextField(query, search);
            if (value != search) { search = value; Filter(); }
            if (search.Length == 0 && !Mouse.IsOver(query))
                Label(new Rect(query.x + 6, query.y, query.width - 12, query.height),
                    "SSC_Beauty_Search".Translate(), DisabledText);
            if (PanelButton(button, filters[filter].Translate() + " ▾", true, filterOpen))
            {
                ClearTip();
                filterOpen = !filterOpen;
            }
            area.yMin += 50;
            if (visible.Count == 0)
            {
                Label(area, "SSC_Beauty_Empty".Translate(), SecondaryText, TextAnchor.MiddleCenter);
            }
            else
            {
                var source = new Rect(area.x, area.yMax - 34, area.width, 34);
                Widgets.DrawBoxSolid(new Rect(area.x, source.y - 3, area.width, 1), DividerColor);
                if (selected != null)
                {
                    using var sourceFont = new TextBlock(GameFont.Small);
                    Label(source, selected.Mod, SecondaryText);
                }
                area.yMax = source.y - 9;
                DrawTags(area, visible, ref candidates, true);
            }

            // 原版 FloatMenu 强制使用小号字体。就地绘制下拉项，和母窗口共用字号与按钮。
            if (!filterOpen) return;
            for (int i = 0; i < filters.Length; i++)
            {
                var option = new Rect(menu.x, menu.y + i * 40, menu.width, 40);
                if (!PanelButton(option, filters[i].Translate(), true, i == filter)) continue;
                filter = i;
                filterOpen = false;
                Filter();
                break;
            }
        }

        private static void Heading(Rect area, string title, Color color)
        {
            var bar = new Rect(area.x, area.y, area.width, 36);
            Widgets.DrawBoxSolid(bar, Color.Lerp(ControlColor, color, .10f));
            Widgets.DrawBoxSolid(new Rect(bar.x, bar.y, 4, bar.height), color);
            Label(new Rect(bar.x + 13, bar.y, bar.width - 20, bar.height), title, color);
        }

        private void DrawGain(Rect area, bool left)
        {
            Heading(area, "SSC_Beauty_Gain".Translate(), Gain);
            if (gain != null)
            {
                using var font = new TextBlock(TextAnchor.MiddleLeft);
                float width = Mathf.Min(area.width, TagWidth(gain));
                DrawTag(new Rect(area.x, area.y + 40, width, TagHeight), gain, left, false, true);
            }
            else Label(new Rect(area.x, area.y + 40, area.width, 34),
                choose == null ? "SSC_Beauty_Unavailable".Translate() : "—", DisabledText);
        }

        private void DrawChanges(Rect area)
        {
            if (choose != null)
            {
                DrawGain(area, false);
                area.yMin += 40 + TagHeight + 12;
                if (selected == null) return;
            }
            if (shown?.RemovedTraits == null || error != null)
            {
                var preview = selected?.Preview(pawn);
                string reason = (error ?? preview?.Reason ?? "SSC_Beauty_Unavailable").Translate();
                if (preview?.Blocker is { } blocker) reason += "\n" + blocker.LabelText;
                Text.WordWrap = true;
                Widgets.DrawBoxSolidWithOutline(area, PanelColor, DividerColor);
                using (new TextTint(Loss)) Widgets.Label(area.ContractedBy(12), reason);
                Text.WordWrap = false;
                return;
            }
            Heading(area, "SSC_Beauty_Lose".Translate(lost.Count), Loss);
            area.yMin += 42;
            if (lost.Count == 0)
            {
                Label(new Rect(area.x, area.y, area.width, 34), "SSC_Pod_None".Translate(), SecondaryText);
            }
            else DrawTags(area, lost, ref conflicts, false);
        }

        // 沿用原版换行算法，测量和绘制使用同一字号及内边距，避免放大后标签重叠。
        private static float TagWidth(Entry entry) => Mathf.Ceil(entry.Width(entry.LabelText)) + 2 * TagPadding;

        private void DrawTags(Rect area, List<Entry> tags, ref Vector2 scroll, bool left)
        {
            using var font = new TextBlock(TextAnchor.MiddleLeft);
            // 窗口尺寸固定，只有筛选或替换清单变化时才需要重新排列。每次绘制仍读取实时标签颜色。
            ref Rect view = ref (left ? ref candidateView : ref conflictView);
            if (view.width == 0)
            {
                Rect Layout(float width) => GenUI.DrawElementStack(new Rect(0, 0, width, area.height),
                    TagHeight, tags, (r, e) => e.Bounds = r, e => Mathf.Min(width, TagWidth(e)),
                    6f, 7f, allowOrderOptimization: false);
                view = Layout(area.width);
                if (view.height > area.height) view = Layout(area.width - 18);
            }
            bool inside = Mouse.IsOver(area);
            Widgets.BeginScrollView(area, ref scroll, view);
            try
            {
                foreach (var entry in tags)
                {
                    var r = entry.Bounds;
                    if (r.y > scroll.y + area.height) break;
                    if (r.yMax >= scroll.y) DrawTag(r, entry, left, left, inside);
                }
            }
            finally { Widgets.EndScrollView(); }
        }

        private void DrawTag(Rect rect, Entry entry, bool left, bool candidate, bool inside)
        {
            bool active = candidate && selected == entry;
            bool over = inside && Mouse.IsOver(rect);
            bool blocked = candidate && entry.Preview(pawn).Reason != null;
            Widgets.DrawBoxSolid(rect, active ? SelectedColor : CharacterCardUtility.StackElementBackground);
            if (over) Widgets.DrawHighlight(rect);
            if (active || pinned && tip.Key == entry.Key)
                Widgets.DrawBoxSolidWithOutline(rect, Color.clear, active ? Accent : CopperColor, 1);
            if (blocked) Widgets.DrawBoxSolid(new Rect(rect.x + 2, rect.yMax - 3, rect.width - 4, 2), Loss);

            // CharacterCardUtility 的单个标签在内部委托中绘制。保留原版文字入口，
            // 只在背景、边框和下划线上表达状态，避免用主题色覆盖特性文字。
            var label = new Rect(rect.x + TagPadding, rect.y, rect.width - 2 * TagPadding, rect.height);
            string text = entry.LabelText;
            float width = entry.Width(text);
            if (width <= label.width) Widgets.Label(label, text);
            else
            {
                // 超长富文本不能截断颜色标签，裁切显示区域，悬停仍可查看全名。
                Widgets.BeginGroup(label);
                try { Widgets.Label(new Rect(0, 0, width + 1, label.height), text); }
                finally { Widgets.EndGroup(); }
                TooltipHandler.TipRegion(rect, text);
            }
            if (filterOpen) return;
            bool click = Widgets.ButtonInvisible(rect);
            if (click && candidate && !active) Select(entry);
            else if (over) Inspect(entry, left, click);
        }

        private void ClearTip()
        {
            hover = tip = null;
            pinned = false;
            detail = Vector2.zero;
        }

        private void Inspect(Entry entry, bool left, bool click)
        {
            hovered = true;
            if (pinned && !click) return;
            if (click && pinned && tip.Key == entry.Key) { ClearTip(); return; }
            if (hover != entry || onLeft != left)
            {
                ClearTip();
                hover = entry;
                onLeft = left;
                hoverStart = Time.realtimeSinceStartup;
            }
            if (!click && Time.realtimeSinceStartup - hoverStart < .65f) return;
            if (entry.Trait == null) return;
            // 原版详情按需生成，复用标签的临时特质，不写入角色。
            entry.Tip ??= entry.Trait.TipString(pawn);
            tip = entry;
            pinned = click;
        }

        private void DrawTip(Rect area)
        {
            Widgets.DrawBoxSolidWithOutline(area, PanelColor, CopperColor);
            var header = new Rect(area.x + 1, area.y + 1, area.width - 2, 66);
            Widgets.DrawBoxSolid(header, HeaderColor);
            Widgets.DrawBoxSolid(new Rect(header.x, header.yMax, header.width, 1), CopperColor);
            var title = new Rect(header.x + 14, header.y + 5, header.width - 68, 34);
            string name = tip.LabelText;
            if (tip.Width(name) <= title.width) Widgets.Label(title, name);
            else Label(title, name.StripTags(), PrimaryText);
            // 仅详情内的来源和正文缩小一档，测高与绘制共用字号，退出浮层时自动恢复。
            using var detailFont = new TextBlock(GameFont.Small);
            Label(new Rect(title.x, title.y + 33, title.width, 24), tip.Mod, SecondaryText);
            if (pinned && PanelButton(new Rect(header.xMax - 42, header.y + 15, 36, 36), "×", true))
            {
                ClearTip();
                return;
            }
            // 卡头固定，原版详情按实际正文宽度换行、测高，长文本只在卡内滚动。
            area = area.ContractedBy(16);
            area.yMin = header.yMax + 16;
            Text.WordWrap = true;
            string text = tip.Tip;
            float width = area.width - 18;
            // 浮层两侧等宽且窗口固定，同一条目只在首次展开时用小号正文测高。
            if (tip.TipHeight == 0) tip.TipHeight = Text.CalcHeight(text, width) + 8;
            var view = new Rect(0, 0, width, tip.TipHeight);
            Widgets.BeginScrollView(area, ref detail, view);
            try { Widgets.Label(view, text); }
            finally { Widgets.EndScrollView(); Text.WordWrap = false; }
        }

        public override void OnCancelKeyPressed()
        {
            if (filterOpen) { filterOpen = false; Event.current.Use(); return; }
            if (tip == null) { base.OnCancelKeyPressed(); return; }
            ClearTip();
            Event.current.Use();
        }

        private void DrawActions(Rect r)
        {
            Widgets.DrawBoxSolid(new Rect(0, r.y - 8, r.width, 1), DividerColor);
            Label(new Rect(0, r.y, r.width * .25f, r.height), price + " PNA", Gold);
            float width = Mathf.Min(220, r.width * .42f);
            float x = choose == null ? r.xMax : r.xMax - width - 10;
            if (PanelButton(new Rect(x - 110, r.y, 110, r.height),
                (choose == null ? "Close" : "CancelButton").Translate(), true))
            {
                Close();
                return;
            }
            if (choose == null) return;
            int count = shown?.RemovedTraits.Count ?? 0;
            string label = count > 0 ? "SSC_Beauty_Replace".Translate(count) : "SSC_Beauty_Confirm".Translate();
            // 固定的详情遮挡了待移除清单时，先关闭详情再确认。
            bool enabled = shown.HasValue && error == null && !(pinned && onLeft);
            if (PanelButton(new Rect(r.xMax - width, r.y, width, r.height), label, enabled, selected: enabled))
            {
                if (current() && shown.Value.PnaCost == price && choose(shown.Value)) Close();
                else { ClearTip(); error = "SSC_Pod_Changed"; }
            }
        }
    }
}
