// AI 辅助生成
using System;
using System.Linq;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using static SexSlaveCraft.SSCTrainingWindowTheme;

namespace SexSlaveCraft
{
    /// <summary>
    /// 同一套布局展示可编辑草稿或已付款疗程。前者由项目选择刷新报价，后者只读取原计划。
    /// 确认启动和中止都交回开窗时绑定的舱体，窗口不直接写入人员、库存或疗程进度。
    /// </summary>
    internal sealed class Dialog_SSCConversionPod : Window
    {
        // 窗口沿用调教管理的底色。玫紫色只标出玩家的选择和实际变化，铜色保留给费用及后效。
        private static readonly Color Accent = CorruptionAccent(1, 1);
        private static readonly Color Highlight = Color.Lerp(SettingsPanelColor, SelectedColor, .62f);
        private static readonly Color ActiveButton = Color.Lerp(SelectedColor, Accent, .14f);
        // 状态表和不可选项目仍是需要阅读的信息。禁用状态另有横杠、暗底和悬浮提示。
        private static readonly Color BodyInk = Color.Lerp(SecondaryText, PrimaryText, .68f);
        private static readonly Color MutedInk = Color.Lerp(DisabledText, SecondaryText, .8f);
        private static readonly Color Gold = Color.Lerp(CopperColor, PrimaryText, .55f);
        private static readonly Color Online = new(.63f, .83f, .74f);
        internal const GameFont PodFont = GameFont.Medium;
        private const float TierHeight = 54f;
        private const float ButtonPadding = 4f;
        private readonly Building_SSCConversionPod pod;
        private readonly Pawn pawn;
        private readonly SSCConversionDraft draft;
        private readonly SSCConversionPlan plan;
        private readonly (SSCConversionPreview Item, string Details)[][] paidPages;
        private readonly ProjectRow[][] pages;
        private int page;
        private readonly Map originalMap;
        private FloatMenu ideologyMenu;
        private SSCConversionQuote Quote => plan?.Quote ?? draft?.Quote;
        private readonly bool powered;
        private readonly int stock;
        private Vector2 scroll;

        /// <summary>
        /// 保留所有档位及其禁用原因。过滤掉重复收益档位会使剩余按钮的序号偏移，
        /// 例如恶堕率 65% 时仍应看到四档，但只有前两档可点。
        /// </summary>
        private sealed class ProjectRow
        {
            internal readonly SSCConversionProjectDef Def;
            internal readonly (SSCConversionSelection Selection, SSCConversionPreview Preview, string ReasonKey)[] Options;
            internal readonly int? DefaultTier;
            internal readonly bool HasTiers;
            internal readonly bool ChooseCulture;
            internal readonly bool ChooseTrait;
            internal readonly string TraitReason;
            internal string Details;
            internal void ClearCulture()
            {
                Details = IdeologySource(Options[0].Preview);
            }
            internal ProjectRow(SSCConversionDraft draft, SSCConversionProjectDef def, Pawn pawn)
            {
                Def = def;
                HasTiers = def.tiers?.Count > 0 && def.ConfigurationError() == null;
                // 特质行没有默认选择，也不为显示固定价扫描全局的 TraitDef。
                if (def.Worker is ConversionWorker_BeautyTrait)
                {
                    ChooseTrait = true;
                    TraitReason = ConversionWorker_BeautyTrait.Availability(pawn, def);
                    return;
                }
                Options = draft.OptionsFor(def);
                // 部位清单与开窗时的报价共用生命周期。只缓存明细文字，提交和出舱仍检查实际身体。
                ChooseCulture = def.Worker is ConversionWorker_Ideology && Options[0].ReasonKey == null;
                if (ChooseCulture) ClearCulture();
                else Details = ProjectDetails(Options[0].Preview, pawn);
                // 点击整行时采用首个可用档，直接点档位时则使用所点的档位。
                // 无档选项的 0 是有效值，只有整行都不可用时 DefaultTier 才为 null。
                foreach (var option in Options)
                {
                    if (option.ReasonKey != null) continue;
                    DefaultTier = option.Selection.Tier;
                    break;
                }
            }

