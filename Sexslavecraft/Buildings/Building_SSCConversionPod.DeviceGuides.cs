// AI 辅助生成
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RimWorld;
using UnityEngine;
using Verse;

namespace SexSlaveCraft
{
    public sealed partial class Building_SSCConversionPod
    {
        // 临时定位验证。两处都保存在本次取图的 UV 空间，随人物图失效。
        private DeviceGuide visorGuide, coverGuide;
        private static Material guideMaterial;
        private static MaterialPropertyBlock guideProperties;

        /// <summary>
        /// 从人物取图相机投影到完整人物纹理。这里不乘舱体尺寸或体型补偿，
        /// DrawDeviceGuides 与人物使用同一份最终矩阵和舱壁网格，每一步缩放只应用一次。
        /// </summary>
        internal readonly struct DeviceGuide
        {
            internal readonly Vector2 Center, Size;

            internal DeviceGuide(Vector3 point, Vector2 size, Vector3 camera, float zoom)
            {
                float scale = zoom * .5f;
                Center = new Vector2(.5f + (point.x - camera.x) * scale, .5f + (point.z - camera.z) * scale);
                Size = size * scale;
            }

            // 与人物一起移动采样点，再将目标区域映射到框线。透明外沿配合 Clamp，
            // 让区域外的片元完全透明。实际标记使用原纹理中间的 7/8。
            // offset 是人物纹理的 V 采样增量，须在缩放为局部框线 UV 之前加上。
            // 若直接平移定位框的网格，玻璃两侧的裁切和十像素渐隐也会一起移动。
            internal Vector4 TextureST(float offset)
            {
                float x = .875f / Size.x, y = .875f / Size.y;
                return new Vector4(x, y, .5f - Center.x * x, .5f + (offset - Center.y) * y);
            }
        }

        private void MeasureDeviceGuides(PawnRenderTree tree, Vector3 camera, float zoom)
        {
            try
            {
                if (DrawRequests.GetValue(tree) is not List<PawnGraphicDrawRequest> requests ||
                    !tree.TryGetNodeByTag(PawnRenderNodeTagDefOf.Body, out var body) ||
                    !TryMeasureNode(requests, body, out var torso, out float bodySize)) return;

                Pawn pawn = tree.pawn;
                if (!tree.TryGetNodeByTag(PawnRenderNodeTagDefOf.Head, out var head) || head == null ||
                    !TryMeasureNode(requests, head, out var face, out float headSize))
                {
                    face = torso + pawn.Drawer.renderer.BaseHeadOffsetAt(Rot4.South);
                    headSize = bodySize;
                }

                // 先尝试读取闭眼时实际绘制的睫毛。没有可用的 FA 图层时再查询
                // 原版锚点，避免额外调用种族补丁，也不让缺失锚点影响已测得的眼线。
                Vector3 eye = face;
                float width = .34f * headSize / AdultMeshSize;
                eye.z -= .025f * headSize;
                if (TryPartBounds(requests, true, out var lid, out var lidSize))
                {
                    eye = lid;
                    width = Math.Clamp(lidSize.x * 1.24f, .16f * headSize, .30f * headSize);
                }
                else if (TryAnchorPair(pawn, "LeftEye", "RightEye", out var eyes, out float spacing))
                {
                    // 以原版正面伤口锚点的 0.18 为基准，只叠加种族配置相对它的高度差。
                    float scale = headSize / AdultMeshSize;
                    eye.x += eyes.x * scale;
                    eye.z += (eyes.z - .18f) * scale;
                    width = Math.Clamp(spacing * 1.8f, .25f, .43f) * scale;
                }
                visorGuide = new DeviceGuide(eye, new Vector2(width, width * .36f), camera, zoom);

                float coverWidth = bodySize * .125f;
                if (TryPartBounds(requests, false, out var lower, out var partSize))
                {
                    coverWidth = Math.Clamp(Math.Max(partSize.x, partSize.y) * 1.4f, coverWidth, .21f * bodySize);
                }
                else if (TryAnchorPair(pawn, "LeftLeg", "RightLeg", out var legs, out _))
                {
                    // 无可读的 SA 部位时，以体型的腿部锚点估计。两腿的横向间距不决定遮片宽度。
                    lower = torso + legs * bodySize;
                }
                else return;
                coverGuide = new DeviceGuide(lower, new Vector2(coverWidth, coverWidth * .82f), camera, zoom);
            }
            catch (Exception ex)
            {
                Log.WarningOnce($"[SSC] Pod guide measurement unavailable: {ex}", 0x53435067);
            }
        }

        private static bool TryAnchorPair(Pawn pawn, string left, string right, out Vector3 center, out float spacing)
        {
            center = default;
            spacing = 0f;
            var anchors = pawn.story?.bodyType?.woundAnchors;
            if (anchors == null) return false;
            Vector3? a = null, b = null;
            foreach (var anchor in anchors)
            {
                if (anchor.rotation != Rot4.South || (anchor.tag != left && anchor.tag != right)) continue;
                // 与原版眼部节点走同一入口，允许 HAR 的 CalcAnchorData 补丁调整偏移。
                PawnDrawUtility.CalcAnchorData(pawn, anchor, Rot4.South, out var offset, out _);
                if (anchor.tag == left) a = offset;
                else b = offset;
                if (!a.HasValue || !b.HasValue) continue;
                center = (a.Value + b.Value) * .5f;
                spacing = Math.Abs(a.Value.x - b.Value.x);
                return float.IsFinite(center.x) && float.IsFinite(center.z) && float.IsFinite(spacing);
            }
            return false;
        }

