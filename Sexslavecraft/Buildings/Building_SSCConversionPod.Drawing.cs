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
        private Graphic shell;
        private Material openChamber;
        private Material filledChamber;

        public override void Init(GraphicRequest req)
        {
            base.Init(req);

            // 跟随 GraphicDatabase 在主线程初始化，所有转化舱共享材质。
            // 三张图必须配套。缺图时仍按完整空舱显示，避免地图上只剩上下机壳。
            Texture2D open = ContentFinder<Texture2D>.Get(Folder + "ChamberOpen");
            Texture2D filled = ContentFinder<Texture2D>.Get(Folder + "ChamberFilled");
            if (open == null || filled == null || ContentFinder<Texture2D>.Get(Folder + "Shell") == null)
                return;

            shell = GraphicDatabase.Get<Graphic_Single>(
                Folder + "Shell", req.shader, drawSize, color, colorTwo, data);
            openChamber = MaterialPool.MatFrom(open, req.shader, color, req.renderQueue);
            filledChamber = MaterialPool.MatFrom(filled, req.shader, color, req.renderQueue);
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
        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            // 基类负责轮廓和组件；未生成时基类会直接绘制完整的定义图。
            base.DrawAt(drawLoc, flip);
            if (!Spawned || Graphic is not Graphic_SSCConversionPod pod) return;

            // 指派、搬运不关闭舱体。实际入舱才换图，断电或弹出受阻时继续充液。
            // 每次只提交其中一种舱体，不保存状态，也不因换人重建地图网格。
            Material chamber = pod.ChamberFor(Occupant != null);
            if (chamber == null) return;

            Rot4 rotation = Rotation;
            Vector3 center = drawLoc + pod.DrawOffset(rotation);
            Vector2 size = rotation.IsHorizontal ? pod.drawSize.Rotated() : pod.drawSize;
            Graphics.DrawMesh(MeshPool.plane10, ChamberMatrix(center, size), chamber, 0);
        }

        private static Matrix4x4 ChamberMatrix(Vector3 center, Vector2 size)
        {
            // 与 Printer_Plane 的斜面平行，整张舱体比机壳低 0.001 格。
            // 接缝有少量重叠，靠机壳的 Cutout 深度遮挡收口，缩放时不露出地面。
            const float topLift = 0.01f;
            const float inset = 0.001f;

            // plane10 的局部 z 为 [-0.5, 0.5]。只修改本次矩阵，不改共享网格；
            // m12 将局部 z 映射到高度，抬升量不随 drawSize 变化。
            center.y += topLift * 0.5f - inset;
            Matrix4x4 matrix = Matrix4x4.Translate(center);
            matrix.m00 = size.x;
            matrix.m22 = size.y;
            matrix.m12 = topLift;
            return matrix;
        }
    }
}
