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

        // 以舱体贴图像素为单位，从两侧内壁水平向舱内渐显。沿每侧采样四段，
        // 中间两列之间的顶点 alpha 恒为 1。调过渡宽度只改 EdgeFadePixels。
        private const float EdgeFadePixels = 10f;
        private const int FadeSteps = 4;
        private const int Columns = (FadeSteps + 1) * 2;

        // 按 ChamberGlass 的 256×256 画布从上往下采样，坐标指像素边界，Y 严格递增。
        // 左右分别贴近黑边内缘，保留原图的轻微不对称，不能沿人物中轴镜像另一侧。
        // 两端延伸到机壳下方，沿用机壳深度遮挡。每行宽度须容纳左右两条渐隐带。
        private static readonly (float Y, float Left, float Right)[] GlassRows =
        {
            (54,  89.5f,  167f),
            (67,  85.75f, 170.75f),
            (82,  82.25f, 174.25f),
            (98,  80f,    176.5f),
            (114, 79f,    177.75f),
            (130, 78.75f, 178f),
            (146, 79.5f,  177.25f),
            (162, 80.75f, 176f),
            (178, 83.25f, 173.5f),
            (194, 86.5f,  170f),
            (210, 90f,    166.5f)
        };

        // 头身定位与像素回退的显示比例均按原先 1.94 格的正方形画布校准。
        // 舱体等比放大时只扩充舱内空间，人物仍保持原来的地图尺寸。
        internal static Matrix4x4 FitToChamber(Matrix4x4 fit, float canvasWidth)
        {
            const float referenceWidth = 1.94f;
            float ratio = referenceWidth / canvasWidth;
            // 以人物锚点为缩放原点。连同人物原点偏移一起缩放，保留头身中点，
            // 不改变绘制高度。裁切窗口仍使用整座建筑的新尺寸。
            fit.m00 *= ratio;
            fit.m22 *= ratio;
            fit.m03 *= ratio;
            fit.m23 = OccupantAnchorZ + (fit.m23 - OccupantAnchorZ) * ratio;
            return fit;
        }

        /// <summary>
        /// 在舱体画布上求玻璃内缘与人物贴图的交集，再把交点还原到人物平面。
        /// 保持取图时的缩放与偏移，舱体朝向、斜率和绘制高度仍由原绘制矩阵负责。
        /// </summary>
        /// <param name="mesh">当前舱独占的缓存网格，仅在返回 true 时可用。</param>
        /// <param name="fit">补偿舱体尺寸后的人物局部变换，只含正向缩放和平移，不含 ChamberMatrix。</param>
        /// <returns>取景有效且贴图与舱室有面积重叠时返回 true。相切和空交集都不绘制。</returns>
        internal static bool TryBuildOccupantMesh(Mesh mesh, Matrix4x4 fit)
        {
            // 先将人物原图投影至固定的玻璃画布。相机和身体的偏移已包含在 fit 内，
            // 不再移动 GlassRows，否则更换不同取景的角色时舱壁也会跟着移动。
            float width = fit.m00 * CanvasSize;
            float height = fit.m22 * CanvasSize;
            float imageX = (.5f + fit.m03) * CanvasSize;
            float imageY = (.5f - fit.m23) * CanvasSize;
            if (!(width > 0f && height > 0f) || !float.IsFinite(width) || !float.IsFinite(height) ||
                !float.IsFinite(imageX) || !float.IsFinite(imageY)) return false;

            float imageLeft = imageX - width * .5f;
            float imageRight = imageX + width * .5f;
            float imageTop = imageY - height * .5f;
            float imageBottom = imageY + height * .5f;

            // 每条网格带单独与人物图求交，保留落在两条采样线之间的窄片。
            // 若只用外轮廓做三角扇，边缘顶点的零 alpha 会被插值到人物中央。
            int capacity = GlassRows.Length * Columns;
            var indices = new Dictionary<Vector2, int>(capacity);
            var triangles = new List<int>((GlassRows.Length - 1) * (Columns - 1) * 6);
            // 四边形依次裁四条直线，每次最多多一个顶点。
            Span<Vector2> cell = stackalloc Vector2[8];
            Span<Vector2> scratch = stackalloc Vector2[8];
            for (int row = 1; row < GlassRows.Length; row++)
            {
                var top = GlassRows[row - 1];
                var bottom = GlassRows[row];
                if (bottom.Y <= imageTop || top.Y >= imageBottom) continue;

                for (int column = 1; column < Columns; column++)
                {
                    cell[0] = GlassPoint(top, column - 1);
                    cell[1] = GlassPoint(top, column);
                    cell[2] = GlassPoint(bottom, column);
                    cell[3] = GlassPoint(bottom, column - 1);
                    // 左、右、上、下依次裁剪，交替使用两个缓冲区，避免覆盖尚未遍历的边。
                    int count = ClipEdge(cell[..4], scratch, horizontalAxis: true, edge: imageLeft, keepGreater: true);
                    count = ClipEdge(scratch[..count], cell, horizontalAxis: true, edge: imageRight, keepGreater: false);
                    count = ClipEdge(cell[..count], scratch, horizontalAxis: false, edge: imageTop, keepGreater: true);
                    count = ClipEdge(scratch[..count], cell, horizontalAxis: false, edge: imageBottom, keepGreater: false);

                    // 每格裁完仍为凸多边形。画布顺时针对应朝上，跳过相切或共线的退化面。
                    for (int i = 1; i < count - 1; i++)
                    {
                        Vector2 a = cell[i] - cell[0];
                        Vector2 b = cell[i + 1] - cell[0];
                        if (a.x * b.y <= a.y * b.x) continue;
                        triangles.Add(IndexOf(cell[0]));
                        triangles.Add(IndexOf(cell[i]));
                        triangles.Add(IndexOf(cell[i + 1]));
                    }
                }
            }
            if (triangles.Count == 0) return false;

            var vertices = new Vector3[indices.Count];
            var uv = new Vector2[indices.Count];
            var colors = new Color[indices.Count];
            foreach (var entry in indices)
            {
                int i = entry.Value;
                Vector2 point = entry.Key;
                // 画布 y 向下，人物局部 z 和纹理 v 向上。UV 沿用整张原图的坐标，
                // 只消除边界浮点误差，不按裁切后的包围盒重新拉伸或居中。
                float x = Math.Clamp((point.x - imageX) / width, -.5f, .5f);
                float z = Math.Clamp((imageY - point.y) / height, -.5f, .5f);
                vertices[i] = new Vector3(x, 0f, z);
                uv[i] = new Vector2(x + .5f, z + .5f);
                colors[i] = new Color(1f, 1f, 1f, GlassOpacity(point));
            }
            mesh.vertices = vertices;
            mesh.uv = uv;
            mesh.colors = colors;
            mesh.SetTriangles(triangles.ToArray(), 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return true;

            // 相邻格共享顶点。只在取图时建索引，绘制时仍然每舱提交一个人物网格。
            int IndexOf(Vector2 point)
            {
                if (!indices.TryGetValue(point, out int index))
                {
                    index = indices.Count;
                    indices.Add(point, index);
                }
                return index;
            }
        }

        private static Vector2 GlassPoint((float Y, float Left, float Right) row, int column)
        {
            bool left = column <= FadeSteps;
            float inset = (left ? column : Columns - 1 - column) * (EdgeFadePixels / FadeSteps);
            return new Vector2(left ? row.Left + inset : row.Right - inset, row.Y);
        }

        // 人物裁切与气泡轨迹共用玻璃的左右内缘。坐标来自 256 画布，Y 向下。
        internal static (float Left, float Right) GlassEdgesAt(float y)
        {
            int row = 1;
            while (row < GlassRows.Length - 1 && y > GlassRows[row].Y) row++;
            var top = GlassRows[row - 1];
            var bottom = GlassRows[row];
            float t = (y - top.Y) / (bottom.Y - top.Y);
            return (top.Left + (bottom.Left - top.Left) * t, top.Right + (bottom.Right - top.Right) * t);
        }

        // 裁切产生的交点也要按它到实际舱壁的水平距离取透明度。宽度以 256 画布
        // 为准，独立于 512 取图分辨率、人物体型和相机缩放。上下仍由机壳遮挡。
        private static float GlassOpacity(Vector2 point)
        {
            var (left, right) = GlassEdgesAt(point.y);
            float u = Math.Clamp(Math.Min(point.x - left, right - point.x) / EdgeFadePixels, 0f, 1f);
            // smoothstep 仅在生成顶点时采样。着色器在线段之间插值，不修改缓存纹理。
            return u * u * (3f - 2f * u);
        }

        // 保留边界内的顶点。仅在两端严格分居边界两侧时插入交点，
        // 原本落在边界上的顶点由常规路径保留一次。
        private static int ClipEdge(ReadOnlySpan<Vector2> input, Span<Vector2> output,
            bool horizontalAxis, float edge, bool keepGreater)
        {
            if (input.IsEmpty) return 0;
            int count = 0;
            Vector2 previous = input[^1];
            float from = (horizontalAxis ? previous.x : previous.y) - edge;
            foreach (Vector2 current in input)
            {
                float to = (horizontalAxis ? current.x : current.y) - edge;
                if ((from < 0f && to > 0f) || (from > 0f && to < 0f))
                {
                    // 两个相邻网格以相反方向遍历共边。始终从坐标小的一端插值，
                    // 避免反算时的舍入差让同一交点在顶点索引中出现两次。
                    Vector2 low = from < 0f ? previous : current;
                    Vector2 high = from < 0f ? current : previous;
                    float t = from < 0f ? from / (from - to) : to / (to - from);
                    output[count++] = horizontalAxis
                        ? new Vector2(edge, low.y + t * (high.y - low.y))
                        : new Vector2(low.x + t * (high.x - low.x), edge);
                }
                if (keepGreater ? to >= 0f : to <= 0f) output[count++] = current;
                previous = current;
                from = to;
            }
            return count;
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
                // 最终矩阵已包含成长阶段的 bodyDrawOffset。先消除相机偏移，再对齐舱内锚点。
                float anchorZ = center.z + (headZ - center.z) * HeadWeight;
                float dx = (cameraPosition.x - center.x) * display * .5f;
                float dz = (cameraPosition.z - anchorZ) * display * .5f + OccupantAnchorZ;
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