            internal int DisplayCost(int? selected)
            {
                // 未勾选时展示勾选本行的价格，不计入底栏。禁用选项没有有效报价，
                // 固定项目显示 XML 原价，分档项目显示首档价，不能读取默认 Preview 的零值。
                if (!DefaultTier.HasValue) return HasTiers ? Def.tiers[0].pnaCost : Def.pnaCost;
                int tier = selected ?? DefaultTier.Value;
                return Options[HasTiers ? tier - 1 : 0].Preview.PnaCost;
            }
        }

        /// <summary>
        /// 开窗时暂停游戏，电网、库存和各档资格只读一次，避免每次重绘都遍历电网或重新报价。
        /// 只有勾选、撤选、改档才刷新合计，提交仍由舱体复核。运行中只读原方案，不创建可编辑草稿。
        /// </summary>
        internal Dialog_SSCConversionPod(Building_SSCConversionPod pod, Pawn pawn, SSCConversionPlan plan = null)
        {
            this.pod = pod;
            this.pawn = pawn;
            this.plan = plan;
            originalMap = pod.Map;
            powered = plan != null ? pod.RunningPowered : pod.HasConversionPower;
            stock = Mathf.FloorToInt(pod.AvailablePna);
            if (plan == null)
            {
                draft = new SSCConversionDraft(pod, pawn);
                var all = DefDatabase<SSCConversionProjectDef>.AllDefsListForReading
                    .OrderBy(def => def.displayOrder).ThenBy(def => def.defName, StringComparer.Ordinal)
                    .Select(def => new ProjectRow(draft, def, pawn)).ToArray();
                pages = new[] { all.Where(r => r.Def.category != "Body").ToArray(),
                    all.Where(r => r.Def.category == "Body").ToArray() };
            }
            else
            {
                // 已付方案不重新枚举身体。原 Def 丢失时仍可按保存的指标归类。
                static bool Body(SSCConversionPreview item) => item.Selection.Project?.category == "Body" ||
                    (item.Selection.Project == null && SSCConversionUtility.IsBody(item.Measure));
                var all = plan.Quote.Items.OrderBy(item => item.Selection.Project?.displayOrder)
                    .Select(item => (Item: item, Details: ProjectDetails(item, pawn))).ToArray();
                paidPages = new[] { all.Where(i => !Body(i.Item)).ToArray(), all.Where(i => Body(i.Item)).ToArray() };
                if (paidPages[0].Length == 0) page = 1;
            }
            forcePause = true;
            absorbInputAroundWindow = true;
            closeOnCancel = true;
            closeOnAccept = false;
            doCloseX = true;
        }

        public override Vector2 InitialSize => new(Mathf.Min(990f, UI.screenWidth - 24f),
            Mathf.Min(550f, UI.screenHeight - 24f));

        public override void DoWindowContents(Rect rect)
        {
            // 不跟随地图选择，不在失效后用当前舱内人员重建草稿。
            if (Scribe.mode != LoadSaveMode.Inactive || Find.CurrentMap != originalMap || pod.Map != originalMap ||
                (plan == null ? !draft.IsCurrent : !pod.HoldsPlan(plan, pawn) || !plan.Running || !Quote.Subject.IsOwner(pawn)))
            {
                Close(false);
                return;
            }

            var font = Text.Font;
            var anchor = Text.Anchor;
            bool wrap = Text.WordWrap;
            try
            {
                Text.Font = PodFont;
                Text.WordWrap = false;
                Widgets.DrawBoxSolid(rect, WindowColor);
                DrawHeader(new Rect(0, 0, rect.width, 46));
                var area = new Rect(0, 48, rect.width, rect.height - 110);
                float left = Mathf.Floor(area.width * .39f);
                // 先处理右侧本次点击，再让角色对照和底栏读取同一份新报价。
                DrawProjects(new Rect(left + 12, area.y, area.width - left - 12, area.height));
                DrawSubject(new Rect(0, area.y, left, area.height));
                DrawFooter(new Rect(0, rect.height - 56, rect.width, 56));
            }
            finally
            {
                Text.Font = font;
                Text.Anchor = anchor;
                Text.WordWrap = wrap;
            }
        }

