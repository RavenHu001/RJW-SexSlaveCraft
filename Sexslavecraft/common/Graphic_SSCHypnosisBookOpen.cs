// AI 辅助生成
using UnityEngine;
using Verse;

namespace SexSlaveCraft
{
    [StaticConstructorOnStartup]
    public sealed class Graphic_SSCHypnosisBookOpen : Graphic_Multi
    {
        private const float HaloHalfWidth = 0.70f;
        private const float HaloHalfHeight = 0.62f;
        private const float HaloDepthOffset = 0.001f;

        private static readonly Mesh HaloMesh = CreateHaloMesh();
        private static readonly Material HaloMaterial = new Material(ShaderDatabase.MoteGlow)
        {
            name = "SSC hypnosis book halo",
            mainTexture = ContentFinder<Texture2D>.Get("Things/Mote/BrightFlash"),
            color = new Color(0.85f, 0.20f, 1f, 0.50f)
        };

        protected override void DrawMeshInt(Mesh mesh, Vector3 loc, Quaternion quat, Material mat)
        {
            base.DrawMeshInt(mesh, loc, quat, mat);

            loc.y = Mathf.Max(loc.y, AltitudeLayer.MoteOverhead.AltitudeFor()) + HaloDepthOffset;
            Graphics.DrawMesh(HaloMesh, loc, quat, HaloMaterial, 0);
        }

        private static Mesh CreateHaloMesh()
        {
            var mesh = new Mesh
            {
                name = "SSC hypnosis book halo quad",
                vertices = new[]
                {
                    new Vector3(-HaloHalfWidth, 0f, -HaloHalfHeight),
                    new Vector3(-HaloHalfWidth, 0f, HaloHalfHeight),
                    new Vector3(HaloHalfWidth, 0f, HaloHalfHeight),
                    new Vector3(HaloHalfWidth, 0f, -HaloHalfHeight)
                },
                uv = new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) },
                colors = new[] { Color.white, Color.white, Color.white, Color.white }
            };
            mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
