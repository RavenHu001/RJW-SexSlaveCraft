// AI 辅助生成：命中后的定时矛尖泛光，不改变原版动画、伤害或药效。
using System;
using Verse;

namespace SexSlaveCraft
{
    internal static class SSCPnaSpearGlowUtility
    {
        internal const string WeaponDefName = "SSC_Weapon_PnaSpikeStaff";
        // 按 60 tick/s：满亮 0.3 秒，再淡出 0.5 秒。允许原版收回后继续跟随矛尖。
        internal const int HoldTicks = 18;
        internal const int FadeTicks = 30;
        internal const int LifetimeTicks = HoldTicks + FadeTicks;

        // 刺空由 Verb 在出手前清理，只有专用刺击接触才启动，完全挡甲也算接触。
        internal static void Begin(Thing weapon, Pawn pawn)
        {
            if (weapon?.def?.defName == WeaponDefName && pawn?.Drawer != null)
                SSCPnaWeaponVisualState.Begin(weapon, pawn, hit: true);
        }

        internal static float GetAlpha(Thing weapon)
        {
            if (weapon?.def?.defName != WeaponDefName) return 0f;
            int age = SSCPnaWeaponVisualState.Age(weapon, LifetimeTicks, out _);
            return age < 0 ? 0f : Math.Min(1f, (LifetimeTicks - age) / (float)FadeTicks);
        }
    }
}
