// AI 辅助生成
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace SexSlaveCraft
{
    /// <summary>
    /// 在 FA 为角色创建整组节点后、原版把它们装入渲染树前设置休眠表现。
    /// 舱内取图和普通肖像共用此树。树失效后副本随之释放，不改角色持有的控制器或动画队列。
    /// </summary>
    [HarmonyPatch]
    internal static class SSCConversionPodSleepFace
    {
        private static readonly Type Part = AccessTools.TypeByName("FacialAnimation.NLFacialAnimationPartNode");
        private static readonly Type Master = Part?.Assembly.GetType("FacialAnimation.NLFacialAnimationMasterNode");
        private static readonly FieldInfo Controller = Part?.GetField("controller");
        private static readonly FieldInfo Layer = Part?.GetField("layerType");
        private static readonly Func<object, object> Copy = typeof(object)
            .GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic)
            .CreateDelegate<Func<object, object>>();

        // FA 可以把脸底和睫毛分别交给子节点。睫毛定位眼线，脸底量宽，不能把皮肤遮罩、
        // 眉毛或头发合进轮廓。未加载 FA 时也不要求原版节点提供这些字段。
        private static bool IsBasicPart(PawnRenderNode node, string controller) =>
            Part?.IsInstanceOfType(node) == true && Controller?.GetValue(node)?.GetType().Name == controller
            && Layer?.GetValue(node)?.ToString() == "Basic";

        internal static bool IsLidSource(PawnRenderNode node) => IsBasicPart(node, "LidControllerComp");
        internal static bool IsFaceSource(PawnRenderNode node) => IsBasicPart(node, "HeadControllerComp");

        // FA 是可选依赖。Harmony 会把空的目标集合当作缺失目标，必须在解析补丁前主动跳过。
        private static bool Prepare() => TargetMethod() != null;

        private static MethodBase TargetMethod()
        {
            if (Controller == null || Master == null) return null;
            // 限定为 FA 自己声明的实现。若更新后移除了重写，绝不能退到 ThingComp
            // 基类，把其他所有组件的节点列表也交给这个补丁。
            Type comp = Part.Assembly.GetType("FacialAnimation.DrawFaceGraphicsComp");
            MethodInfo method = comp?.GetMethod("CompRenderNodes", BindingFlags.Instance | BindingFlags.Public
                | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
            return method?.ReturnType == typeof(List<PawnRenderNode>) ? method : null;
        }

        [HarmonyPostfix]
        private static void Postfix(ThingComp __instance, List<PawnRenderNode> __result)
        {
            // FA 每次建树都新建列表，并先初始化各个部件。此时还没有缓存五官图形，
            // 可以一次性替换节点引用。谁先发起绘制（头像栏、窗口、舱体）都得到相同的表情。
            // 不改 portrait、衣帽等绘制参数，SA 的可见性处理仍只包围舱内的单次离屏绘制。
            if (__result == null || __instance.parent is not Pawn pawn ||
                !SSCConversionPodSleepUtility.IsSleeping(pawn)) return;
            try
            {
                Apply(__result);
            }
            catch (Exception ex)
            {
                Log.WarningOnce($"[SSC] Pod sleep face unavailable, keeping normal appearance: {ex}", 0x53435046);
            }
        }

        private static void Apply(List<PawnRenderNode> nodes)
        {
            Type defType = Part.Assembly.GetType("FacialAnimation.FaceAnimationDef");
            if (defType == null) return;
            // 读取实际加载的 LayDown 基础帧。眨眼和偶发张嘴属于独立动画，不适合固定在缓存里。
            Def animation = GenDefDatabase.GetDef(defType, "laydown", errorOnFail: false);
            if (animation == null || defType.GetMethod("GetSequentialAnimationFrames")?.Invoke(animation, null)
                is not IList { Count: > 0 } frames) return;
            object frame = frames[0];
            Def Shape(string name) => frame.GetType().GetField(name)?.GetValue(frame) as Def;
            Def lid = Shape("lidShapeDef");
            if (lid == null || lid.GetType().GetField("disableEyeball")?.GetValue(lid) is not true) return;

            // 同一部件的多层节点共用控制器。例如左右瞳孔和高光层持有同一个眼球控制器。
            // 每个原件只复制一次，沿用它已初始化的种族资源。只改副本的形状和独立的
            // 眼球可见性表，避免离舱后角色身上的 Comp 仍保留休眠表情。
            var replacements = new Dictionary<object, object>();
            bool hasLid = false;
            foreach (PawnRenderNode node in nodes)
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
                        if (visibility?.GetValue(original) is not IDictionary live) return;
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
                        if (setShape == null) return;
                        replacement = Copy(original);
                        setShape.Invoke(replacement, new object[] { shape });
                        // SetShape 对当前种族不支持的形状会直接忽略。只有真正闭眼后才隐藏眼球。
                        if (ReferenceEquals(shape, lid))
                        {
                            if (!ReferenceEquals(AccessTools.Field(type, "Shape")?.GetValue(replacement), lid)) return;
                            hasLid = true;
                        }
                    }
                    replacements.Add(original, replacement);
                }
            }

            // 先备齐所有副本再接管节点。缺少眼睑时连主节点也原样保留。
            if (!hasLid) return;
            foreach (PawnRenderNode node in nodes)
            {
                if (Part.IsInstanceOfType(node) && Controller.GetValue(node) is object original
                    && replacements.TryGetValue(original, out object replacement))
                    Controller.SetValue(node, replacement);
            }
            // 主节点在 PreDraw 推进普通动画。只对这棵休眠树略去它，离舱重新建树时 FA
            // 会自然生成新的主节点和正常五官，无需还原旧任务或等待下一次 CompTick。
            nodes.RemoveAll(Master.IsInstanceOfType);
        }
    }
}
