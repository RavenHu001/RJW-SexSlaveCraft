// AI 辅助生成：短鞭的临时视觉姿态；不修改冷却、命中、伤害或施药结算。
using Verse;

namespace SexSlaveCraft
{
    internal enum SSCPnaWhipPose { Idle, Attack, Recovery }

    internal static class SSCPnaWhipPoseUtility
    {
        internal const string WeaponDefName = "SSC_Weapon_PnaShortWhip";
        internal const string SilkWeaponDefName = "SSC_Weapon_PnaSilkWhip";
        internal const int AttackTicks = 6;
        internal const int RecoveryTicks = 12;
        internal const int LifetimeTicks = AttackTicks + RecoveryTicks;

        // 两代鞭子只共享视觉入口；不以此替代各自的伤害／投送类型识别。
        internal static bool IsSilkWhip(Thing weapon) => weapon?.def?.defName == SilkWeaponDefName;
        internal static bool IsWhip(Thing weapon) => weapon?.def?.defName == WeaponDefName || IsSilkWhip(weapon);

        // 主手持鞭时，普通柄击或拳击也触发姿态。打空不显示残影。
        internal static void Begin(Thing weapon, Pawn pawn, bool hit)
        {
            if (IsWhip(weapon)) SSCPnaWeaponVisualState.Begin(weapon, pawn, hit);
        }

        // 同一次绘制只查一次动作。非当前地图仍可查询姿态，但不产生可见的命中残影。
        internal static SSCPnaWhipPose GetPose(Thing weapon, out int hitAge)
        {
            int age = SSCPnaWeaponVisualState.Age(weapon, LifetimeTicks, out bool visibleHit);
            hitAge = visibleHit ? age : -1;
            if (age < 0) return SSCPnaWhipPose.Idle;
            return age < AttackTicks ? SSCPnaWhipPose.Attack : SSCPnaWhipPose.Recovery;
        }
    }
}
