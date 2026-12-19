using UnityEngine;
using Verse;

namespace SexSlaveCraft
{
    /// <summary>
    /// 保留完整空舱作为定义图，供建造菜单、放置预览、蓝图及未生成的建筑使用。
    /// 只有实际建筑印入地图时改用上下机壳，舱室中间不留下敞开状态的玻璃边缘。
    /// </summary>
    public sealed class Graphic_SSCConversionPod : Graphic_Single
    {
        private const string Folder = "Things/Building/SSC_ConversionPod/";
        // 1.7.5028 的 Cutout 和 Transparent 默认队列都是 2900。机壳和舱底先写深度，
        // 人物、两件装置及各自的灯、气泡、前玻璃依次绘制，均接受深度测试且不写深度。
        // 队列只决定提交顺序，机壳能遮住上下接缝仍靠下方 ChamberLayerStep 的高度差。
        internal const int OccupantQueue = 2901;
        private Graphic shell;
        private Material openChamber;
        private Material filledChamber;
        internal Material Visor { get; private set; }
        internal Material VisorGlow { get; private set; }
        internal Material Cover { get; private set; }
        internal Material CoverGlow { get; private set; }
        internal Material Bubble { get; private set; }
        internal Material FrontGlass { get; private set; }
        internal Material RunningGlow { get; private set; }

        public override void Init(GraphicRequest req)
        {
            base.Init(req);

            // 跟随 GraphicDatabase 在主线程初始化，所有转化舱共享材质。
            // 等机壳、两种舱体和前玻璃全部就绪再启用分层。缺图时回退到完整空舱。
            Texture2D open = ContentFinder<Texture2D>.Get(Folder + "ChamberOpen");
            Texture2D filled = ContentFinder<Texture2D>.Get(Folder + "ChamberFilled");
            Texture2D glass = ContentFinder<Texture2D>.Get(Folder + "ChamberGlass");
            if (open == null || filled == null || glass == null || ContentFinder<Texture2D>.Get(Folder + "Shell") == null)
                return;

            shell = GraphicDatabase.Get<Graphic_Single>(
                Folder + "Shell", req.shader, drawSize, color, colorTwo, data);
            openChamber = MaterialPool.MatFrom(open, req.shader, color, req.renderQueue);
            filledChamber = MaterialPool.MatFrom(filled, req.shader, color, req.renderQueue);
            // 手调后两件装置可能重叠。单件先画外壳再画灯，避免下层灯光穿透上层外壳。
            Visor = DeviceMaterial("Visor", OccupantQueue + 1);
            VisorGlow = DeviceMaterial("VisorGlow", OccupantQueue + 2);
            Cover = DeviceMaterial("Cover", OccupantQueue + 3);
            CoverGlow = DeviceMaterial("CoverGlow", OccupantQueue + 4);
            FrontGlass = MaterialPool.MatFrom(glass, ShaderDatabase.Transparent, Color.white, OccupantQueue + 6);

            // 转化舱与培育舱同属 Biotech。只取气泡纹理，位置和晃动由本舱计算，
            // 避免原版 Fleck 的地图高度和抖动着色器让气泡越过玻璃。
            Texture2D bubble = ContentFinder<Texture2D>.Get("Things/Mote/VatBubble");
            Bubble = bubble == null ? null : MaterialPool.MatFrom(bubble, ShaderDatabase.Transparent, Color.white, OccupantQueue + 5);

            // Glow 与机壳共用 256×256 画布。RGB 区分灯芯、光晕和舱液，alpha 控制各处强度。
            // 用白色共享材质保留原色。泛光缺失时仍可照常显示分层舱体和人物。
            Texture2D glow = ContentFinder<Texture2D>.Get(Folder + "Glow");
            RunningGlow = glow == null ? null : MaterialPool.MatFrom(glow, ShaderDatabase.MoteGlow, Color.white);
        }

