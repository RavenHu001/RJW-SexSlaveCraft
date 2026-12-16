using RimWorld;
using UnityEngine;
using Verse;

namespace SexSlaveCraft
{
    /// <summary>打开时固定管理对象，按下时再固定具体选项。窗口内不保存独立的开关副本。</summary>
    internal sealed class Dialog_SSCCrystalCollar : Window
    {
        private readonly Pawn wearer;
        private readonly SSCAbilityToggleContext opened;
        private SSCAbilityToggleView pressed;

        // 标题、三行开关及底部原版关闭按钮。
        public override Vector2 InitialSize => new Vector2(380f, 248f);

        private Dialog_SSCCrystalCollar(Pawn pawn, SSCAbilityToggleContext context)
        {
            wearer = pawn;
            opened = context;
            // 游戏继续运行，穿脱与控制权可能在两次绘制之间变化。保留玩家原有的暂停或倍速选择。
            forcePause = false;
            optionalTitle = "SSC_Collar_Control".Translate();
            doCloseX = doCloseButton = true;
            closeOnClickedOutside = true;
            absorbInputAroundWindow = true;
        }

        // 三个开关都属于同一件项圈。用主动催眠定义核对打开时的佩戴凭据，
        // 关闭主动催眠或角色免疫催眠不会妨碍玩家调整其他开关。
        private static bool Current(Pawn pawn, SSCAbilityToggleContext context) =>
            SSCAbilityToggleUtility.IsCurrent(pawn, CompSSCCrystalCollar.Hypnosis, context) &&
            SSCCrystalCollarToggleBackend.CanControl(pawn);

        internal static void Open(Pawn pawn, SSCAbilityToggleContext context)
        {
            if (Current(pawn, context)) Find.WindowStack.Add(new Dialog_SSCCrystalCollar(pawn, context));
        }

        public override void DoWindowContents(Rect inRect)
        {
            if (!Current(wearer, opened))
            {
                Close();
                return;
            }

            // 在行外松开可能没有触发复选框。新的一次按下不能沿用上次未提交的请求。
            if (Event.current.type == EventType.mouseDown && Event.current.button == 0)
                pressed = null;
            float y = 4f;
            foreach (var definition in SSCAbilityToggleUtility.Definitions)
            {
                if (definition.Group != SSCAbilityToggleGroup.Collar) continue;
                var state = SSCAbilityToggleUtility.GetView(wearer, definition.Id);
                if (!state.Visible) continue;
                DrawRow(new Rect(0f, y, inRect.width, 32f), definition, state);
                y += 40f;
            }
        }

        private void DrawRow(Rect rect, SSCAbilityToggleDefinition definition, SSCAbilityToggleView state)
        {
            string tip = definition.TipKey.Translate();
            // 关闭维持通常仍会减半衰减，免疫时连这项被动效果也没有。
            bool immune = SSCIdentityUtility.IsMaster(wearer);
            if (immune) tip += "\n\n" + "SSC_Collar_MasterInactive".Translate();
            else if (state.Enabled && !state.Active) tip += "\n\n" + state.InactiveReason;
            bool editable = GUI.enabled && state.CanChange;
            var input = Event.current;
            if (editable && input.type == EventType.mouseDown && input.button == 0 && Mouse.IsOver(rect))
                pressed = state;

            string label = definition.LabelKey.Translate();
            if (immune) label += " (" + "SSC_Collar_HypnosisImmune".Translate() + ")";
            bool next = SSCUIWidgets.Checkbox(rect, label, state.Enabled, editable, tip);
            if (next == state.Enabled) return;
            // 复选框可能在松开时才改变。若此时已换行、原值发生变化或佩戴凭据失效，
            // 直接丢弃这次点击。提交时仍由框架和后端复查人格、控制权及原项圈。
            var press = pressed;
            pressed = null;
            if (press == null || press.Context.Definition != definition || press.Enabled != state.Enabled ||
                !Current(wearer, opened)) return;
            if (!SSCAbilityToggleUtility.TrySet(wearer, definition.Id, next, press.Context, out string reason))
                Messages.Message(reason, wearer, MessageTypeDefOf.RejectInput, false);
        }
    }
}