        internal static void Label(Rect rect, string text, Color color, TextAnchor align = TextAnchor.MiddleLeft)
        {
            var font = Text.Font;
            var anchor = Text.Anchor;
            try
            {
                Text.Anchor = align;
                // 窄屏、长人名或译文放不下时只缩小这一项，按实际使用的字体截断并保留全文提示。
                string shown = text;
                if (Text.LineHeight > rect.height || Text.CalcSize(text).x > rect.width)
                {
                    Text.Font = GameFont.Small;
                    shown = text.Truncate(rect.width);
                }
                using (new TextTint(color)) Widgets.Label(rect, shown);
                if (shown != text) TooltipHandler.TipRegion(rect, text);
            }
            finally
            {
                Text.Font = font;
                Text.Anchor = anchor;
            }
        }

        private void DrawHeader(Rect rect)
        {
            float right = rect.xMax - 22;
            float slot = Mathf.Min(196, rect.width * .255f);
            float divider = right - slot;
            Label(new Rect(14, 0, divider - slot - 20, rect.height), pod.def.LabelCap, PrimaryText);
            string power = (plan == null ? powered ? "SSC_Pod_Powered" : "SSC_Pod_NoPower"
                : powered ? "SSC_Pod_Running" : "SSC_Pod_Paused").Translate();
            float span = Mathf.Min(slot - 32, Text.CalcSize(power).x + 2);
            Widgets.DrawBoxSolid(new Rect(divider - span - 32, 20, 7, 7), powered ? Online : Gold);
            Label(new Rect(divider - span - 16, 0, span, rect.height), power, BodyInk, TextAnchor.MiddleRight);
            Widgets.DrawBoxSolid(new Rect(divider, 14, 1, 18), DividerColor);
            Label(new Rect(divider + 16, 0, slot - 16, rect.height), plan == null
                ? "SSC_Pod_Stock".Translate(stock) : "SSC_Pod_Paid".Translate(Quote.PnaCost), PrimaryText);
        }

