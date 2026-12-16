// AI 辅助生成
using RimWorld;
using UnityEngine;
using Verse;
using DeviceEdit = SexSlaveCraft.Building_SSCConversionPod.DeviceEdit;
using static SexSlaveCraft.SSCTrainingWindowTheme;

namespace SexSlaveCraft
{
    /// <summary>
    /// 原版检查栏会在多座舱之间复用同一个页签。仅对当前单选舱预览，确认后才写入设置。
    /// </summary>
    public sealed class ITab_SSCConversionPodDevices : ITab
    {
        private const float ContentHeight = 420f;
        // 原版共享的 ITab 可以比地图活得更久，切页时也不保证收到关闭通知。
        // 草稿由正在预览的舱持有。舱清理缓存后，页签不应继续保活舱、地图和乘员。
        private System.WeakReference<DeviceEdit> preview;
        private Vector2 scroll;
        private string subject;
        private bool share;

        public ITab_SSCConversionPodDevices()
        {
            labelKey = "SSC_Pod_Devices";
            size = new Vector2(460f, ContentHeight + 24f);
        }

        public override bool IsVisible => SelThing is Building_SSCConversionPod { DevicesAvailable: true };

        // 单选、打开检查栏、切到本页是三个独立条件。单看页签类型会把另一座舱也算进来。
        internal static bool IsOpenFor(Building_SSCConversionPod pod) =>
            Find.MainTabsRoot.OpenTab == MainButtonDefOf.Inspect &&
            MainButtonDefOf.Inspect.TabWindow is MainTabWindow_Inspect pane &&
            pane.OpenTabType == typeof(ITab_SSCConversionPodDevices) &&
            ReferenceEquals(Find.Selector.SingleSelectedThing, pod);

        protected override void UpdateSize()
        {
            // 检查栏上方还要给页签按钮留出 30 像素。小屏幕改用页内滚动。
            size = new Vector2(Mathf.Min(460f, UI.screenWidth),
                Mathf.Clamp(PaneTopY - 36f, 120f, ContentHeight + 24f));
        }

        public override void OnOpen()
        {
            ClearEdit();
            // 只在玩家打开页签时暂停一次。允许调整期间继续游戏，关闭时也不改玩家选定的速度。
            Find.TickManager.Pause();
        }

        public override void Notify_ClearingAllMapsMemory() => ClearEdit();

        private void ClearEdit()
        {
            if (preview != null && preview.TryGetTarget(out var previous)) previous.End();
            preview = null;
            share = false;
            scroll = Vector2.zero;
            subject = null;
        }

        private DeviceEdit Bind(Building_SSCConversionPod pod)
        {
            ClearEdit();
            var edit = pod.BeginDeviceEdit();
            preview = new System.WeakReference<DeviceEdit>(edit);
            string body = edit.Owner.Body?.label;
            if (string.IsNullOrEmpty(body)) body = edit.Owner.Body?.defName;
            subject = edit.Pawn.LabelShortCap + "  ·  " + edit.Owner.Race.LabelCap +
                (string.IsNullOrEmpty(body) ? "" : "  /  " + body);
            return edit;
        }

        protected override void FillTab()
        {
            // 原版点右上角的叉会先 CloseTab 再调用最后一次 FillTab。
            if (SelThing is not Building_SSCConversionPod pod || !IsOpenFor(pod) || !pod.DevicesAvailable)
            {
                ClearEdit();
                return;
            }
            // 从一座舱直接选到另一座时，原版可以保留打开的页签而不再调用 OnOpen。
            // 换人、换舱或重建取图后，从新对象的已保存布局开始，重新清空共享勾选。
            if (preview == null || !preview.TryGetTarget(out var edit) || !edit.Current)
                edit = Bind(pod);
            var viewport = new Rect(12f, 12f, size.x - 24f, size.y - 24f);
            float width = viewport.width - (viewport.height < ContentHeight ? 18f : 0f);
            var content = new Rect(0, 0, width, ContentHeight);
            Widgets.BeginScrollView(viewport, ref scroll, content);
            try { DrawContents(content, edit); }
            finally { Widgets.EndScrollView(); }
        }

