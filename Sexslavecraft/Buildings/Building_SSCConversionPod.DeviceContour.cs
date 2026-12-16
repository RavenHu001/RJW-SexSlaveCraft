// AI 辅助生成
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using Verse;

namespace SexSlaveCraft
{
    public sealed partial class Building_SSCConversionPod
    {
        // 只缓存源图轮廓。HAR 可能让同一张图对应不同的网格和缩放，实际宽度必须逐人换算。
        private static readonly ConditionalWeakTable<Texture2D, DeviceContour> deviceContours = new();

        /// <summary>
        /// 按纹理行保存主体宽度占比和有效下沿，不保留像素数组。宽度按图宽归一化，
        /// 行号和下沿按图高归一化，因此读取不同分辨率或不同 mip 时使用同一套投影。
        /// 这里只修正尺寸和必要的上移量，水平中心始终由原来的部位锚点决定。
        /// </summary>
        internal sealed class DeviceContour
        {
            private readonly float[] widths;
            private readonly float bottom;

            internal DeviceContour(ReadOnlySpan<Color32> pixels, int w, int h)
            {
                if (w < 8 || h < 8 || pixels.Length != w * h) return;
                widths = new float[h];
                // GetPixels32 从下往上排列。取每行左右端点之间的跨度，允许中心有缝隙。
                // 跳过偏在一侧的装饰、过窄的碎片和大面积满版底色。连续两行有效才认作下沿。
                int first = -1;
                for (int y = 0; y < h; y++)
                {
                    var row = pixels.Slice(y * w, w);
                    int left = 0, right = w - 1;
                    while (left < w && row[left].a < 64) left++;
                    while (right > left && row[right].a < 64) right--;
                    if (left >= w / 2 || right < w / 2) continue;
                    float span = (right - left + 1f) / w;
                    if (span < .06f || span > .85f) continue;
                    widths[y] = span;
                    if (first < 0 && y > 0 && widths[y - 1] > 0f) first = y - 1;
                }
                // 1 表示整张图没有可信的下沿。读图失败时 widths 为空，两种情况都用原始锚点。
                bottom = first < 0 ? 1f : (float)first / h;
            }

            internal static DeviceContour Read(Texture2D texture)
            {
                // 高清重置图优先读已有的较小 mip。不可读或异常纹理也只尝试一次，
                // 沿用原来的锚点和宽度，不为量尺寸重新绘制人物或读取整张舱内图。
                try
                {
                    int w = texture.width, h = texture.height, level = 0;
                    while (Math.Max(w, h) > 512 && level + 1 < texture.mipmapCount)
                    {
                        w = Math.Max(1, w / 2);
                        h = Math.Max(1, h / 2);
                        level++;
                    }
                    if (w <= 2048 && h <= 2048) return new DeviceContour(texture.GetPixels32(level), w, h);
                }
                catch (Exception) { /* 仅有显存副本的第三方贴图。 */ }
                return new DeviceContour(default, 0, 0);
            }

            // 输入均为离屏绘制坐标，z 向上。只在校正成功后写回，失败时调用方可以安全地
            // 换用另一张脸底或沿用原始锚点与宽度。投影、手调和浮动都在这一步之后。
            internal bool TryFit(bool visor, float meshWidth, float meshHeight, float meshBottom,
                ref float z, ref float width)
            {
                if (widths == null || bottom >= 1f || !(meshWidth > 0f && meshHeight > 0f)) return false;
                float v = (z - meshBottom) / meshHeight;
                if (!float.IsFinite(v) || v < bottom - .05f || v >= 1f) return false;

                // 眼罩在眼线附近量宽。遮片的宽处位于两翼，向上取样并避开身体末端的圆角。
                float sample = visor ? v : Math.Max(v + .025f, bottom + .06f);
                int y = (int)(sample * widths.Length);
                int step = Math.Max(1, widths.Length / 100);
                if (y < step || y + step >= widths.Length) return false;
                float a = widths[y - step], b = widths[y], c = widths[y + step];
                // 三行取中值，滤掉单行缺口或远离主体的杂点。
                float span = Math.Max(Math.Min(a, b), Math.Min(Math.Max(a, b), c));
                if (span <= 0f) return false;
                if (visor)
                {
                    // 端盖略过脸缘，保持眼线和鼻梁中心不变。
                    width = meshWidth * Math.Clamp(span * 1.03f, .16f, .35f);
                    return true;
                }

                // 遮片约占局部宽度的一半。只在下沿不够时向上让出一点空隙，
                // 有腿的种族保留原锚点，不把遮片拉向脚底。手动升降在此后应用。
                float fitted = meshWidth * Math.Clamp(span * .54f, .105f, .205f);
                // 从贴图下沿留出网格高度的 0.6%，再加半个遮片高度得到中心下限。
                // 若需要移动超过网格高度的 7.5%，轮廓很可能和锚点对不上，放弃整次校正。
                float minZ = meshBottom + (bottom + .006f) * meshHeight + fitted * CoverHeightRatio * .5f;
                if (minZ - z > .075f * meshHeight) return false;
                width = fitted;
                z = Math.Max(z, minZ);
                return true;
            }
        }

        private static void FitDeviceToContour(List<PawnGraphicDrawRequest> requests, PawnRenderNode node,
            bool visor, ref Vector3 anchor, ref float width)
        {
            // 优先取标签节点本身。没有可用头图时再看 FA 的脸底，绝不遍历整棵子树合并轮廓。
            for (int pass = 0; pass < (visor ? 2 : 1); pass++)
            foreach (var request in requests)
            {
                if (pass == 0 ? node == null || !ReferenceEquals(request.node, node)
                    : !SSCConversionPodSleepFace.IsFaceSource(request.node)) continue;
                if (request.mesh == null || request.material == null ||
                    request.material.mainTexture is not Texture2D texture || texture == null) continue;
                Bounds bounds = request.mesh.bounds;
                var matrix = request.preDrawnComputedMatrix;
                // 正面平面才能直接用高度查纹理行。遇到倾斜或倒转的自定义网格保留原定位。
                if (Math.Abs(matrix.m02) > .001f || Math.Abs(matrix.m20) > .001f || matrix.m22 <= 0f) continue;
                float w = Math.Abs(matrix.m00) * bounds.size.x;
                float h = matrix.m22 * bounds.size.z;
                if (!float.IsFinite(w) || !float.IsFinite(h)) continue;
                float baseZ = matrix.MultiplyPoint3x4(bounds.center).z - h * .5f;
                var contour = deviceContours.GetValue(texture, DeviceContour.Read);
                if (contour.TryFit(visor, w, h, baseZ, ref anchor.z, ref width)) return;
            }
        }
    }
}