        private void DrawSubject(Rect panel)
        {
            Widgets.DrawBoxSolid(panel, PanelColor);
            Rect r = panel.ContractedBy(14);
            float row = r.height / 10f;
            float side = row * 2.4f;
            Rect portrait = new(r.x, r.y, side, side);
            Widgets.DrawBoxSolidWithOutline(portrait, ControlColor, DividerColor, 1);
            GUI.DrawTexture(portrait, PortraitsCache.Get(pawn, new Vector2(128, 128), Rot4.South, cameraZoom: 1.5f));
            float x = portrait.xMax + 12;
            Label(new Rect(x, r.y, r.xMax - x, side / 2), pawn.LabelShortCap, PrimaryText, TextAnchor.LowerLeft);
            string status = pawn.IsPrisonerOfColony ? "SSC_Pod_Prisoner" :
                pawn.IsSlaveOfColony ? "SSC_Pod_Slave" : "SSC_Pod_Colonist";
            Label(new Rect(x, r.y + side / 2, r.xMax - x, side / 2), status.Translate(), BodyInk);

            float y = r.y + 2.6f * row;
            void Compare(string title, string before, string after, bool heading = false)
            {
                bool changed = !heading && before != after;
                Color ink = heading ? Gold : changed ? PrimaryText : BodyInk;
                Label(new Rect(r.x, y, r.width * .42f, row), title, heading ? ink : BodyInk);
                Label(new Rect(r.x + r.width * .42f, y, r.width * .22f, row), before, ink, TextAnchor.MiddleCenter);
                if (changed)
                    Label(new Rect(r.x + r.width * .64f, y, r.width * .09f, row), "→", Accent, TextAnchor.MiddleCenter);
                Label(new Rect(r.x + r.width * .73f, y, r.width * .27f, row), after,
                    changed ? Accent : ink, TextAnchor.MiddleRight);
                y += row;
            }
            Compare("SSC_Pod_State".Translate(), "SSC_Pod_Now".Translate(), "SSC_Pod_After".Translate(), true);
            Widgets.DrawBoxSolid(new Rect(r.x, y, r.width, 1), DividerColor);
            // 未选项目沿用当前值。已选项目同时使用报价里的前、后值，避免重复实现封顶和资格规则。
            // 未初始化的意志、抵抗和缺失的需求显示空值，不能把不可用选项的默认 Preview 当作 0。
            void Metric(SSCConversionMeasure measure)
            {
                float? value = SSCConversionUtility.ReadValue(pawn, measure);
                float? result = value;
                if (Quote != null)
                    foreach (var item in Quote.Items)
                        if (item.Measure == measure && item.Selection.Project != null)
                        {
                            value = item.Before;
                            result = item.After;
                            break;
                        }
                Compare(SSCConversionUtility.MeasureLabel(measure), SSCConversionUtility.FormatValue(measure, value),
                    SSCConversionUtility.FormatValue(measure, result));
            }
            Metric(SSCConversionMeasure.Corruption);
            Metric(SSCConversionMeasure.Unwavering);
            Metric(SSCConversionMeasure.Will);
            Metric(SSCConversionMeasure.Resistance);

            y += row * .2f;
            Widgets.DrawBoxSolid(new Rect(r.x, y, r.width, 1), DividerColor);
            y += row * .2f;
            var quote = Quote;
            Label(new Rect(r.x, y, r.width * .7f, row), "SSC_Pod_Hypnosis".Translate(), BodyInk);
            Label(new Rect(r.x + r.width * .7f, y, r.width * .3f, row), quote?.Hypnosis.ToStringPercent() ?? "—",
                quote == null ? MutedInk : Accent, TextAnchor.MiddleRight);
            Label(new Rect(r.x, y + row, r.width * .45f, row), "SSC_Pod_Effects".Translate(), BodyInk);
            string effects = quote == null ? "—" : Building_SSCConversionPod.RecoveryText(quote.RecoveryTicks);
            Label(new Rect(r.x + r.width * .45f, y + row, r.width * .55f, row), effects,
                quote == null ? MutedInk : Gold, TextAnchor.MiddleRight);
        }

        private static string Hours(int ticks) => "SSC_Pod_Hours".Translate(ticks / GenDate.TicksPerHour);

