// AI 辅助生成
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace SexSlaveCraft
{
    /// <summary>
    /// 只在转化舱调用 RenderPawn 的同步区间内显示 Nals Facial Animation 的睡眠表情。
    /// FA 的 PlayTemporaryAnimation 会取消已有临时动画，且主节点在取材质后才更新动画，
    /// 因此在取图前为当前角色的五官节点准备副本，保留原控制器、任务和动画队列。
    /// </summary>
    internal sealed class SSCConversionPodSleepFace : IDisposable
    {
        private static readonly Type Part = AccessTools.TypeByName("FacialAnimation.NLFacialAnimationPartNode");
        private static readonly FieldInfo Controller = Part?.GetField("controller");
        private static readonly FieldInfo Primary = AccessTools.Field(typeof(PawnRenderNode), "primaryGraphic");
        private static readonly Func<object, object> Copy = typeof(object)
            .GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic)
            .CreateDelegate<Func<object, object>>();

        private readonly List<(PawnRenderNode node, object original, Graphic graphic)> originals = new();

        internal static SSCConversionPodSleepFace TryBegin(Pawn pawn)
        {
            if (Part == null) return null;
            SSCConversionPodSleepFace scope = null;
            try
            {
                // 读档后首次取图时渲染树可能还未生成。走原版初始化，让 FA 自己决定该种族
                // 有没有五官节点、使用哪一套贴图，未启用 FA 的角色直接保留原外观。
                PawnRenderer renderer = pawn.Drawer.renderer;
                renderer.EnsureGraphicsInitialized();
                if (!renderer.renderTree.TryGetNodeByTag(PawnRenderNodeTagDefOf.Head, out var head)
                    || head.children == null || !Array.Exists(head.children, Part.IsInstanceOfType)) return null;

                scope = new SSCConversionPodSleepFace();
                if (scope.Apply(head.children)) return scope;
            }
            catch (Exception ex)
            {
                Log.WarningOnce($"[SSC] Pod sleep face unavailable, keeping normal appearance: {ex}", 0x53435046);
            }
            // 其他版本或兼容补丁缺少睡眠帧时，不能只隐藏眼球而没有合眼贴图。
            scope?.Dispose();
            return null;
        }

        private bool Apply(PawnRenderNode[] children)
        {
            if (Controller == null || Primary == null) return false;
            Type defType = Part.Assembly.GetType("FacialAnimation.FaceAnimationDef");
            if (defType == null) return false;
            // 读取实际加载的 LayDown 基础帧。眨眼和偶发张嘴属于独立动画，不适合固定在缓存里。
            Def animation = GenDefDatabase.GetDef(defType, "laydown", errorOnFail: false);
            if (animation == null || defType.GetMethod("GetSequentialAnimationFrames")?.Invoke(animation, null)
                is not IList { Count: > 0 } frames) return false;
            object frame = frames[0];
            Def Shape(string name) => frame.GetType().GetField(name)?.GetValue(frame) as Def;
            Def lid = Shape("lidShapeDef");
            if (lid == null || lid.GetType().GetField("disableEyeball")?.GetValue(lid) is not true) return false;

            // 多层眼睑、左右瞳孔和高光共用控制器。每个控制器只复制一次，继续复用种族贴图和偏移。
            var replacements = new Dictionary<object, object>();
            bool hasLid = false;
            foreach (PawnRenderNode node in children)
            {
                if (!Part.IsInstanceOfType(node)) continue;
                object original = Controller.GetValue(node);
                if (original == null) continue;
                if (!replacements.TryGetValue(original, out object replacement))
                {
                    Type type = original.GetType();
                    if (type.Name == "EyeballControllerComp")
                    {
                        // 浅拷贝后不能直接调 SetVisible，否则会写到角色原有的字典里。
                        // 给副本单独分配全关闭的可见性表，涵盖左右眼、遮盖及所有高光层。
                        FieldInfo visibility = AccessTools.Field(type, "visibleDict");
                        if (visibility?.GetValue(original) is not IDictionary live) return false;
                        var hidden = (IDictionary)Activator.CreateInstance(visibility.FieldType);
                        foreach (object layer in live.Keys) hidden.Add(layer, false);
                        replacement = Copy(original);
                        visibility.SetValue(replacement, hidden);
                    }
                    else
                    {
                        Def shape = type.Name switch
                        {
                            "LidControllerComp" => lid,
                            "BrowControllerComp" => Shape("browShapeDef"),
                            "MouthControllerComp" => Shape("mouthShapeDef"),
                            _ => null
                        };
                        if (shape == null) continue;
                        MethodInfo setShape = type.GetMethod("SetShape", new[] { shape.GetType() });
                        if (setShape == null) return false;
                        replacement = Copy(original);
                        setShape.Invoke(replacement, new object[] { shape });
                        if (ReferenceEquals(shape, lid)) hasLid = true;
                    }
                    replacements.Add(original, replacement);
                }
                originals.Add((node, original, node.PrimaryGraphic));
                Controller.SetValue(node, replacement);
            }
            return hasLid;
        }

        public void Dispose()
        {
            // FA 的 GraphicFor 会把当前表情写回节点。同步恢复引用，并让下次正常绘制
            // 重新请求这些节点的材质。保留整棵树的根节点，避免转化舱重复生成同一张人物图。
            foreach (var (node, original, graphic) in originals)
            {
                Controller.SetValue(node, original);
                Primary.SetValue(node, graphic);
                node.requestRecache = true;
            }
            originals.Clear();
        }
    }
}
