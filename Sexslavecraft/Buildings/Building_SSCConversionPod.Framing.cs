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

        // 在 256×256 舱体画布上以 (128, 132) 为中心，边界为 x=87..169、y=54..210。
        // 这些值按像素边界计，和人物离屏纹理分辨率无关。左右取玻璃窄处的内缘，
        // 所以宽发型在舱体中部会提前截断。上下伸入机壳，由高出人物 0.001 格的
        // 不透明部分遮住接缝。更换舱体时调这里的宽高，不要改取景倍率或体型上限。
        private const float ClipWidth = 82f;
        private const float ClipHeight = 156f;

        // 头身定位与像素回退的显示比例均按原先 1.94 格的正方形画布校准。
        // 舱体等比放大时只扩充舱内空间，人物仍保持原来的地图尺寸。
        internal static Matrix4x4 FitToChamber(Matrix4x4 fit, float canvasWidth)
        {
            const float referenceWidth = 1.94f;
            const float centerZ = -CenterBelowCanvas / CanvasSize;
            float ratio = referenceWidth / canvasWidth;
            // 以舱室中心为缩放原点。连同人物原点偏移一起缩放，保留头身中点，
            // 不改变绘制高度。裁切窗口仍使用整座建筑的新尺寸。
            fit.m00 *= ratio;
            fit.m22 *= ratio;
            fit.m03 *= ratio;
            fit.m23 = centerZ + (fit.m23 - centerZ) * ratio;
            return fit;
        }

        /// <summary>
        /// 将舱体的固定矩形反算到人物平面，与原图相交。两个定位分支都只使用正向缩放
        /// 和平移，因此可逐轴求逆。舱体的斜率、朝向与世界高度仍由外层矩阵统一处理。
        /// </summary>
        /// <param name="mesh">本舱独占的网格。仅在返回成功后才能和本次人物纹理一起绘制。</param>
        /// <param name="fit">从人物单位平面到舱体局部空间的变换，不含 ChamberMatrix。</param>
        internal static bool TryBuildOccupantQuad(Mesh mesh, Matrix4x4 fit)
        {
            // 画布 y 向下、局部 z 向上。只在这里换算一次中心偏移，不能把相机或
            // 人物的偏移再加到裁切框上，否则换人后舱壁也会跟着移动。
            const float halfWidth = ClipWidth / (2f * CanvasSize);
            const float halfHeight = ClipHeight / (2f * CanvasSize);
            const float centerZ = -CenterBelowCanvas / CanvasSize;
            if (!(fit.m00 > 0f && fit.m22 > 0f)) return false;

            // 由 x舱 = m00 × x人物 + m03 反推人物局部坐标，z 轴同理。
            // 原 plane10 在 x、z 两轴上都覆盖 [-0.5, 0.5]。小图只保留实际覆盖的部分，
            // 避免采样到纹理外的重复图案，或把一条边缘像素拉伸到整个空白区域。
            float left = Math.Max(-.5f, (-halfWidth - fit.m03) / fit.m00);
            float right = Math.Min(.5f, (halfWidth - fit.m03) / fit.m00);
            float bottom = Math.Max(-.5f, (centerZ - halfHeight - fit.m23) / fit.m22);
            float top = Math.Min(.5f, (centerZ + halfHeight - fit.m23) / fit.m22);
            // 相切、完全在框外或坐标为 NaN 时都没有可绘制面积，避免提交退化三角形。
            if (!(left < right && bottom < top)) return false;

            // 沿用原版平面的顶点顺序和 UV 对应关系。裁短顶点时同步裁短 UV，
            // 使保留区域内的每个像素仍落在裁切前的位置，不影响头身比例和居中。
            mesh.vertices = new[]
            {
                new Vector3(left, 0f, bottom), new Vector3(left, 0f, top),
                new Vector3(right, 0f, top), new Vector3(right, 0f, bottom)
            };
            mesh.uv = new[]
            {
                new Vector2(left + .5f, bottom + .5f), new Vector2(left + .5f, top + .5f),
                new Vector2(right + .5f, top + .5f), new Vector2(right + .5f, bottom + .5f)
            };
            mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return true;
        }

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

                // 先按完整单位平面定位。之后裁切只改变局部顶点和 UV，保留这份变换。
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