        private void DrawProjects(Rect rect)
        {
            Widgets.DrawBoxSolid(rect, WindowColor);
            Widgets.DrawBoxSolid(new Rect(rect.x, rect.y, rect.width, 40), HeaderColor);
            // 切页不触碰草稿，计数和底栏始终包含另一页。只读视图禁用没有已付项目的页。
            float tabWidth = rect.width * .32f;
            for (int i = 0; i < 2; i++)
            {
                var tab = new Rect(rect.x + i * (tabWidth + 2), rect.y, tabWidth, 40);
                bool available = plan == null ? pages[i].Length > 0 : paidPages[i].Length > 0;
                if (PanelButton(tab, (i == 0 ? "SSC_Pod_Mental" : "SSC_Pod_Body").Translate(), available, page == i)
                    && page != i)
                {
                    page = i;
                    scroll = Vector2.zero;
                }
            }
            int count = plan == null ? draft.Count : Quote.Items.Count;
            Label(new Rect(rect.x + rect.width * .66f, rect.y, rect.width * .34f - 12, 40),
                "SSC_Pod_Count".Translate(count), count == 0 ? BodyInk : Accent, TextAnchor.MiddleRight);

            // 仅项目区滚动，低分辨率下切换档位时仍能看到左侧结果和底栏合计。
            Rect viewport = new(rect.x, rect.y + 42, rect.width, rect.height - 42);
            var rows = pages?[page];
            var committed = paidPages?[page];
            int length = rows?.Length ?? committed.Length;
            float tierHeight = 0;
            if (rows != null)
                foreach (var row in rows) if (row.HasTiers) tierHeight += TierHeight;
            bool twoLines = page == 1 || (rows != null ? rows.Any(r => !string.IsNullOrEmpty(r.Details))
                : committed.Any(r => !string.IsNullOrEmpty(r.Details)));
            float height = Mathf.Max(twoLines ? 64 : 46, (viewport.height - tierHeight) / Mathf.Max(1, length));
            if (plan != null) height = Mathf.Min(height, 84);
            float total = length * height + tierHeight;
            float width = viewport.width - (total > viewport.height ? 18 : 0);
            Widgets.BeginScrollView(viewport, ref scroll, new Rect(0, 0, width, total));
            try
            {
                float y = 0;
                for (int i = 0; i < length; i++)
                {
                    float h = height + (rows?[i].HasTiers == true ? TierHeight : 0);
                    Rect line = new(0, y, width, h - 2);
                    if (rows != null) DrawRow(line, rows[i]);
                    else DrawCommitted(line, committed[i].Item, committed[i].Details);
                    y += h;
                }
            }
            finally { Widgets.EndScrollView(); }
        }

        private static string IdeologySource(SSCConversionPreview item) =>
            ConversionWorker_Ideology.DisplayName(ConversionWorker_Ideology.Resolve(item.SourceIdeoId)) +
            " (" + item.Before.ToStringPercent() + ")";

        private static string ProjectDetails(SSCConversionPreview item, Pawn pawn)
        {
            if (item.Measure == SSCConversionMeasure.BeautyTrait)
                return item.Selection.TargetTrait is { } key && item.RemovedTraits != null
                    ? "SSC_Beauty_Summary".Translate(SSCBeautyTraitLabel.Summary(pawn, key, item.RemovedTraits),
                        item.RemovedTraits.Count)
                    : "SSC_Beauty_Unavailable".Translate();
            if (item.Measure == SSCConversionMeasure.Ideology)
                return IdeologySource(item) +
                    " → " + ConversionWorker_Ideology.DisplayName(ConversionWorker_Ideology.Resolve(item.Selection.TargetIdeoId)) +
                    " (" + item.After.ToStringPercent() + ")";
            if (item.Measure != SSCConversionMeasure.Specialization) return SSCConversionBodyWorker.Details(item);
            if (item.Specialization == SexSlaveSpecializationType.None) return null;
            return ITab_SexSlaveTraining.GetSpecializationName(item.Specialization) + "  " +
                SSCConversionUtility.FormatValue(item.Measure, item.Before) + " → " +
                SSCConversionUtility.FormatValue(item.Measure, item.After);
        }

        // 付费后只列原项目和各自的报价。显示保存的档号，左表用原始前后值，避免读档后重算。
        private void DrawCommitted(Rect rect, SSCConversionPreview item, string details)
        {
            Widgets.DrawBoxSolid(rect, SettingsPanelColor);
            string name = item.Selection.Project == null ? "SSC_Pod_Missing".Translate() : item.Selection.Project.LabelCap;
            if (item.Selection.Tier > 0) name += "  " + TierLabel(item.Selection.Tier);
            bool trait = item.Measure == SSCConversionMeasure.BeautyTrait;
            DrawName(new Rect(14, rect.y, rect.width - (trait ? 242 : 140), rect.height), name, PrimaryText, details);
            if (trait && PanelButton(new Rect(rect.xMax - 220, rect.center.y - 18, 96, 36),
                "SSC_Beauty_View".Translate(), true))
                OpenTraits(null, item);
            Label(new Rect(rect.xMax - 116, rect.y, 104, rect.height), item.PnaCost + " PNA", Gold, TextAnchor.MiddleRight);
        }

