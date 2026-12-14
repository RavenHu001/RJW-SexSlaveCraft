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
        // 目标位置以舱体画布为准。Y 从上向下，局部 z 从中心向上。
        // 头身定位、轮廓回退和舱体尺寸补偿共用同一锚点，避免缩放后改变上下留白。
        private const float OccupantAnchorY = 127f;
        private const float OccupantAnchorZ = .5f - OccupantAnchorY / CanvasSize;
        private const float FloatPixels = 3f; // 256 画布上相对锚点的单向振幅，完整行程为两倍。
        // 仅在无法定位身体时使用旧版轮廓范围。正常路径允许头发、翅膀等超出这个矩形。
        private const float MaxWidth = 78f;
        private const float MaxHeight = 124f;

        // 全部舱共享显示时钟和人物专用属性块，不持有地图或人物引用，也不写入存档。
        // 与气泡、泛光分开，防止 _Color 与 _MainTex_ST 在复用属性块时影响其他图层。
        private static OccupantClock occupantClock;
        private static MaterialPropertyBlock occupantProperties;

        // 缓存只随地图中的建筑存活，不写入存档。纹理、材质和裁切网格由本舱独占。
        // 各舱玻璃轮廓相同，但不同取景与体型对应不同交点和 UV，网格须与取图一起失效。
        private Pawn imagePawn;
        private PawnRenderNode imageRoot;
        private RenderTexture occupantTexture;
        private Material occupantMaterial;
        private Mesh occupantMesh;
        private Matrix4x4 occupantTransform;
        private OccupantMotion occupantMotion;

        /// <summary>
        /// 原版 UnpausedRealTime 会乘游戏倍速。浮动改用未缩放的帧时长，只在绘制时推进。
        /// 同帧多舱共用一次增量。没有可浮动的人物进入绘制时停表，恢复绘制时不补算间隔。
        /// </summary>
        internal struct OccupantClock
        {
            private int lastFrame;
            private double seconds;

            internal double Advance(int frame, float delta, bool paused)
            {
                if (frame != lastFrame)
                {
                    lastFrame = frame;
                    if (!paused && delta > 0f && float.IsFinite(delta)) seconds += delta;
                }
                return seconds;
            }
        }

        /// <summary>
        /// 每次成功取图后，根据最终显示尺寸换算安全振幅。周期和初相只由舱编号决定，
        /// 外观刷新时即使重新取图，也能按同一时钟延续原来的节奏。
        /// </summary>
        internal readonly struct OccupantMotion
        {
            internal readonly float AmplitudeUV;
            internal readonly float Period;
            private readonly float phase;

            /// <param name="podId">已生成建筑的 thingIDNumber，与人员和疗程无关。</param>
            /// <param name="fit">经 FitToChamber 补偿、通过网格构建检查的局部变换，尚未乘舱体矩阵。</param>
            internal OccupantMotion(int podId, Matrix4x4 fit)
            {
                uint seed = unchecked((uint)podId);
                Period = 4f + 2f * VisualRandom(seed, 18);
                phase = MathF.Tau * VisualRandom(seed, 19);

                // m22 已包含取景倍率、体型和舱体放大补偿。将画布像素换算到人物纹理的 V 轴，
                // 直接除以 512 会使不同取景下的实际位移不一致。
                float height = fit.m22 * CanvasSize;
                float center = (.5f - fit.m23) * CanvasSize;
                // 玻璃两端距取图中心不一定相等。按较远的一端算余量，两个方向共用同一上限，
                // 避免单独截断某一侧的波峰，造成停顿或改变已校准的浮动中心。
                float margin = height * .5f - Math.Max(center - GlassRows[0].Y, GlassRows[^1].Y - center);
                // 某些特殊体型的取图平面比玻璃短。上下各保留半个纹素供双线性采样，
                // 余量不足时对称缩小振幅，直至静止，避免 Clamp 把边缘像素拖成长条。
                AmplitudeUV = Math.Clamp(margin / height - .5f / CaptureSize, 0f, FloatPixels / height);
            }

            internal Vector4 TextureST(double seconds)
            {
                // 网格、顶点透明度和玻璃固定不动。向上浮时采样下方的像素，故 V 偏移取负。
                // 1.7.5028 的 MaterialPropertyBlock.CopyTo 会由 TextureST.Reorder 交换前后两组分量。
                // 这里传 Unity 的 (缩放 U, 缩放 V, 偏移 U, 偏移 V)，避免按 GLSL 顺序重复交换。
                float offset = -AmplitudeUV * (float)Math.Sin(seconds * Math.Tau / Period + phase);
                return new Vector4(1f, 1f, 0f, offset);
            }
        }

        private void DrawOccupant(Pawn pawn, Matrix4x4 chamber, Graphic_SSCConversionPod pod, float brightness)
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
                CaptureOccupant(pawn, tree, chamber.m00);
            }

            // 先用取图时的变换把裁好的顶点放回舱内，再随舱体一起绘制。
            // 不能按新网格的 bounds 重新居中，否则单侧被截掉的尾巴仍会推偏身体。
            if (occupantMaterial == null || occupantMesh == null) return;
            // 振幅为零时传空属性块，沿用原来的静止取样，不继承上一座舱的偏移。
            MaterialPropertyBlock properties = null;
            float sampleOffset = 0f;
            if (occupantMotion.AmplitudeUV > 0f)
            {
                // 休眠、运行与断电共用同一段运动。只更改本次人物绘制，不触碰肖像和角色状态。
                double seconds = occupantClock.Advance(Time.frameCount, Time.unscaledDeltaTime, Find.TickManager.Paused);
                properties = occupantProperties ??= new MaterialPropertyBlock();
                var st = occupantMotion.TextureST(seconds);
                sampleOffset = st.w;
                properties.SetVector("_MainTex_ST", st);
            }
            var matrix = chamber * occupantTransform;
            Graphics.DrawMesh(occupantMesh, matrix, occupantMaterial, 0, null, 0, properties);
            DrawDevices(matrix, sampleOffset, pod, brightness);
        }

        private bool NeedsOccupantImage(Pawn pawn, PawnRenderTree tree)
        {
            // SetAllGraphicsDirty 会清空根节点，其他窗口又可能先一步重建它。
            // 比较引用能覆盖这两种情况。开工、断电与复电均不改变缓存归属。
            if (!ReferenceEquals(imagePawn, pawn) || !ReferenceEquals(imageRoot, tree.rootNode)) return true;

            // 真正的空引用表示本次已判定不显示或取图失败，等换人或外观变化再试。
            // Unity 的 == null 还会匹配被引擎销毁的对象。后者和仅丢失显存的情况都需要补图。
            if (occupantTexture is null) return false;
            return occupantTexture == null || occupantMaterial == null || occupantMesh == null || !occupantTexture.IsCreated();
        }

        /// <summary>
        /// 只在地图绘制时调用。相机忙时不记录本次请求，下帧可重试。
        /// 每次生成缓存时确定人物变换，之后只需提交带有本舱材质的平面。
        /// </summary>
        private void CaptureOccupant(Pawn pawn, PawnRenderTree tree, float canvasWidth)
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
            Vector3 oldPosition = camera.transform.position;
            // 零倍率表示未收到本次相机回调，不能用预设倍率猜测网格在纹理里的位置。
            float actualZoom = 0f;
            Vector3 cameraPosition = default;
            // HAR 等模组可以修改 RenderPawn 的 cameraZoom。原版在返回前还原相机，
            // 因此趁 Camera.Render 正在执行，记录本次正交视野和原点。这里只读取相机，
            // 1.7 此时尚未调用 PawnCacheRenderer.OnPostRender 生成本次人物绘制请求。
            void RecordView(Camera current)
            {
                // 这是全局回调。另一个相机或同一相机嵌套生成的其他肖像都不能覆盖记录。
                if (current != camera || current.targetTexture != occupantTexture) return;
                actualZoom = 1f / current.orthographicSize;
                cameraPosition = current.transform.position;
            }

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
                // 睡眠表情已由角色的渲染树提供。SA 临时替换只包住这次取图。
                using (SSCConversionPodSizedApparel.TryBegin(pawn))
                {
                    // 只订阅这次同步渲染。即使第三方绘制抛错，也要解除全局事件对舱的引用。
                    Camera.onPostRender += RecordView;
                    try
                    {
                        Find.PawnCacheRenderer.RenderPawn(pawn, occupantTexture, Vector3.zero, CaptureZoom, 0f,
                            Rot4.South, renderHeadgear: false, renderClothes: false, portrait: false);
                    }
                    finally
                    {
                        Camera.onPostRender -= RecordView;
                    }
                }

                // RenderPawn 已同步完成。只读这次绘制留下的矩阵，不再触发第二次人物绘制。
                // 非标准渲染树等拿不到身体定位时才读回 RGBA，保留原有的空图检测。
                bool positioned = tree.rootNode != null &&
                    TryFitBody(tree, cameraPosition, actualZoom, out occupantTransform);
                // 仅有整张图的轮廓时分不清头身和附属物。回退时由 BindDevices 提供可调的画布起点。
                if (positioned) MeasureDeviceGuides(tree, cameraPosition, actualZoom);
                if (!positioned && tree.rootNode != null && renderer.TryReadPixels(occupantTexture, out byte[] pixels))
                {
                    positioned = TryFitOccupant(pixels, out occupantTransform,
                        pawn.ageTracker.CurLifeStage.bodyDrawOffset.x, actualZoom, cameraPosition.x);
                }
                // 头身定位和像素回退共用同一裁切步骤。定位成功但没有交集时也只显示
                // 充液舱体，不能改画完整矩形。先记录网格引用，异常时由 finally 统一释放。
                if (positioned)
                {
                    occupantTransform = FitToChamber(occupantTransform, canvasWidth);
                    occupantMesh = new Mesh { name = "SSC conversion pod occupant" };
                    positioned = TryBuildOccupantMesh(occupantMesh, occupantTransform);
                }
                if (!positioned)
                {
                    Log.WarningOnce($"[SSC] No visible occupant image for {pawn} in {this}.", thingIDNumber ^ 0x687345);
                    return;
                }

                // Transparent 将原图 alpha 与网格插值后的 alpha 相乘，原图透明处仍透明。
                // Cutout 会丢弃 alpha 低于 0.5 的像素，使渐隐区重新出现硬边。
                // RenderTexture 属于当前舱，不能把它绑定到共享材质。先保存引用以便异常清理。
                occupantMaterial = new Material(ShaderDatabase.Transparent);
                occupantMaterial.renderQueue = Graphic_SSCConversionPod.OccupantQueue;
                occupantMaterial.mainTexture = occupantTexture;
                occupantMaterial.color = Color.white;
                occupantMotion = new OccupantMotion(thingIDNumber, occupantTransform);
                BindDevices(pawn);
                ready = true;
            }
            catch (Exception ex)
            {
                Log.ErrorOnce($"[SSC] Failed to draw {pawn} in {this}: {ex}", thingIDNumber ^ 0x687346);
            }
            finally
            {
                // 原版在 Render 后还原相机，异常时可能跳过。即使传入零位移，第三方
                // 也可能调整取景位置。先恢复共享相机，再销毁本舱纹理，防止影响下一张肖像。
                camera.targetTexture = null;
                if (!camera.transform.position.Equals(oldPosition)) camera.transform.position = oldPosition;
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

        /// <summary>兼容回退。测量高分辨率人物图，按舱体画布计算相对变换。两者均以左上角为原点。</summary>
        internal static bool TryFitOccupant(ReadOnlySpan<byte> rgba, out Matrix4x4 transform, float bodyOffsetX = 0f,
            float zoom = CaptureZoom, float cameraX = 0f)
        {
            transform = default;
            if (rgba.Length != CaptureSize * CaptureSize * 4) return false;
            if (!float.IsFinite(zoom) || zoom <= 0f) zoom = CaptureZoom;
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
            float scale = Math.Min(DisplayZoom / zoom, Math.Min(MaxWidth / width, MaxHeight / height));
            // GetDrawParms 会叠加成长阶段的 bodyDrawOffset。按本次相机原点抵消水平偏移。
            // 若连这个偏移都不可用，就直接居中可见轮廓，避免把 NaN 写进绘制矩阵。
            // 尾巴、发饰等单侧轮廓不应把脸拖向另一侧。只有附属物会越过玻璃时才最小幅度让位。
            float alignBody = (cameraX - bodyOffsetX) * zoom * CanvasSize * .5f * scale;
            float alignBounds = (CanvasSize * .5f - (left * toCanvas + width * .5f)) * scale;
            float room = Math.Max(0f, (MaxWidth - width * scale) * .5f);
            float dx = float.IsFinite(alignBody) ? Math.Clamp(alignBody, alignBounds - room, alignBounds + room) : alignBounds;
            // 回退时用可见轮廓的纵向中点对齐人物锚点，避免让偏移量随取景倍率变化。
            float dz = (top * toCanvas + height * .5f - CanvasSize * .5f) * scale;
            // 乘在 ChamberMatrix 右侧，沿用舱体的斜率和四向偏移。整个人物位于舱底和前玻璃之间。
            transform = Matrix4x4.Translate(new Vector3(dx / CanvasSize, ChamberLayerStep, dz / CanvasSize + OccupantAnchorZ));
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

        /// <summary>
        /// 人物离舱、外观失效、建筑移除、地图卸载以及取图失败都从这里释放资源。
        /// 同一座舱可能先收到移出通知再随地图释放，清空引用保证重复清理安全。
        /// </summary>
        internal void ClearOccupantImage()
        {
            if (occupantMesh != null) Object.Destroy(occupantMesh);
            if (occupantMaterial != null) Object.Destroy(occupantMaterial);
            if (occupantTexture != null) Object.Destroy(occupantTexture);
            occupantMesh = null;
            occupantMaterial = null;
            occupantTexture = null;
            visorGuide = coverGuide = default;
            // 解除预览必须早于下次绑定。同一乘员重新取图也可能已改变体型或部位锚点。
            deviceEdit = null;
            deviceOwner = default;
            deviceSettings = null;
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
