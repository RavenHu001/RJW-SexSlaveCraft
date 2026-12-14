// AI 辅助生成
using System;
using UnityEngine;
using UnityStubs.Rendering;
using Verse;
using Object = UnityEngine.Object;

namespace SexSlaveCraft
{
    public sealed partial class Building_SSCConversionPod : IThingHolderEvents<Thing>
    {
        // 取景缩放只影响离屏相机能容纳的范围。最终显示比例另算，避免扩大取景时小人跟着变小。
        private const int CaptureSize = 512;
        private const float CanvasSize = 256f;
        private const float CaptureZoom = .75f;
        private const float DisplayZoom = .8f;
        // 宽高取自 256×256 的 ChamberFilled.png。以 (128, 132) 为中心的矩形完全在玻璃内，
        // 上下机壳和四角都留有余量。替换舱体美术时需要一起复核。
        private const float MaxWidth = 78f;
        private const float MaxHeight = 124f;
        private const float CenterBelowCanvas = 4f;

        // 缓存只随地图中的建筑存活，不写入存档。每座舱独占自己的纹理与材质，
        // 避免换人时污染窗口肖像或让全局 MaterialPool 一直持有已离舱者的纹理。
        private Pawn imagePawn;
        private PawnRenderNode imageRoot;
        private RenderTexture occupantTexture;
        private Material occupantMaterial;
        private Matrix4x4 occupantTransform;

        private void DrawOccupant(Pawn pawn, Matrix4x4 chamber)
        {
            if (pawn == null)
            {
                if (imagePawn != null) ClearOccupantImage();
                return;
            }

            PawnRenderTree tree = pawn.Drawer.renderer.renderTree;
            if (NeedsOccupantImage(pawn, tree))
            {
                // 必须先撤掉旧图。新人物取图失败或相机忙时，保留充液舱体即可。
                ClearOccupantImage();
                CaptureOccupant(pawn, tree);
            }

            if (occupantMaterial != null)
                Graphics.DrawMesh(MeshPool.plane10, chamber * occupantTransform, occupantMaterial, 0);
        }

        private bool NeedsOccupantImage(Pawn pawn, PawnRenderTree tree)
        {
            // SetAllGraphicsDirty 会清空根节点，其他窗口又可能先一步重建它。
            // 比较引用能覆盖这两种情况。开工、断电与复电均不改变缓存归属。
            if (!ReferenceEquals(imagePawn, pawn) || !ReferenceEquals(imageRoot, tree.rootNode)) return true;

            // 真正的空引用表示本次已判定不显示或取图失败，等换人或外观变化再试。
            // Unity 的 == null 还会匹配被引擎销毁的对象。后者和仅丢失显存的情况都需要补图。
            if (occupantTexture is null) return false;
            return occupantTexture == null || occupantMaterial == null || !occupantTexture.IsCreated();
        }

