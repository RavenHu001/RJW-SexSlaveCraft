using RimWorld;
using Verse;

// AI 辅助生成
namespace SexSlaveCraft
{
    /// <summary>共享局部凝胶化的部位判定和临时过程的结算资格。各入口自行检查研究、身份和全身状态。</summary>
    internal static class GelatinizationProcessUtility
    {
        internal const string Arm = "Hediff_GelatinizedArm";
        internal const string Leg = "Hediff_GelatinizedLeg";

        // 双标签肢体沿用普通手术的手臂优先顺序。无标签时由调用方决定是否保留旧手术的兜底。
        internal static string PermanentDefName(BodyPartRecord part)
        {
            var tags = part?.def?.tags;
            if (tags?.Contains(BodyPartTagDefOf.ManipulationLimbCore) == true) return Arm;
            return tags?.Contains(BodyPartTagDefOf.MovingLimbCore) == true ? Leg : null;
        }

        internal static bool IsLimb(BodyPartRecord part) => PermanentDefName(part) != null;

        // 这两种永久状态继承 HediffWithComps，原版的义肢查询无法识别。
        internal static bool IsPermanentLimbGel(Hediff hediff) => hediff?.def?.defName is Arm or Leg;

        internal static Hediff FindLocalProcess(HediffSet health, BodyPartRecord part) =>
            health.hediffs.Find(h => h.Part == part && h is Hediff_GelatinizationTemporary);

        /// <summary>确认这一具体过程仍附着于活着的角色；同角色的新过程不能让旧组件重新生效。</summary>
        public static bool IsActive(Hediff process)
        {
            // RemoveHediff 不会清空 process.pawn，故仅判断角色存在或存活不足以判定过程有效。
            // 按对象检查健康列表中的成员身份，防止同角色后来新增同名 Hediff 时误认旧过程仍在运行。
            return process?.pawn?.health?.hediffSet != null
                && !process.pawn.Dead
                && process.pawn.health.hediffSet.hediffs.Contains(process);
        }

        /// <summary>领取成功或失败结算资格；返回 false 时调用方必须跳过后续结果处理。</summary>
        public static bool TryComplete(Hediff process)
        {
            // 自然扫描、开发按钮和同轮剩余组件共用此入口；已移除或死亡的过程不能再次领取资格。
            if (!IsActive(process)) return false;
            // 游戏主线程同步执行移除，随后其他组件便能通过 IsActive 看到过程已经结束。
            // 调用方须在此之后才添加义肢或销毁身体；不引入额外完成字段及存档迁移。
            process.pawn.health.RemoveHediff(process);
            return true;
        }
    }
}