        private static Material DeviceMaterial(string name, int queue)
        {
            Texture2D texture = ContentFinder<Texture2D>.Get(Folder + name);
            if (texture == null) return null;

            // 装置覆盖人物网格的一小部分。UV 越界时必须始终采到透明边缘。
            // 远景的低级 mip 会把灯色混进边缘，Clamp 会再把颜色铺满整座舱。
            // 只复制原尺寸这一层。源图可能已压缩或没有 CPU 副本，直接在显存中同格式复制。
            if (texture.mipmapCount > 1)
            {
                var source = texture;
                texture = new Texture2D(source.width, source.height, source.format, false, !source.isDataSRGB)
                {
                    name = "SSC pod " + name
                };
                // 必须先释放空的 CPU 副本。复制后再 Apply 会把显存里的装置图覆盖掉。
                texture.Apply(false, true);
                Graphics.CopyTexture(source, 0, 0, texture, 0, 0);
            }
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            return MaterialPool.MatFrom(texture, ShaderDatabase.Transparent, Color.white, queue);
        }

        public override void Print(SectionLayer layer, Thing thing, float extraRotation)
        {
            // 蓝图和框架也可能引用建筑的图形，不能把它们印成中间镂空的机壳。
            if (thing is Building_SSCConversionPod && shell != null)
                shell.Print(layer, thing, extraRotation);
            else
                base.Print(layer, thing, extraRotation);
        }

        internal Material ChamberFor(bool occupied) => occupied ? filledChamber : openChamber;
    }

    public sealed partial class Building_SSCConversionPod
    {
        // 从后向前依次为舱底、人物与装置、气泡、前玻璃、机壳、运行泛光。各层共用同一斜率。
        private const float ChamberLayerStep = .0005f;

        private const int GlowFadeInTicks = 20;
        private const int GlowFadeOutTicks = 30;

        // 主线程预建。各层独立保留属性块，避免人物或装置的贴图变换影响泛光。
        [StaticConstructorOnStartup]
        private static class PodDrawResources
        {
            internal static readonly MaterialPropertyBlock Effects = new();
            internal static readonly MaterialPropertyBlock Devices = new();
            internal static readonly MaterialPropertyBlock Occupant = new();
        }

        // 每座舱只记最近一次切换的起点和目标。过渡不写存档，读档时等电网恢复后
        // 直接采用首次计时的供电状态，避免把已运行的疗程当作新启动。
        private bool? glowTarget;
        private int glowChangeTick;
        private float glowFrom;

        private void UpdateRunningGlow(bool powered, bool starting = false)
        {
            if (!starting && glowTarget == powered) return;

            // 即便镜头移出地图区域也照常记录切换。气泡需要上一段的供电状态与时长，
            // 泛光反向时需要旧曲线的当前亮度，两者都必须在覆盖 glowChangeTick 和 glowTarget 前读取。
            int now = Find.TickManager.TicksGame;
            RecordBubblePowerChange(now, powered, starting);
            if (starting) glowFrom = 0f;
            else if (glowTarget.HasValue) glowFrom = GlowAt(now, glowTarget.Value);
            else glowFrom = powered ? 1f : 0f;
            glowChangeTick = now;
            glowTarget = powered;
        }

        private float GlowAt(int now, bool lit)
        {
            float target = lit ? 1f : 0f;
            int duration = lit ? GlowFadeInTicks : GlowFadeOutTicks;
            int elapsed = now - glowChangeTick;
            if (elapsed >= duration || glowFrom == target) return target;
            return Mathf.SmoothStep(glowFrom, target, elapsed / (float)duration);
        }

        internal float RunningGlowBrightnessAt(int now)
        {
            // 仅暂停供电保留余光。离舱、换人、完工或撤销立即熄灭，即便弹出受阻也是如此。
            if (plan is not { Running: true, Subject: { } subject } || !ReferenceEquals(Occupant, subject))
                return 0f;
            if (glowTarget.HasValue) return GlowAt(now, glowTarget.Value);
            // 读档后首帧可能早于首次计时。
            return RunningPowered ? 1f : 0f;
        }

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            // 基类负责轮廓和组件；未生成时基类会直接绘制完整的定义图。
            base.DrawAt(drawLoc, flip);
            if (!Spawned || Graphic is not Graphic_SSCConversionPod pod) return;