        /// <summary>
        /// 只在地图绘制时调用。相机忙时不记录本次请求，下帧可重试。正常取图和像素读回
        /// 都在这里一次完成，之后只需提交带有本舱材质的平面。
        /// </summary>
        private void CaptureOccupant(Pawn pawn, PawnRenderTree tree)
        {
            // 舱内处于休眠状态，只在生成图像时查询成年资格。其他角色沿用充液舱体，
            // 不改变入舱资格和疗程判定，也无须在每一帧查询 RJW 的种族配置。
            if (!SSCCultureGenderUtility.IsAdult(pawn))
            {
                imagePawn = pawn;
                imageRoot = tree.rootNode;
                return;
            }

            // 相机与原版地图图集共用。遇到另一次取图时留到下一帧，避免覆盖其视口和目标。
            Camera camera = Find.PawnCacheCamera;
            var renderer = CameraTextureRenderer.Current;
            if (camera == null || camera.targetTexture != null || renderer == null) return;

            float oldSize = camera.orthographicSize;
            Rect oldRect = camera.rect;
            bool ready = false;
            try
            {
                // 原版地图图集取图时会将视口缩到单帧范围，这里使用整张独立纹理。
                camera.rect = new Rect(0f, 0f, 1f, 1f);
                occupantTexture = new RenderTexture(CaptureSize, CaptureSize, 24, RenderTextureFormat.ARGB32);
                occupantTexture.name = "SSC conversion pod occupant";
                occupantTexture.useMipMap = false;
                occupantTexture.filterMode = FilterMode.Bilinear;
                // 与地图人物缓存采用相同的外观参数。衣帽开关只作用于这次取图，
                // 不改装备、RJW 状态或操作窗口的肖像。四向舱体均显示正面。
                // 睡眠表情已由角色的渲染树提供。SA 遮挡和尺寸调整只包住同步取图，
                // 在像素读回之前恢复，确保普通肖像照常显示穿戴。
                using (SSCConversionPodSizedApparel.TryBegin(pawn))
                {
                    Find.PawnCacheRenderer.RenderPawn(pawn, occupantTexture, Vector3.zero, CaptureZoom, 0f,
                        Rot4.South, renderHeadgear: false, renderClothes: false, portrait: false);
                }

                // 1.7 的 Texture2D.ReadPixels 也从这里取得自上而下的 RGBA 数据。
                // 直接用这一次读回测量轮廓，避免创建临时 Texture2D 和第二份翻转后的像素数组。
                if (tree.rootNode == null ||
                    !renderer.TryReadPixels(occupantTexture, out byte[] pixels) ||
                    !TryFitOccupant(pixels, out occupantTransform, pawn.ageTracker.CurLifeStage.bodyDrawOffset.x))
                {
                    Log.WarningOnce($"[SSC] No visible occupant image for {pawn} in {this}.", thingIDNumber ^ 0x687345);
                    return;
                }

                // 使用与原版地图人物缓存相同的 Cutout。先保存资源引用，再设置属性，
                // 确保着色器或材质初始化中途抛错时 finally 仍能回收已分配的对象。
                occupantMaterial = new Material(ShaderDatabase.Cutout);
                occupantMaterial.mainTexture = occupantTexture;
                occupantMaterial.color = Color.white;
                ready = true;
            }
            catch (Exception ex)
            {
                Log.ErrorOnce($"[SSC] Failed to draw {pawn} in {this}: {ex}", thingIDNumber ^ 0x687346);
            }
            finally
            {
                // RenderPawn 正常返回时会解绑目标和恢复缩放。第三方绘制抛错时也要
                // 先恢复共享相机，再销毁本舱纹理。传入零位移，不改变相机位置。
                camera.targetTexture = null;
                camera.orthographicSize = oldSize;
                camera.rect = oldRect;
                // 首次取图可能刚刚创建了渲染树。失败也记下本次身份和根节点，
                // 只显示充液舱体，等外观失效或换人再取图，避免每帧反复读回。
                bool stillInside = Spawned && ReferenceEquals(Occupant, pawn);
                if (!ready || !stillInside) ClearOccupantImage();
                if (stillInside)
                {
                    imagePawn = pawn;
                    imageRoot = tree.rootNode;
                }
            }
        }

