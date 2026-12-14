using System;
using UnityEngine;
using Verse;

namespace SexSlaveCraft
{
    public sealed partial class Building_SSCConversionPod
    {
        // 空舱底图使用 Cutout（2900），预留 2901 给舱内人物。覆盖图在两者之后、
        // 地图光照（3100）之前混合，休眠时仍随环境明暗变化。
        private const int FluidOverlayQueue = 2902;

        // ContentFinder 和 MaterialPool 需要在主线程访问。首次绘制有人舱时才读取
        // 液色、液面和玻璃反光合成的这一张图，不在建筑构造、读档或并行预绘制时加载。
        // Lazy 也会保留缺图时的 null，避免每帧重新查找。补入贴图后需重启游戏。
        private static readonly Lazy<Material> FluidOverlay = new(() =>
        {
            Texture2D texture = ContentFinder<Texture2D>.Get(
                "Things/Building/SSC_ConversionPod/FluidOverlay", reportFailure: false);
            if (texture == null) return null;

            // 保留原图的颜色和逐像素透明度。池中材质由所有舱体共享，单舱调色时
            // 应使用绘制属性块，不能直接修改材质或在移除某座舱时销毁它。
            return MaterialPool.MatFrom(texture, ShaderDatabase.Transparent, Color.white, FluidOverlayQueue);
        });

        /// <summary>
        /// 在地图静态底图上补画液体与玻璃。每次绘制直接读取容器，入舱、出舱和
        /// 读档都不需要另存充液标记，也无需为人员变动重建地图网格。
        /// </summary>
        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            // MapMeshAndRealTime 已把空舱印入地图。保留基类对轮廓和建筑组件的绘制。
            base.DrawAt(drawLoc, flip);

            // selectedPawn 只代表指派，搬运途中也可能有值。只有实际入舱才充液。
            // 休眠时 Working 为假，断电时 RunningPowered 为假，两种情况均保留液位。
            if (Occupant == null) return;

            Material overlay = FluidOverlay.Value;
            if (overlay == null) return;

            // 与 Graphic.Print 对齐。XML 已禁用旋转和镜像，东西向仍按原版规则
            // 交换画布宽高。drawLoc 尚未计入贴图偏移，底座的定位偏移只加一次。
            Graphic shell = Graphic;
            Rot4 rotation = Rotation;
            Vector3 center = drawLoc + shell.DrawOffset(rotation);
            Vector2 size = rotation.IsHorizontal ? shell.drawSize.Rotated() : shell.drawSize;
            Graphics.DrawMesh(MeshPool.plane10, FluidOverlayMatrix(center, size), overlay, 0);
        }

        /// <summary>
        /// 只变换本次提交的单位平面，不改写 MeshPool 中共享的顶点和 UV。
        /// </summary>
        private static Matrix4x4 FluidOverlayMatrix(Vector3 center, Vector2 size)
        {
            // Printer_Plane.PrintPlane 将上沿抬高 0.01 格。透明材质仍参与深度测试，
            // 仅调整绘制队列无法防止水平覆盖图的上半部被倾斜底图截断。
            const float topLift = 0.01f;
            const float clearance = 0.001f;

            // plane10 的局部 z 为 [-0.5, 0.5]。m12 将局部 z 映射到世界高度 y，
            // 加上中心的半个高差后，下沿和上沿都恰好高出底图 clearance。
            // 宽高只缩放 x、z，避免改 drawSize 时连同原版固定的高差一起缩放。
            center.y += topLift * 0.5f + clearance;
            Matrix4x4 matrix = Matrix4x4.Translate(center);
            matrix.m00 = size.x;
            matrix.m22 = size.y;
            matrix.m12 = topLift;
            return matrix;
        }
    }
}