            // 指派、搬运不关闭舱体。实际入舱才换图，断电或弹出受阻时继续充液。
            // 不保存视觉状态，也不因换人重建地图网格。
            Pawn occupant = Occupant;
            Material chamber = pod.ChamberFor(occupant != null);
            if (chamber == null) return;

            Rot4 rotation = Rotation;
            Vector3 center = drawLoc + pod.DrawOffset(rotation);
            Vector2 size = rotation.IsHorizontal ? pod.drawSize.Rotated() : pod.drawSize;
            Matrix4x4 matrix = ChamberMatrix(center, size);
            Graphics.DrawMesh(MeshPool.plane10, matrix, chamber, 0);
            // 空舱也通知人物层清理残留的缓存。前玻璃只取决于容器，取图失败时仍完整显示玻璃。
            int now = Find.TickManager.TicksGame;
            float brightness = occupant == null ? 0f : RunningGlowBrightnessAt(now);
            // 装置灯、气泡、舱体泛光共用同一帧的亮度。人物取图失败只跳过人物和装置，
            // 单件隐藏或缺少灯图也不影响另一件装置及舱体特效。
            DrawOccupant(occupant, matrix, pod, brightness);
            if (occupant == null) return;

            // 气泡复用亮度变化，但不依赖泛光贴图。任一特效缺图都保留另一层及前玻璃。
            if (brightness > 0f && pod.Bubble != null)
                DrawBubbles(pod.Bubble, matrix, now, brightness);

            // 共用舱底的画布和斜率，只调整世界高度。前玻璃压住人物，机壳仍能遮住接缝。
            matrix.m13 += ChamberLayerStep * 2f;
            Graphics.DrawMesh(MeshPool.plane10, matrix, pod.FrontGlass, 0);

            // 前玻璃低于机壳一层。再抬两层使泛光略高于机壳，灯带不会被机壳深度截去。
            // MoteGlow 保留深度测试，只补画一次，不改地图照明或人物取图缓存。
            if (brightness <= 0f || pod.RunningGlow == null) return;
            matrix.m13 += ChamberLayerStep * 2f;
            if (brightness >= 1f)
            {
                Graphics.DrawMesh(MeshPool.plane10, matrix, pod.RunningGlow, 0);
                return;
            }

            DrawTintedPlane(matrix, pod.RunningGlow, new Color(1f, 1f, 1f, brightness));
        }

        // DrawMesh 提交时复制属性块。每次完整覆盖颜色，气泡和渐变泛光均不修改共享材质。
        private static void DrawTintedPlane(Matrix4x4 matrix, Material material, Color tint)
        {
            var effectProperties = PodDrawResources.Effects;
            effectProperties.SetColor(ShaderPropertyIDs.Color, tint);
            Graphics.DrawMesh(MeshPool.plane10, matrix, material, 0, null, 0, effectProperties);
        }

        // 气泡与人物浮动按种子、参数编号独立取值。取高 24 位保证转换后仍小于 1，不推进游戏随机序列。
        private static float VisualRandom(uint seed, uint channel)
        {
            unchecked
            {
                uint v = seed ^ channel * 0x632be59bu;
                v = (v ^ (v >> 16)) * 0x7feb352du;
                v = (v ^ (v >> 15)) * 0x846ca68bu;
                return ((v ^ (v >> 16)) >> 8) * (1f / 16777216f);
            }
        }

        private static Matrix4x4 ChamberMatrix(Vector3 center, Vector2 size)
        {
            // 与 Printer_Plane 的斜面平行，在机壳下留出人物和前玻璃的深度。
            // 接缝有少量重叠，靠机壳的 Cutout 深度遮挡收口，缩放时不露出地面。
            const float topLift = 0.01f;

            // plane10 的局部 z 为 [-0.5, 0.5]。只修改本次矩阵，不改共享网格；
            // m12 将局部 z 映射到高度，抬升量不随 drawSize 变化。
            center.y += topLift * 0.5f - ChamberLayerStep * 3f;
            Matrix4x4 matrix = Matrix4x4.Translate(center);
            matrix.m00 = size.x;
            matrix.m22 = size.y;
            matrix.m12 = topLift;
            return matrix;
        }
    }
}
