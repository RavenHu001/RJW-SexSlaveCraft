// AI 辅助生成
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace SexSlaveCraft
{
    /// <summary>
    /// SA 在地图 RenderPawnAt 的 DrawDebug 补丁中同步衣物标记。离屏 RenderCache 不经过
    /// 那里，节点仍会读穿衣时的 cachedCanDraw 和已按衣物尺寸选好的贴图。
    /// 仅在成年角色的舱内取图期间替换节点引用，保留 SA 组件、装备和正常肖像的原始数据。
    /// </summary>
    internal sealed class SSCConversionPodSizedApparel : IDisposable
    {
        // SA 是可选依赖。以实际的身体节点类型定位同一程序集里的组件、设置和工具类。
        // 字段信息可以复用，角色、节点和贴图只能在本次取图作用域中持有。
        private static readonly Type NodeType = AccessTools.TypeByName("SizedApparel.SizedApparelRenderNode");
        private static readonly FieldInfo Part = NodeType?.GetField("part");
        private static readonly FieldInfo Comp = NodeType?.GetField("comp");
        private static readonly FieldInfo DrawBodyParts = NodeType?.Assembly.GetType("SizedApparel.SizedApparelSettings")
            ?.GetField("drawBodyParts");
        private static readonly FieldInfo DrawAge = Comp?.FieldType.GetField("isDrawAge");
        private static readonly FieldInfo CrotchVisible = Comp?.FieldType.GetField("canDrawPrivateCrotch");
        private static readonly FieldInfo Group = Part?.FieldType.GetField("bodyPartOf");

        private static readonly FieldInfo Visible = Part?.FieldType.GetField("cachedCanDraw");
        private static readonly FieldInfo Size = Part?.FieldType.GetField("currentSeverityInt");
        private static readonly MethodInfo UpdateGraphic = Part?.FieldType.GetMethod("UpdateGraphic",
            new[] { typeof(int), typeof(int) });
        private static readonly Type Utility = NodeType?.Assembly.GetType("SizedApparel.SizedApparelUtility");
        private static readonly FieldInfo Primary = AccessTools.Field(typeof(PawnRenderNode), "primaryGraphic");
        private static readonly Func<object, object> Copy = typeof(object)
            .GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic)
            .CreateDelegate<Func<object, object>>();

        // 1.7 的 EnsureInitialized 会原地清空并重填 graphics，还会重写 primaryGraphic。
        // 保存列表内容，恢复时保留列表本身的引用，其他模组也可能持有它。
        private readonly List<(PawnRenderNode node, object part, Graphic primary, Graphic[] graphics)> originals = new();

        // 还原临时节点后，分组仍与本次取图一致。只读分组，避免按已经恢复的衣物遮挡状态漏掉部位。
        internal static bool IsCoverSource(PawnRenderNode node) =>
            NodeType?.IsInstanceOfType(node) == true && Part?.GetValue(node) is object part
            && Group?.GetValue(part)?.ToString() is "Vagina" or "Penis";

        /// <summary>
        /// 由 CaptureOccupant 在成年资格和相机可用性检查之后调用。返回 null 时继续正常取图。
        /// 不在这里重建整棵树，转化舱用根节点的引用判断已缓存的人物图是否还能复用。
        /// </summary>
        internal static SSCConversionPodSizedApparel TryBegin(Pawn pawn)
        {
            if (NodeType == null || !pawn.RaceProps.Humanlike) return null;
            SSCConversionPodSizedApparel scope = null;
            try
            {
                // 替换前确认能完整还原节点。未安装或不匹配的 SA 不影响原版取图。
                if (Primary == null || Part == null || Comp == null || DrawAge == null || Group == null || Visible == null
                    || Size == null || UpdateGraphic == null || Utility == null
                    || DrawBodyParts?.GetValue(null) is not true) return null;

                // 首次取图可能早于普通头像。让原版先建好整棵树，再替换其中的 SA 身体节点。
                PawnRenderer renderer = pawn.Drawer.renderer;
                if (renderer.renderTree.rootNode == null) renderer.EnsureGraphicsInitialized();
                if (!renderer.renderTree.TryGetNodeByTag(PawnRenderNodeTagDefOf.Body, out var body)
                    || body.children == null) return null;

                scope = new SSCConversionPodSizedApparel();
                scope.Apply(pawn, body.children);
                return scope;
            }
            catch (Exception ex)
            {
                // 接口不匹配或某层选图失败也必须回滚已替换的层，不能污染下一次地图绘制。
                scope?.Dispose();
                Log.WarningOnce($"[SSC] Pod SizedApparel support unavailable, keeping original graphics: {ex}", 0x53435053);
                return null;
            }
        }

        private void Apply(Pawn pawn, PawnRenderNode[] children)
        {
            // 与转化舱的 RenderCache 一致，不含 Clothes。只调用 SA 的资格查询，
            // 不执行整套 Comp.Update，避免重扫装备、刷新骨架或改变地图的绘制缓存。
            const PawnRenderFlags flags = PawnRenderFlags.Cache | PawnRenderFlags.DrawNow;
            bool Query(string name, params object[] args) => (bool)Utility.GetMethod(name).Invoke(null, args);
            object privateComp = null;
            foreach (PawnRenderNode node in children)
            {
                // SA 把身体节点直接挂在 Body 下。服装变体有独立的节点类型，继续由
                // renderClothes 控制。缺失部位的尺寸为 -1，尺寸 0 仍然是有效资源索引。
                if (!NodeType.IsInstanceOfType(node)) continue;
                object comp = Comp.GetValue(node);
                object part = Part.GetValue(node);
                if (comp == null || part == null || DrawAge.GetValue(comp) is not true) continue;
                int size = (int)Size.GetValue(part);
                if (size < 0) continue;

                // SA 把乳头等附属层也归入 Breasts，必须与主体同步选图。
                string group = Group.GetValue(part).ToString();
                bool breast = group is "Breasts" or "Nipples";
                bool visible;
                if (breast)
                    visible = Query("CanDrawBreasts", pawn, flags, true, comp);
                else if (group == "Belly")
                    visible = Query("CanDrawBelly", pawn, flags, true);
                else if (group is "Anus" or "PubicHair")
                    visible = Query("CanDraw" + group, pawn, flags);
                else if (group is "Vagina" or "Penis" or "Balls")
                {
                    // 这几项依赖组件预先算好的下装遮挡。同一个角色的各层共用一次查询，
                    // 只改副本中的布尔值，仍由 SA 的各项开关和额外条件决定是否可见。
                    if (CrotchVisible == null) continue;
                    if (privateComp == null)
                    {
                        privateComp = Copy(comp);
                        CrotchVisible.SetValue(privateComp,
                            Query("CanDrawPrivateCrotch", pawn, flags, true, comp));
                    }
                    visible = Query(group == "Vagina" ? "CanDrawVagina" : "CanDrawPenis", pawn, flags, true, privateComp)
                        && (group != "Balls" || Query("CanDrawBalls", pawn, flags));
                }
                else continue;

                // 入舱刷新渲染树时，SA 的 GraphicSetClearFix 会把部位上限重置为 1000，
                // 此时缓存的贴图仍可能来自穿衣时的尺寸。离屏取图又不经过地图的 DrawDebug，
                // 所以生成舱内缓存时，可见的胸部及附属层一律按自身尺寸选图。
                bool refreshGraphic = breast && visible;
                if (!refreshGraphic && visible == (bool)Visible.GetValue(part)) continue;

                // 浅拷贝保留种族、姿态、变体和骨骼引用。UpdateGraphic 只在副本上换图，
                // 不改共享的骨骼、绘制偏移或组件的 breastSeverityCapped。
                object replacement = Copy(part);
                Visible.SetValue(replacement, visible);
                // SA 用 min(currentSeverityInt, cappedSeverityInt) 选择资源。传入自身尺寸作为
                // 两个参数，让 SA 重新解析常态和兴奋两套图，缺少精确尺寸时仍走它的资源回退。
                if (refreshGraphic)
                    UpdateGraphic.Invoke(replacement, new object[] { size, size });

                // 先登记再替换。后续图层抛错时，TryBegin 也能回滚此前处理过的节点。
                var graphics = refreshGraphic ? (node.Graphics as List<Graphic>)?.ToArray() : null;
                originals.Add((node, part, node.PrimaryGraphic, graphics));
                Part.SetValue(node, replacement);
                node.requestRecache = true;
            }
        }

        public void Dispose()
        {
            foreach (var (node, part, primary, graphics) in originals)
            {
                Part.SetValue(node, part);
                Primary.SetValue(node, primary);
                if (graphics != null && node.Graphics is List<Graphic> live)
                {
                    live.Clear();
                    live.AddRange(graphics);
                }
                // ParallelPreDraw 已消耗取图前的刷新请求。恢复引用后再请求一次，
                // 即使下次绘制标记相同，也必须重新收集穿衣状态下的部位和材质。
                node.requestRecache = true;
            }
            originals.Clear();
        }
    }
}