        private static void DrawName(Rect rect, string name, Color color, string details)
        {
            if (details.NullOrEmpty())
            {
                Label(rect, name, color);
                return;
            }
            Label(new Rect(rect.x, rect.y, rect.width, rect.height - 26), name, color, TextAnchor.LowerLeft);
            var font = Text.Font;
            Text.Font = GameFont.Small;
            Label(new Rect(rect.x, rect.yMax - 26, rect.width, 24), details, BodyInk, TextAnchor.UpperLeft);
            Text.Font = font;
        }

        private static string TierLabel(int level) =>
            level switch { 1 => "I", 2 => "II", 3 => "III", 4 => "IV", _ => level.ToString() };

        // 菜单只列开窗时已预览的目标。即使只有一个，也要明确点选才计费。
        private void OpenIdeologyMenu(ProjectRow row)
        {
            var entries = new List<FloatMenuOption>();
            FloatMenu menu = null;
            foreach (var option in row.Options)
            {
                var target = ConversionWorker_Ideology.Resolve(option.Selection.TargetIdeoId);
                if (target == null) continue;
                entries.Add(new FloatMenuOption(ConversionWorker_Ideology.DisplayName(target), () =>
                {
                    if (menu != ideologyMenu || !Find.WindowStack.IsOpen(menu) || !Find.WindowStack.IsOpen(this) ||
                        Find.CurrentMap != originalMap || Scribe.mode != LoadSaveMode.Inactive ||
                        ConversionWorker_Ideology.Resolve(option.Selection.TargetIdeoId) != target) return;
                    draft.ChooseIdeology(option.Selection);
                    if (draft.TargetIdeoId(row.Def) == option.Selection.TargetIdeoId)
                        row.Details = ProjectDetails(option.Preview, pawn);
                }, target.Icon, target.Color));
            }
            if (entries.Count == 0) return;
            ideologyMenu = menu = new FloatMenu(entries);
            Find.WindowStack.Add(menu);
        }

        private void OpenTraits(ProjectRow row, SSCConversionPreview? paid = null)
        {
            bool Current() => Scribe.mode == LoadSaveMode.Inactive && Find.WindowStack.IsOpen(this) &&
                Find.CurrentMap == originalMap && pod.Map == originalMap &&
                (plan == null ? draft.CanChooseTrait : pod.HoldsPlan(plan, pawn) && plan.Running && Quote.Subject.IsOwner(pawn));
            if (!Current()) return;
            bool Choose(SSCConversionPreview shown)
            {
                if (!Current() || row == null || !draft.ChooseTrait(shown)) return false;
                row.Details = ProjectDetails(shown, pawn);
                return true;
            }
            Find.WindowStack.Add(new Dialog_SSCBeautyTraitSelection(pawn, row?.Def, paid ?? draft?.ConfirmedTrait,
                Current, paid.HasValue ? null : Choose));
        }

        // 16 × 16 勾选框。用相互重叠的小方块连成勾，避免两段旋转细线在折角处断开。
        internal static void DrawSelectionTick(Rect box)
        {
            float x = Mathf.Round(box.x) + 2;
            float y = Mathf.Round(box.y) + 10;
            for (int i = -4; i <= 6; i++)
                Widgets.DrawBoxSolid(new Rect(x + 4 + i, y - Mathf.Abs(i), 2, 2), WindowColor);
        }

