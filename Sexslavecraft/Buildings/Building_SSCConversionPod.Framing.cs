// AI 辅助生成
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace SexSlaveCraft
{
    public sealed partial class Building_SSCConversionPod
    {
        // 原版成年人的头和身体默认都是 1.5 格的平面，包含贴图留白。这个值只用于
        // 判断大体型，不将每种体型的可见轮廓强行拉到相同宽度或高度。
        private const float AdultMeshSize = 1.5f;
        private const float MaxRelativeSize = 1.1f;
        private const float HeadWeight = .5f;

        // ParallelPreDraw 将网格与最终矩阵写入同一批请求，Draw 完成后列表还在。
        // 只缓存字段信息，绝不跨取图保留列表、节点或模组网格。
        private static readonly FieldInfo DrawRequests = AccessTools.Field(typeof(PawnRenderTree), "drawRequests");

        /// <summary>
        /// 在 RenderPawn 返回后、下一次绘制复用渲染树前，算出人物平面相对舱体的变换。
        /// 取图相机和节点中心都用离屏场景的格坐标，返回值使用以舱体中心为原点的单位平面。
        /// 取不到可靠的身体请求或相机参数时返回 false，由调用方用同一张图的轮廓回退。
        /// </summary>
        internal static bool TryFitBody(PawnRenderTree tree, Vector3 cameraPosition, float zoom, out Matrix4x4 transform)
        {
            transform = default;
            if (!float.IsFinite(zoom) || zoom <= 0f) return false;
            try
            {
                if (DrawRequests?.GetValue(tree) is not List<PawnGraphicDrawRequest> requests ||
                    !tree.TryGetNodeByTag(PawnRenderNodeTagDefOf.Body, out var body) || body == null) return false;

                // 只认 Body 和 Head 节点本身。子节点中的 SA 部位、发型、尾巴与翅膀
                // 都随同一张图绘制，但不会改变身体中轴、悬浮高度或体型上限。
                if (!TryMeasureNode(requests, body, out var center, out float size)) return false;
                float headZ;
                if (tree.TryGetNodeByTag(PawnRenderNodeTagDefOf.Head, out var head) && head != null &&
                    TryMeasureNode(requests, head, out var headCenter, out float headSize))
                {
                    headZ = headCenter.z;
                    size = Math.Max(size, headSize);
                }
                else
                {
                    // FA 等模组可能只提交五官子节点。沿用角色本身的正面头部偏移，
                    // 不让眉眼或耳朵中恰好先绘制的那一层承担整个头部的定位。
                    if (tree.pawn?.story?.bodyType == null) return false;
                    headZ = center.z + tree.pawn.Drawer.renderer.BaseHeadOffsetAt(Rot4.South).z;
                }

                // display 决定每格在舱内的显示比例。只有头身最长边超过 1.65 格时才
                // 等比缩小整张图。保留小体型原有的比例，不能用头身间距反推角色大小。
                float display = DisplayZoom * Math.Min(1f, AdultMeshSize * MaxRelativeSize / size);
                // 正交相机朝下，整张纹理覆盖 2 / zoom 格。节点相对相机的位移投影到
                // 单位平面后要乘 zoom / 2，再乘 scale，结果为原位移乘 display / 2。
                // 因而 HAR 的 borderScale 只改变取景，下面的平移量无需再乘 scale。
                float scale = display / zoom;
                // 横向只对齐身体中轴，避免种族头部侧偏带动全身。纵向取头身中心的中点。
                // 最终矩阵已包含成长阶段的 bodyDrawOffset。画布向下与场景 z 轴相反，
                // 从 (128, 128) 下移 4 像素到 (128, 132)，这个偏移与人物缩放无关。
                float anchorZ = center.z + (headZ - center.z) * HeadWeight;
                float dx = (cameraPosition.x - center.x) * display * .5f;
                float dz = (cameraPosition.z - anchorZ) * display * .5f - CenterBelowCanvas / CanvasSize;
                if (!float.IsFinite(scale) || scale <= 0f || !float.IsFinite(dx) || !float.IsFinite(dz)) return false;

                // 变换作用于 plane10，外侧 ChamberMatrix 仍负责建筑朝向、斜率与绘制层级。
                transform = Matrix4x4.Translate(new Vector3(dx, ChamberLayerStep, dz));
                transform.m00 = transform.m22 = scale;
                return true;
            }
            catch (Exception ex)
            {
                // 缺失或异常的第三方网格只影响本次定位，已生成的贴图仍能走像素回退。
                Log.WarningOnce($"[SSC] Pod body measurement failed, using image bounds: {ex}", 0x5343504d);
                return false;
            }
        }

        /// <summary>
        /// 取目标节点第一份有效网格。一个节点可能有多层材质，合并所有层会把额外装饰
        /// 也计入尺寸。用局部边界中心计算锚点，可兼容顶点相对原点整体偏移的网格。
        /// </summary>
        private static bool TryMeasureNode(List<PawnGraphicDrawRequest> requests, PawnRenderNode node,
            out Vector3 center, out float size)
        {
            foreach (var request in requests)
            {
                if (!ReferenceEquals(request.node, node) || request.mesh == null) continue;
                Bounds bounds = request.mesh.bounds;
                Matrix4x4 matrix = request.preDrawnComputedMatrix;
                // HAR 的 customDrawSize 已计入 mesh，祖先和节点的缩放已计入 matrix。
                // 量两条局部轴在画面上的长度，避开世界 y 方向的绘制层偏移。
                float width = bounds.size.x * MathF.Sqrt(matrix.m00 * matrix.m00 + matrix.m20 * matrix.m20);
                float height = bounds.size.z * MathF.Sqrt(matrix.m02 * matrix.m02 + matrix.m22 * matrix.m22);
                if (!(width > 0f && height > 0f) || !float.IsFinite(width) || !float.IsFinite(height)) continue;
                center = matrix.MultiplyPoint3x4(bounds.center);
                if (!float.IsFinite(center.x) || !float.IsFinite(center.z)) continue;
                size = Math.Max(width, height);
                return true;
            }
            center = default;
            size = 0f;
            return false;
        }
    }
}
