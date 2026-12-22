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
        // 对应 SSC_ConversionPod_Devices.svg 中眼罩 79×28、遮片 55×27 的设计范围。
        // 四张 PNG 都是 256×128，导出时按轴分别缩放到中央 7/8，绘制时在这里还原比例。
        private const float VisorHeightRatio = 28f / 79f;
        private const float CoverHeightRatio = 27f / 55f;

        // 两处锚点都保存在本次取图的 UV 空间，随人物图失效。
        private DeviceGuide visorGuide, coverGuide;
        private SSCConversionPodDeviceSettings deviceSettings;
        private PodDeviceOwner deviceOwner;
        private int deviceRevision;
        private PodDeviceLayout savedDevices;
        private DeviceEdit deviceEdit;

        /// <summary>
        /// 从人物取图相机投影到完整人物纹理。这里不乘舱体尺寸或体型补偿，
        /// DrawDevices 与人物使用同一份最终矩阵和舱壁网格，每一步缩放只应用一次。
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

            private DeviceGuide(Vector2 center, Vector2 size)
            {
                Center = center;
                Size = size;
            }

            // 保留自动测量的中心，围绕它等比缩放。升降位移只换算一次，不能因放大装置而增加。
            internal DeviceGuide Adjusted(PodDeviceAdjustment adjustment, float canvasHeight) =>
                new(new Vector2(Center.x, Center.y + adjustment.Lift / canvasHeight),
                    Size * (adjustment.Percent / 100f));

            // 极少数种族只有轮廓回退图，或既无 SA 图层也没有双腿锚点。
            // 在已成功取图的前提下给出可手调的起点，不让发型、尾巴改变横向位置。
            internal static DeviceGuide FromCanvas(Matrix4x4 fit, float y, float width, float height) =>
                new(new Vector2(.5f - fit.m03 / fit.m00, .5f + (.5f - y / CanvasSize - fit.m23) / fit.m22),
                    new Vector2(width / (CanvasSize * fit.m00), height / (CanvasSize * fit.m22)));

            // 与人物一起移动采样点，再将目标区域映射到装置贴图。透明外沿配合 Clamp，
            // 让区域外的片元完全透明。外壳和灯效共用纹理中央的 7/8。
            // offset 是人物纹理的 V 采样增量，须在缩放为装置局部 UV 之前加上。
            // 若直接平移装置的网格，玻璃两侧的裁切和十像素渐隐也会一起移动。
            internal Vector4 TextureST(float offset)
            {
                float x = .875f / Size.x, y = .875f / Size.y;
                return new Vector4(x, y, .5f - Center.x * x, .5f + (offset - Center.y) * y);
            }
        }

        /// <summary>
        /// 本次取图结束后，先用 FA、SA 或原版锚点确定位置，再用独立头身图修正宽度。
        /// 不从合成人物图量宽，避免把头发、耳朵和翅膀计入装置。任一定位点缺失时，
        /// BindDevices 等最终画布变换确定后单独补上该件的默认位置。
        /// </summary>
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
                // 即使没有原版 Head 请求，FA 仍可能提交了自己的脸底。
                FitDeviceToContour(requests, head, true, ref eye, ref width);
                visorGuide = new DeviceGuide(eye, new Vector2(width, width * VisorHeightRatio), camera, zoom);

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
                FitDeviceToContour(requests, body, false, ref lower, ref coverWidth);
                coverGuide = new DeviceGuide(lower, new Vector2(coverWidth, coverWidth * CoverHeightRatio), camera, zoom);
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

        // 只在人物图和裁切网格都可用后绑定。两处独立回退，保留另一处已经测得的精确锚点。
        // FromCanvas 的 Y 从画布顶部向下计，手调 Lift 则以向上为正。
        private void BindDevices(Pawn pawn)
        {
            if (visorGuide.Size.x <= 0f) visorGuide = DeviceGuide.FromCanvas(occupantTransform, 113f, 33f, 33f * VisorHeightRatio);
            if (coverGuide.Size.x <= 0f) coverGuide = DeviceGuide.FromCanvas(occupantTransform, 176f, 18f, 18f * CoverHeightRatio);
            deviceOwner = PodDeviceOwner.Capture(pawn);
            deviceSettings = Current.Game?.GetComponent<SSCConversionPodDeviceSettings>();
            deviceRevision = -1;
            savedDevices = PodDeviceLayout.Auto;
        }

        // 两件装置都隐藏时仍允许重新进入页签。疗程、供电和恢复状态不限制纯外观调整。
        internal bool DevicesAvailable => Occupant is Pawn pawn && CanEditDevices(pawn);

        private bool CanEditDevices(Pawn pawn) =>
            Spawned && Map == Find.CurrentMap && Faction == Faction.OfPlayer && !releasing &&
            ReferenceEquals(Occupant, pawn) && ReferenceEquals(imagePawn, pawn) && occupantMesh != null &&
            deviceSettings != null && deviceOwner == PodDeviceOwner.Capture(pawn);

        /// <summary>
        /// 一次预览对应一座舱的一次取图。即使同一角色离舱后立刻回来，
        /// 新图也会解除原草稿的绑定，旧页签不能向新会话提交或撤销设置。
        /// </summary>
        internal sealed class DeviceEdit
        {
            private readonly Building_SSCConversionPod pod;
            private readonly Map map;
            private readonly long occupancyVersion;
            internal readonly Pawn Pawn;
            internal readonly PodDeviceOwner Owner;
            internal readonly PodDeviceLayout Shared;
            internal PodDeviceLayout Draft;

            internal DeviceEdit(Building_SSCConversionPod pod)
            {
                this.pod = pod;
                map = pod.Map;
                occupancyVersion = pod.OccupancyVersion;
                Pawn = pod.imagePawn;
                Owner = pod.deviceOwner;
                Shared = pod.deviceSettings.Shared(Owner);
                Draft = pod.deviceSettings.Resolve(Owner);
            }

            internal bool Current => Scribe.mode == LoadSaveMode.Inactive && ReferenceEquals(pod.deviceEdit, this) &&
                pod.OccupancyVersion == occupancyVersion && pod.Map == map &&
                pod.deviceOwner == Owner && pod.CanEditDevices(Pawn) &&
                ITab_SSCConversionPodDevices.IsOpenFor(pod);

            internal void Save(bool share)
            {
                // 预览期间可解除暂停并操作地图。提交时必须复核原会话，不能重新读取当前选中者写入。
                if (Current) pod.deviceSettings.Save(Owner, Draft, share);
            }

            internal void End()
            {
                if (ReferenceEquals(pod.deviceEdit, this)) pod.deviceEdit = null;
            }
        }

        // 只由已核对 DevicesAvailable 的当前页签调用。地图绘制与页签使用同一份临时值。
        internal DeviceEdit BeginDeviceEdit() => deviceEdit = new DeviceEdit(this);

        private void DrawDevices(Matrix4x4 matrix, float offset, Graphic_SSCConversionPod pod, float brightness)
        {
            // 只在换人或提交设置后解析存档。修改同类默认值时，其他可见舱下一帧便能跟随。
            if (deviceSettings != null && deviceRevision != deviceSettings.Revision)
            {
                savedDevices = deviceSettings.Resolve(deviceOwner);
                deviceRevision = deviceSettings.Revision;
            }
            // 原版换页、取消选中时不会统一通知 ITab 关闭。只有带草稿的舱需要检查，
            // 页签失效后立即退回已保存的布局，不能让隐藏的草稿继续控制地图预览。
            if (deviceEdit != null && !deviceEdit.Current) deviceEdit.End();
            var layout = deviceEdit?.Draft ?? savedDevices;
            if (layout.Visor.Hidden && layout.Cover.Hidden) return;
            var deviceProperties = PodDrawResources.Devices;
            Draw(visorGuide, layout.Visor, pod.Visor, pod.VisorGlow);
            Draw(coverGuide, layout.Cover, pod.Cover, pod.CoverGlow);

            void Draw(DeviceGuide guide, PodDeviceAdjustment adjustment, Material shell, Material light)
            {
                if (adjustment.Hidden || shell == null || guide.Size.x <= 0f) return;
                guide = guide.Adjusted(adjustment, occupantTransform.m22 * CanvasSize);
                // 外壳和灯共用人物的裁切网格、边缘渐隐和浮动相位。DrawMesh 会复制属性块，
                // 每件装置先恢复白色，防止上一盏灯的半透明状态影响另一件装置或下一座舱。
                deviceProperties.SetVector("_MainTex_ST", guide.TextureST(offset));
                deviceProperties.SetColor(ShaderPropertyIDs.Color, Color.white);
                Graphics.DrawMesh(occupantMesh, matrix, shell, 0, null, 0, deviceProperties);

                // 灯图使用普通透明混合，brightness 是本帧过渡进度。眼罩底图的镜片约 90% 不透明，
                // 全亮时灯图完全覆盖镜片并显示爱心。遮片灯图只覆盖圆灯和周边光晕。
                // 让贴图本身决定各处透明度，不能再把 90% 乘到整件装置或灯光上。
                if (brightness <= 0f || light == null) return;
                deviceProperties.SetColor(ShaderPropertyIDs.Color, new Color(1f, 1f, 1f, brightness));
                Graphics.DrawMesh(occupantMesh, matrix, light, 0, null, 0, deviceProperties);
            }
        }
    }
}
