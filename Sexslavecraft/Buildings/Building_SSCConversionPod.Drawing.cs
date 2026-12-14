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
        // 人物和前玻璃仍接受深度测试，但不写深度。两层分开排序，确保玻璃最后混合。
        // 队列只决定提交顺序，机壳能遮住上下接缝仍靠下方 ChamberLayerStep 的高度差。
        internal const int OccupantQueue = 2901;
        private Graphic shell;
        private Material openChamber;
        private Material filledChamber;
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
            FrontGlass = MaterialPool.MatFrom(glass, ShaderDatabase.Transparent, Color.white, OccupantQueue + 1);

            // Glow 与机壳共用 256×256 画布。RGB 区分灯芯、光晕和舱液，alpha 控制各处强度。
            // 用白色共享材质保留原色。泛光缺失时仍可照常显示分层舱体和人物。
            Texture2D glow = ContentFinder<Texture2D>.Get(Folder + "Glow");
            RunningGlow = glow == null ? null : MaterialPool.MatFrom(glow, ShaderDatabase.MoteGlow, Color.white);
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
        // 从后向前依次为舱底、人物、前玻璃、机壳、运行泛光。各层共用同一斜率。
        private const float ChamberLayerStep = .0005f;

        // PNA 已在启动时扣除，库存清零不影响运行。出舱受阻时 Working 仍可能为真，
        // 但疗程已停止。与有效工时共用供电判定，断电、EMP 和耀斑都立即熄灭。
        internal bool RunningGlowActive => plan is { Running: true, Subject: { } subject }
            && ReferenceEquals(Occupant, subject) && RunningPowered;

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
            DrawOccupant(occupant, matrix);
            if (occupant == null) return;

            // 共用舱底的画布和斜率，只调整世界高度。前玻璃压住人物，机壳仍能遮住接缝。
            matrix.m13 += ChamberLayerStep * 2f;
            Graphics.DrawMesh(MeshPool.plane10, matrix, pod.FrontGlass, 0);

            // 前玻璃低于机壳一层。再抬两层使泛光略高于机壳，灯带不会被机壳深度截去。
            // MoteGlow 保留深度测试，只补画一次，不改地图照明或人物取图缓存。
            if (!RunningGlowActive || pod.RunningGlow == null) return;
            matrix.m13 += ChamberLayerStep * 2f;
            Graphics.DrawMesh(MeshPool.plane10, matrix, pod.RunningGlow, 0);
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
