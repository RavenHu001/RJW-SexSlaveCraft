// AI 辅助生成
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace SexSlaveCraft
{
    /// <summary>
    /// 地图和双名册共用一对菱形。空心表示改造中，实心表示完全共生。
    /// 只在绘制时根据严重度选形状与颜色，保留原始姓名、排序和控制资格。
    /// </summary>
    internal static class DesireBeastMark
    {
        // 原版启动时在主线程构建贴图。安装 Harmony 补丁和查询位置时均不触碰图形资源。
        [StaticConstructorOnStartup]
        private static class Symbols
        {
            internal static readonly Texture2D Hollow = Diamond(false);
            internal static readonly Texture2D Solid = Diamond(true);
        }

        internal static Color Tint(float severity, float alpha) => severity >= 1f
            ? new Color(1f, .24f, .67f, alpha)
            : new Color(.76f, .67f, 1f, alpha);

        // 用两张小遮罩表示 ◇ 和 ◆，不依赖当前语言的微型字体能否显示这两个字符。
        // 深色内外描边维持亮背景下的对比度。地图与名册共用同一组纹理。
        private static Texture2D Diamond(bool filled)
        {
            const int side = 32;
            var pixels = new Color32[side * side];
            for (int y = 0; y < side; y++)
            for (int x = 0; x < side; x++)
            {
                float d = Math.Abs(x - 15.5f) + Math.Abs(y - 15.5f);
                if (d > 16 || (!filled && d < 5)) continue;
                byte ink = d > 13 || (!filled && d < 8) ? (byte)18 : (byte)255;
                pixels[y * side + x] = new Color32(ink, ink, ink, d == 16 ? (byte)128 : (byte)255);
            }
            var result = new Texture2D(side, side, TextureFormat.RGBA32, true)
            {
                name = filled ? "SSC_DesireBeast_Full" : "SSC_DesireBeast_Growing",
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
            result.SetPixels32(pixels);
            result.Apply(true, true);
            return result;
        }

        internal static void Draw(Rect area, Hediff_DesireBeast mark)
        {
            var symbol = mark.Severity >= 1f ? Symbols.Solid : Symbols.Hollow;
            Color previous = GUI.color;
            try
            {
                GUI.color = Tint(mark.Severity, previous.a);
                GUI.DrawTexture(area, symbol);
            }
            finally { GUI.color = previous; }
        }

        // 只替换目标方法中唯一且参数完全匹配的调用。版本或其他补丁改变布局时保留原始指令。
        // 参数从调用栈直接沿用，不依赖 Rect、标签和宽度在 IL 中的局部变量编号。
        internal static IEnumerable<CodeInstruction> Redirect(IEnumerable<CodeInstruction> input,
            MethodInfo original, MethodInfo replacement, bool table)
        {
            var code = new List<CodeInstruction>(input);
            int index = original == null ? -1 : code.FindIndex(i => i.Calls(original));
            if (index < 0 || replacement == null || code.FindLastIndex(i => i.Calls(original)) != index)
            {
                Log.Warning("[SSC] Desire beast mark skipped for " + (table ? "animal tables" : "map labels") +
                    ". Expected a single compatible overlay call.");
                return code;
            }
            var call = code[index];
            call.operand = replacement;
            if (table)
            {
                // DoCell(Rect, Pawn, PawnTable) 的最后两个参数提供动物和表格。跳转也要先压入参数。
                code.Insert(index, new CodeInstruction(OpCodes.Ldarg_2).MoveLabelsFrom(call).MoveBlocksFrom(call));
                code.Insert(index + 1, new CodeInstruction(OpCodes.Ldarg_3));
            }
            return code;
        }
    }

    /// <summary>
    /// 在原版检查动物名字的调用点顺便绘制印记。此时原版已处理离图、迷雾和飞船过场，
    /// 但尚未按 Name 或 Numerical 跳过未命名动物。原方法的布尔结果原样返回，绝不补画姓名。
    /// </summary>
    [HarmonyPatch(typeof(PawnUIOverlay), nameof(PawnUIOverlay.DrawPawnGUIOverlay))]
    internal static class DesireBeastMapMark
    {
        // 使用原版实测宽度，包含短名称保底与非整数 UI 缩放补偿。只在安装补丁时解析一次。
        private delegate float LabelWidth(Pawn pawn, float width, Dictionary<string, string> cache, GameFont font);
        private static LabelWidth measure;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var width = AccessTools.Method(typeof(GenMapUI), "GetPawnLabelNameWidth",
                new[] { typeof(Pawn), typeof(float), typeof(Dictionary<string, string>), typeof(GameFont) });
            if (width?.IsStatic == true && width.ReturnType == typeof(float))
                measure = width.CreateDelegate<LabelWidth>();
            return DesireBeastMark.Redirect(instructions,
                AccessTools.Method(typeof(AnimalNameDisplayModeExtension), nameof(AnimalNameDisplayModeExtension.ShouldDisplayAnimalName),
                    new[] { typeof(AnimalNameDisplayMode), typeof(Pawn) }),
                AccessTools.Method(typeof(DesireBeastMapMark), nameof(DrawMarkAndCheckName)), false);
        }

        internal static Hediff_DesireBeast MarkFor(AnimalNameDisplayMode mode, Pawn pawn)
        {
            if (mode == AnimalNameDisplayMode.None) return null;
            var mark = DesireBeastControlUtility.FindOn(pawn);
            // 原版对变异体的隐藏检查在名字过滤之后，这里也要保留。
            return mark != null && pawn.IsMutant && pawn.mutant.Def.hideLabel ? null : mark;
        }

        // row 为原版名称栏上沿中点。按行高对齐，保留姓名、血条和征召下划线原有位置。
        // 无姓名时单独居中，不占用虚构的文字宽度，也不随镜头缩放移到动物身上。
        internal static Rect Placement(Vector2 row, float nameWidth, bool largeText)
        {
            float height = largeText ? 16f : 12f;
            float padding = largeText ? 6f : 4f;
            float side = nameWidth > 0f ? height + 6f : height + 8f;
            float x = nameWidth > 0f ? row.x - nameWidth * .5f - padding - 2f - side : row.x - side * .5f;
            return new Rect(Mathf.Round(x), Mathf.Round(row.y + (height - side) * .5f), side, side);
        }

        private static bool DrawMarkAndCheckName(AnimalNameDisplayMode mode, Pawn pawn)
        {
            bool showName = mode.ShouldDisplayAnimalName(pawn);
            if (Event.current.type != EventType.Repaint || MarkFor(mode, pawn) is not { } mark) return showName;

            // 与 PawnUIOverlay 的地图姓名调用保持同一锚点和默认参数。名称被过滤时不读 LabelShortCap。
            var row = GenMapUI.LabelDrawPosFor(pawn, -0.6f);
            float width = 0f;
            if (showName)
            {
                // 其他版本若移除私有测宽方法，仍用原版小字体测量，避免把符号压在名字上。
                if (measure != null) width = measure(pawn, 9999f, null, GameFont.Tiny);
                else
                {
                    var font = Text.Font;
                    try
                    {
                        Text.Font = GameFont.Tiny;
                        width = Mathf.Max(20f, Text.CalcSize(pawn.LabelShortCap).x);
                    }
                    finally { Text.Font = font; }
                }
            }
            DesireBeastMark.Draw(Placement(row, width, Prefs.DisableTinyText), mark);
            return showName;
        }
    }

    /// <summary>动物与野生动物共用 LabelWithIcon。仅在头像之后的文字区域留出印记宽度。</summary>
    [HarmonyPatch(typeof(PawnColumnWorker_Label), nameof(PawnColumnWorker_Label.DoCell))]
    internal static class DesireBeastTableMark
    {
        private static readonly Dictionary<string, string> truncated = new();
        private static float cachedWidth;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) =>
            DesireBeastMark.Redirect(instructions, AccessTools.Method(typeof(Widgets), nameof(Widgets.Label),
                new[] { typeof(Rect), typeof(TaggedString) }),
                AccessTools.Method(typeof(DesireBeastTableMark), nameof(DrawLabel)), true);

        internal static Hediff_DesireBeast MarkFor(Pawn pawn, PawnTable table)
            => table is PawnTable_Animals or PawnTable_Wildlife ? DesireBeastControlUtility.FindOn(pawn) : null;

        internal static Rect ReserveIcon(ref Rect text)
        {
            float side = Mathf.Min(16f, Mathf.Min(text.height - 2f, text.width * .4f));
            var icon = new Rect(text.x, text.center.y - side * .5f, side, side);
            text.xMin += side + 2f;
            return icon;
        }

        private static void DrawLabel(Rect rect, TaggedString label, Pawn pawn, PawnTable table)
        {
            var mark = MarkFor(pawn, table);
            if (mark != null && rect.width >= 12f && rect.height >= 8f)
            {
                Rect icon = ReserveIcon(ref rect);
                if (Event.current.type == EventType.Repaint) DesireBeastMark.Draw(icon, mark);
                // 此时原版已完成普通宽度的截断。只给欲兽做剩余宽度的二次截断，交错显示时
                // 不会反复清空原版静态缓存。限制缓存规模，换档、改名或载入其他存档也不持有 Pawn。
                if (Text.CalcSize(label).x > rect.width)
                {
                    if (cachedWidth != rect.width || truncated.Count >= 256)
                    {
                        truncated.Clear();
                        cachedWidth = rect.width;
                    }
                    label = ((string)label).Truncate(rect.width, truncated);
                }
            }
            // 原版依然使用整行矩形处理头像选中、点击跳转、悬停提示和生命值条。
            Widgets.Label(rect, label);
        }
    }
}