        private void DrawRow(Rect rect, ProjectRow row)
        {
            int? selected = draft.Tier(row.Def);
            bool enabled = row.ChooseTrait ? row.TraitReason == null : row.DefaultTier.HasValue;
            Widgets.DrawBoxSolid(rect, selected.HasValue ? Highlight : enabled ? SettingsPanelColor : ControlColor);
            if (selected.HasValue) Widgets.DrawBoxSolid(new Rect(rect.x, rect.y, 3, rect.height), Accent);
            Rect toggle = new(rect.x, rect.y, rect.width, rect.height - (row.HasTiers ? TierHeight : 0));
            // 空框可选，勾表示已选，横杠表示不可用。用同一套几何标记避免把未选误读成错误。
            Rect mark = new(rect.x + 15, Mathf.Floor(toggle.center.y) - 8, 16, 16);
            Widgets.DrawBoxSolidWithOutline(mark, selected.HasValue ? Accent : WindowColor,
                selected.HasValue ? Accent : enabled ? SecondaryText : DividerColor, 1);
            if (selected.HasValue) DrawSelectionTick(mark);
            else if (!enabled) Widgets.DrawBoxSolid(new Rect(mark.x + 4, mark.y + 7, 8, 2), DisabledText);
            float nameWidth = rect.width - 166;
            if (row.ChooseCulture || row.ChooseTrait && enabled)
            {
                float menuWidth = Mathf.Min(130f, nameWidth * .43f);
                Rect choose = new(rect.xMax - 122 - menuWidth, toggle.center.y - 18, menuWidth, 36);
                nameWidth -= menuWidth + 6;
                toggle.xMax = choose.x;
                string action = row.ChooseTrait ? (selected.HasValue ? "SSC_Beauty_Change" : "SSC_Beauty_Choose")
                    : (selected.HasValue ? "SSC_Pod_ChangeIdeology" : "SSC_Pod_ChooseIdeology");
                if (PanelButton(choose, action.Translate(), true))
                {
                    if (row.ChooseTrait) OpenTraits(row);
                    else OpenIdeologyMenu(row);
                }
                TooltipHandler.TipRegion(choose, row.Def.description);
            }
            DrawName(new Rect(43, rect.y, nameWidth, toggle.height), row.Def.LabelCap,
                enabled ? PrimaryText : MutedInk, row.Details);
            string cost = !enabled && row.Def.Worker?.UsesUnitPrice == true
                ? "—" : row.DisplayCost(selected) + " PNA";
            Label(new Rect(rect.xMax - 116, rect.y, 104, toggle.height), cost,
                selected.HasValue ? Gold : enabled ? BodyInk : MutedInk, TextAnchor.MiddleRight);
            if (enabled)
            {
                Widgets.DrawHighlightIfMouseover(toggle);
                if (Widgets.ButtonInvisible(toggle))
                {
                    if (row.ChooseTrait && !selected.HasValue) OpenTraits(row);
                    else if (row.ChooseCulture && !selected.HasValue) OpenIdeologyMenu(row);
                    else
                    {
                        draft.Change(row.Def, selected.HasValue ? null : row.DefaultTier);
                        if (row.ChooseCulture) row.ClearCulture();
                        if (row.ChooseTrait) row.Details = null;
                    }
                }
            }
            else TooltipHandler.TipRegion(toggle, (row.TraitReason ?? row.Options[0].ReasonKey).Translate());

            // 整行按钮只占上半行，档位有独立的点击区域，避免一次点击先撤选又选中。
            if (!row.HasTiers) return;
            float width = (rect.width - 50) / row.Options.Length;
            foreach (var option in row.Options)
            {
                int level = option.Selection.Tier;
                Rect button = new(43 + (level - 1) * width, rect.yMax - 50, width - 6, 40);
                // 正常宽度同时显示档号和增量。窄窗口优先保证增量可读。
                string amount = "+" + row.Def.tiers[level - 1].amount.ToStringPercent();
                string label = TierLabel(level) + "  " + amount;
                if (Text.CalcSize(label).x > button.width - 2 * ButtonPadding) label = amount;
                if (PanelButton(button, label, option.ReasonKey == null, selected == level))
                    draft.Change(row.Def, level);
                TooltipHandler.TipRegion(button, option.ReasonKey == null
                    ? option.Preview.PnaCost + " PNA" : option.ReasonKey.Translate().ToString());
            }
        }