        /// <summary>测量高分辨率人物图，按舱体画布计算相对变换。两者均以左上角为原点。</summary>
        internal static bool TryFitOccupant(ReadOnlySpan<byte> rgba, out Matrix4x4 transform, float bodyOffsetX = 0f)
        {
            transform = default;
            if (rgba.Length != CaptureSize * CaptureSize * 4) return false;
            // RGBA 每四字节的最后一字节为 Alpha。透明区即使残留 RGB 也不占尺寸；
            // 所有可见像素统一计算，不能只取身体中心的连通区域，否则可能漏算悬浮的种族部件。
            int left = CaptureSize, top = CaptureSize, right = -1, bottom = -1;
            for (int y = 0, alpha = 3; y < CaptureSize; y++)
            {
                for (int x = 0; x < CaptureSize; x++, alpha += 4)
                {
                    if (rgba[alpha] == 0) continue;
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                    top = Math.Min(top, y);
                    bottom = Math.Max(bottom, y);
                }
            }
            if (right < left) return false;

            // 先把含首尾像素的边界换回 256 画布，保留半像素精度。提高取图分辨率
            // 只增加采样密度，不改变取景、尺寸上限、中心偏移或小体型的显示倍率。
            const float toCanvas = CanvasSize / CaptureSize;
            float width = (right - left + 1) * toCanvas, height = (bottom - top + 1) * toCanvas;
            float scale = Math.Min(DisplayZoom / CaptureZoom, Math.Min(MaxWidth / width, MaxHeight / height));
            // 正面、零旋转取图时人物原点位于相机中心。GetDrawParms 还会加上成长阶段的
            // bodyDrawOffset；正交相机半宽为 1 / CaptureZoom，换算到画布后抵消其水平偏移。
            // 尾巴、发饰等单侧轮廓不应把脸拖向另一侧。只有附属物会越过玻璃时才最小幅度让位。
            float alignBody = -bodyOffsetX * CaptureZoom * CanvasSize * .5f * scale;
            float alignBounds = (CanvasSize * .5f - (left * toCanvas + width * .5f)) * scale;
            float room = Math.Max(0f, (MaxWidth - width * scale) * .5f);
            float dx = Math.Clamp(alignBody, alignBounds - room, alignBounds + room);
            // 纵向仍按可见高度居中。贴图向下为正，地图 z 向上为正。
            float dz = (top * toCanvas + height * .5f - CanvasSize * .5f) * scale - CenterBelowCanvas;
            // 乘在 ChamberMatrix 右侧，沿用舱体的斜率和四向偏移。整个人物位于舱底和前玻璃之间。
            transform = Matrix4x4.Translate(new Vector3(dx / CanvasSize, ChamberLayerStep, dz / CanvasSize));
            transform.m00 = transform.m22 = scale;
            return true;
        }

        // Building_Enterable 使用 ThingOwner<Thing>。实际移出才释放，TryDrop 找不到落点时仍显示原图。
        // 原版在更新 holdingOwner 后发出通知。指派、搬运、开工和断电都无需主动切换。
        void IThingHolderEvents<Thing>.Notify_ItemAdded(Thing item)
        {
            if (item is Pawn pawn) SSCConversionPodSleepUtility.NotifyContainmentChanged(pawn);
        }

        void IThingHolderEvents<Thing>.Notify_ItemRemoved(Thing item)
        {
            if (ReferenceEquals(item, imagePawn)) ClearOccupantImage();
            if (item is Pawn pawn) SSCConversionPodSleepUtility.NotifyContainmentChanged(pawn);
        }

        public override void Notify_MyMapRemoved()
        {
            ClearOccupantImage();
            base.Notify_MyMapRemoved();
        }

        internal void ClearOccupantImage()
        {
            if (occupantMaterial != null) Object.Destroy(occupantMaterial);
            if (occupantTexture != null) Object.Destroy(occupantTexture);
            occupantMaterial = null;
            occupantTexture = null;
            imagePawn = null;
            imageRoot = null;
        }
    }

    // 移除单张地图会先通知建筑，再清空 listerThings。直接换档或退出游戏则由 Game.Dispose
    // 逐图调用 Map.Dispose，跳过建筑通知。趁原版释放索引前清理这一路径残留的纹理。
    public sealed class MapComponent_SSCConversionPodImages : MapComponent, IDisposable
    {
        public MapComponent_SSCConversionPodImages(Map map) : base(map) { }

        public void Dispose()
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail("SSC_ConversionPod");
            if (def == null || map.listerThings == null) return;
            foreach (Thing thing in map.listerThings.ThingsOfDef(def))
                if (thing is Building_SSCConversionPod pod) pod.ClearOccupantImage();
        }
    }
}
