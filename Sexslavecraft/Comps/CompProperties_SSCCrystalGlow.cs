// AI 辅助生成：不可旋转的结晶设施共用泛光绘制，亮灭条件仍由各自组件决定。
using RimWorld;
using UnityEngine;
using Verse;

namespace SexSlaveCraft
{
    /// <summary>
    /// 照灯和冥想雕饰都是单格、不可旋转的静态建筑。MapMeshAndRealTime 让原版照常
    /// 将底图印进地图网格，组件在 PostDraw 里只补画亮起的部分，不重复绘制建筑。
    /// 此处只负责画面，房间照明和设施覆盖由各自的逻辑维护。
    /// </summary>
    public abstract class CompProperties_SSCCrystalGlow : CompProperties
    {
        // 单独的白色泛光图，Alpha 表示各处的发光强度。建材遮罩 _m 只供底图使用。
        public GraphicData glowGraphic;
        private Mesh glowMesh;

        [StaticConstructorOnStartup]
        private static class GlowResources
        {
            internal static readonly MaterialPropertyBlock Properties = new();
        }

        /// <param name="parent">提供绘制中心及偏移方向，建材颜色不参与泛光。</param>
        /// <param name="brightness">调用方计算的亮度比例。1 表示使用 XML 配置的原始强度。</param>
        internal void DrawGlow(Thing parent, float brightness)
        {
            // 熄灭时连 Graphic 也不解析。某个 Def 首次发光时才创建网格，之后由同类实例复用。
            if (brightness <= 0f || glowGraphic?.Graphic is not Graphic graphic)
                return;

            // MoteGlow 做加色混合。保留贴图内外的强度分布，只缩放本次绘制的整体 Alpha。
            // 每次从原材质取色并覆盖属性块，避免一座雕饰的渐灭改变其他实例的亮度。
            Material material = graphic.MatSingle;
            Color color = material.color;
            color.a *= brightness;
            var glowProperties = GlowResources.Properties;
            glowProperties.SetColor(ShaderPropertyIDs.Color, color);

            Vector3 center = parent.TrueCenter() + graphic.DrawOffset(parent.Rotation);
            glowMesh ??= CreateGlowMesh(glowGraphic.drawSize);
            Graphics.DrawMesh(glowMesh, Matrix4x4.Translate(center), material, 0, null, 0, glowProperties);
        }

        private static Mesh CreateGlowMesh(Vector2 size)
        {
            float halfWidth = size.x * .5f;
            float halfHeight = size.y * .5f;
            // 原版 Printer_Plane 把底图的上边沿抬高 0.01。若泛光用水平面，
            // 上半部会落到底图后面，深度测试会截掉这部分光晕。
            // 两张图都抬高 0.01，但泛光高 1.25 格，斜率略小。在底图上沿相差
            // 0.01 × (1 - (0.5 + 0.5 / 1.25)) = 0.001 格。XML 的 0.0013 偏移
            // 补足这段差值并留少量余量，同时保留人物遮挡。改 drawSize 时需一并核算。
            const float topAltitudeBias = .01f;
            var mesh = new Mesh
            {
                name = "SSC crystal halo",
                vertices = new[]
                {
                    new Vector3(-halfWidth, 0f, -halfHeight),
                    new Vector3(-halfWidth, topAltitudeBias, halfHeight),
                    new Vector3(halfWidth, topAltitudeBias, halfHeight),
                    new Vector3(halfWidth, 0f, -halfHeight)
                },
                uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right },
                colors = new[] { Color.white, Color.white, Color.white, Color.white }
            };
            mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