        // 只替换本窗口的按钮外观。禁用时不注册点击区域，仍由外层显示档位或启动受限的原因。
        internal static bool PanelButton(Rect rect, string text, bool enabled, bool selected = false)
        {
            bool active = enabled && GUI.enabled;
            bool hover = active && Mouse.IsOver(rect);
            Color fill = selected ? ActiveButton : hover ? SelectedColor : active ? HeaderColor : ControlColor;
            Color edge = selected ? Accent : hover ? ProgressNext : DividerColor;
            Widgets.DrawBoxSolidWithOutline(rect, fill, edge, selected ? 2 : 1);
            Label(new Rect(rect.x + ButtonPadding, rect.y, rect.width - 2 * ButtonPadding, rect.height),
                text, active ? PrimaryText : MutedInk, TextAnchor.MiddleCenter);
            return active && Widgets.ButtonInvisible(rect);
        }

        private void DrawFooter(Rect rect)
        {
            Widgets.DrawBoxSolid(rect, ControlColor);
            var quote = Quote;
            float button = Mathf.Min(172, rect.width * .2f);
            Rect start = new(rect.xMax - button - 10, rect.y + 8, button, 40);
            Rect cancel = new(start.x - button - 8, start.y, button, 40);
            if (plan != null)
            {
                float span = cancel.x - 28;
                Label(new Rect(14, rect.y, span, 40), Building_SSCConversionPod.ProgressText(plan), PrimaryText);
                Widgets.DrawBoxSolid(new Rect(14, rect.y + 42, span, 5), ProgressTrack);
                Widgets.DrawBoxSolid(new Rect(14, rect.y + 42, span * plan.Progress, 5), Accent);
                if (PanelButton(cancel, "Close".Translate(), true)) Close();
                if (PanelButton(start, "SSC_Pod_Abort".Translate(), true)) pod.ConfirmAbort(plan);
                return;
            }
            string cost = "SSC_Pod_Cost".Translate(quote?.PnaCost.ToString() ?? "—");
            float width = Mathf.Min(Text.CalcSize(cost).x + 4, (cancel.x - 54) * .5f);
            Label(new Rect(14, rect.y, width, rect.height), cost,
                quote == null ? BodyInk : quote.PnaCost > stock ? Accent : Gold);
            Widgets.DrawBoxSolid(new Rect(width + 30, rect.center.y - 9, 1, 18), DividerColor);
            Label(new Rect(width + 46, rect.y, cancel.x - width - 54, rect.height),
                "SSC_Pod_Work".Translate(quote == null ? "—" : Hours(quote.WorkTicks)),
                quote == null ? BodyInk : PrimaryText);
            if (PanelButton(cancel, "Cancel".Translate(), true)) Close();

            // 按钮上的库存、供电用于提示。真正扣料前由原舱再次核对完整方案。
            string reason = draft.ReasonKey ?? (!powered ? "SSC_Pod_NoPower" :
                quote.PnaCost > pod.PnaCapacity ? "SSC_Pod_OverCapacity" :
                stock < quote.PnaCost ? "SSC_Pod_NotEnough" : null);
            if (PanelButton(start, "SSC_Pod_Start".Translate(), reason == null))
            {
                string error = pod.TryStartConversion(pawn, draft);
                if (error != null)
                    Messages.Message(error.Translate(), pod, MessageTypeDefOf.RejectInput, historical: false);
                Close();
            }
            if (reason != null) TooltipHandler.TipRegion(start, reason.Translate());
        }
    }
}