        private void DrawContents(Rect rect, DeviceEdit edit)
        {
            var font = Text.Font;
            var anchor = Text.Anchor;
            bool wrap = Text.WordWrap;
            try
            {
                Text.WordWrap = false;
                Text.Anchor = TextAnchor.MiddleLeft;
                Text.Font = GameFont.Small;
                using (new TextTint(SecondaryText))
                    Widgets.Label(new Rect(0, 0, rect.width - 28, 28), subject.Truncate(rect.width - 28));

                var visor = Section(new Rect(0, 34, rect.width, 126), "SSC_Pod_Visor",
                    new Color(.15f, 1f, 1f), edit.Draft.Visor);
                var cover = Section(new Rect(0, 170, rect.width, 126), "SSC_Pod_Cover",
                    new Color(1f, .84f, .15f), edit.Draft.Cover);
                edit.Draft = new PodDeviceLayout(visor, cover);

                if (edit.Owner.Body != null)
                {
                    var apply = new Rect(2, 306, rect.width - 4, 30);
                    Widgets.CheckboxLabeled(apply, "SSC_Pod_DeviceShare".Translate(), ref share);
                    TooltipHandler.TipRegion(apply, "SSC_Pod_DeviceShareTip".Translate());
                }
                using (new TextTint(SecondaryText))
                    Widgets.Label(new Rect(2, 338, rect.width - 4, 24),
                        (share ? "SSC_Pod_DeviceGroupHint" : "SSC_Pod_DeviceHint").Translate());

                float y = rect.height - 38, w = (rect.width - 18) / 4f;
                // 重置使用原始测量结果，沿用同类使用本存档的种族和体型修正。
                // 这两种操作都只改变预览，确认时才决定写入个人或同类。
                if (Widgets.ButtonText(new Rect(0, y, w, 38), "SSC_Pod_DeviceResetAll".Translate()))
                    edit.Draft = PodDeviceLayout.Auto;
                if (edit.Shared != PodDeviceLayout.Auto &&
                    Widgets.ButtonText(new Rect(w + 6, y, w, 38), "SSC_Pod_DeviceInherit".Translate()))
                    edit.Draft = edit.Shared;
                if (Widgets.ButtonText(new Rect(2 * (w + 6), y, w, 38), "Cancel".Translate()))
                {
                    ClearEdit();
                    CloseTab();
                }
                else if (Widgets.ButtonText(new Rect(3 * (w + 6), y, w, 38), "Accept".Translate()))
                {
                    edit.Save(share);
                    ClearEdit();
                    CloseTab();
                }
            }
            finally
            {
                Text.Font = font;
                Text.Anchor = anchor;
                Text.WordWrap = wrap;
            }
        }

        private static PodDeviceAdjustment Section(Rect rect, string label, Color color, PodDeviceAdjustment value)
        {
            Widgets.DrawBoxSolid(rect, PanelColor);
            Widgets.DrawBoxSolid(new Rect(rect.x, rect.y, rect.width, 38), HeaderColor);
            Widgets.DrawBoxSolid(new Rect(rect.x, rect.y, 4, 38), color);
            float x = rect.x + 12, y = rect.y;
            Widgets.Label(new Rect(x, y, rect.width - 220, 38), label.Translate());
            bool visible = !value.Hidden;
            Widgets.CheckboxLabeled(new Rect(rect.xMax - 204, y + 4, 100, 30),
                "SSC_Pod_DeviceShow".Translate(), ref visible);
            if (Widgets.ButtonText(new Rect(rect.xMax - 92, y + 4, 84, 30), "SSC_Pod_DeviceReset".Translate()))
                return PodDeviceAdjustment.Auto;

            // 两端各留一个微调按钮。滑块跨越的数值比轨道像素多时仍能逐像素校准。
            int scale = Slider(new Rect(x, y + 44, rect.width - 24, 34), "SSC_Pod_DeviceScale", value.Percent,
                PodDeviceAdjustment.MinPercent, PodDeviceAdjustment.MaxPercent, value.Percent + "%");
            int lift = Slider(new Rect(x, y + 84, rect.width - 24, 34), "SSC_Pod_DeviceHeight", value.Lift,
                -PodDeviceAdjustment.MaxLift, PodDeviceAdjustment.MaxLift, value.Lift.ToString("+0;-0;0") + " px");
            return new PodDeviceAdjustment(scale, lift, !visible);
        }

        private static int Slider(Rect rect, string label, int value, int min, int max, string display)
        {
            Widgets.Label(new Rect(rect.x, rect.y, 74, rect.height), label.Translate());
            float left = rect.x + 78, right = rect.xMax - 100;
            if (Widgets.ButtonText(new Rect(left, rect.y + 2, 30, 30), "−")) value = Mathf.Max(min, value - 1);
            value = (int)Widgets.HorizontalSlider(new Rect(left + 38, rect.y, right - left - 46, rect.height),
                value, min, max, middleAlignment: true, roundTo: 1f);
            if (Widgets.ButtonText(new Rect(right, rect.y + 2, 30, 30), "+")) value = Mathf.Min(max, value + 1);
            Text.Anchor = TextAnchor.MiddleRight;
            Widgets.Label(new Rect(rect.xMax - 70, rect.y, 70, rect.height), display);
            Text.Anchor = TextAnchor.MiddleLeft;
            return value;
        }
    }
}