        // 仅在取图时测量，一张部位贴图只扫一次 alpha，不持有原像素或角色。
        private static readonly ConditionalWeakTable<Texture2D, InkBounds> partBounds = new();

        private sealed class InkBounds
        {
            internal readonly Vector2 Offset, Size;

            internal InkBounds(Texture2D texture)
            {
                int w = texture.width, h = texture.height;
                if (w <= 0 || h <= 0 || w > 1024 || h > 1024) return;
                Color32[] pixels;
                try { pixels = texture.GetPixels32(); }
                catch (Exception) { return; } // 仅有 GPU 副本时沿用通用定位。
                if (pixels == null || pixels.Length != w * h) return;
                int x0 = w, y0 = h, x1 = -1, y1 = -1;
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (pixels[y * w + x].a < 64) continue;
                    x0 = Math.Min(x0, x); x1 = Math.Max(x1, x);
                    y0 = Math.Min(y0, y); y1 = Math.Max(y1, y);
                }
                if (x1 < x0) return;
                // GetPixels32 从左下角开始。以网格中心为零点，V 正方向对应局部 +Z。
                Offset = new Vector2((x0 + x1 + 1f) / (2 * w) - .5f, (y0 + y1 + 1f) / (2 * h) - .5f);
                Size = new Vector2((x1 - x0 + 1f) / w, (y1 - y0 + 1f) / h);
            }
        }

        /// <summary>
        /// 这里只读正面绘制请求。SA 的骨点已经计入最终矩阵，但不同种族的图案在贴图里
        /// 仍有不同的留白。先把可见中心换算到网格局部坐标，再随节点变换到相机所在空间。
        /// </summary>
        private static bool TryPartBounds(List<PawnGraphicDrawRequest> requests, bool eyes,
            out Vector3 point, out Vector2 size)
        {
            point = default;
            size = default;
            foreach (var request in requests)
            {
                if (!(eyes ? SSCConversionPodSleepFace.IsLidSource(request.node)
                    : SSCConversionPodSizedApparel.IsCoverSource(request.node))) continue;
                if (request.mesh == null || request.material == null ||
                    request.material.mainTexture is not Texture2D texture || texture == null) continue;
                var ink = partBounds.GetValue(texture, static t => new InkBounds(t));
                // 跳过空图以及覆盖大半个头身的底图或遮罩，仍可尝试同组的其他图层。
                if (ink.Size.x <= 0f || ink.Size.x > .6f || ink.Size.y > .5f) continue;
                Bounds bounds = request.mesh.bounds;
                var matrix = request.preDrawnComputedMatrix;
                var offset = new Vector3(ink.Offset.x * bounds.size.x, 0f, ink.Offset.y * bounds.size.z);
                point = matrix.MultiplyPoint3x4(bounds.center + offset);
                // 投影两条轴，避免旋转后只取对角分量使可见范围被低估。
                float w = ink.Size.x * bounds.size.x, h = ink.Size.y * bounds.size.z;
                size = new Vector2(w * Math.Abs(matrix.m00) + h * Math.Abs(matrix.m02),
                    w * Math.Abs(matrix.m20) + h * Math.Abs(matrix.m22));
                if (float.IsFinite(point.x) && float.IsFinite(point.z) && size.x > 0 && size.y > 0 &&
                    float.IsFinite(size.x) && float.IsFinite(size.y)) return true;
            }
            return false;
        }

        private void DrawDeviceGuides(Matrix4x4 matrix, float offset)
        {
            if (visorGuide.Size.x <= 0f && coverGuide.Size.x <= 0f) return;
            if (guideMaterial == null) guideMaterial = CreateGuideMaterial();
            guideProperties ??= new MaterialPropertyBlock();
            Draw(visorGuide, new Color(.15f, 1f, 1f));
            Draw(coverGuide, new Color(1f, .84f, .15f));

            void Draw(DeviceGuide guide, Color tint)
            {
                if (guide.Size.x <= 0f) return;
                guideProperties.SetVector("_MainTex_ST", guide.TextureST(offset));
                guideProperties.SetColor(ShaderPropertyIDs.Color, tint);
                Graphics.DrawMesh(occupantMesh, matrix, guideMaterial, 0, null, 0, guideProperties);
            }
        }

        // 两种框共用同一张空心十字标记。线条带暗边，在亮肤色和运行泛光下也能读出边界。
        private static Material CreateGuideMaterial()
        {
            const int w = 128, h = 64;
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false, true)
            {
                name = "SSC pod device guide", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float dx = Math.Abs(x + .5f - w / 2), dy = Math.Abs(y + .5f - h / 2);
                float rim = Math.Max(dx - 56, dy - 28);
                float cross = Math.Min(Math.Max(dx - 2, dy - 12), Math.Max(dx - 12, dy - 2));
                float distance = Math.Min(Math.Abs(rim) - 2, cross);
                // 最外圈必须全透明，否则 Clamp 会把上下边缘延伸到整个舱壁。
                if (distance < 2 && y > 0 && y < h - 1) pixels[y * w + x] = distance < 0
                    ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 195);
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return MaterialPool.MatFrom(texture, ShaderDatabase.Transparent, Color.white,
                Graphic_SSCConversionPod.OccupantQueue + 1);
        }
    }
}
