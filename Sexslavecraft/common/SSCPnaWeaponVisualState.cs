// AI 辅助生成：短矛和两代鞭子共用持械动作时钟，只在出手、卸装和绘制阶段访问。
using System.Runtime.CompilerServices;
using Verse;

namespace SexSlaveCraft
{
    internal sealed class SSCPnaWeaponVisualState
    {
        private static readonly ConditionalWeakTable<Thing, SSCPnaWeaponVisualState> Active = new();
        private readonly System.WeakReference<Pawn> owner;
        private readonly System.WeakReference<Map> map;
        private readonly System.WeakReference<TickManager> clock;
        // 以出手时间为起点，绘制时按差值求姿态和亮度。无需在所有角色的回位更新中查找武器，
        // 也不会因同一帧多次绘制或角色受击导致的额外位移而延长特效。
        private readonly int startTick;
        private readonly string weaponName;
        private readonly bool hit;

        private SSCPnaWeaponVisualState(Thing weapon, Pawn pawn, TickManager timer, bool hit)
        {
            owner = new System.WeakReference<Pawn>(pawn);
            map = new System.WeakReference<Map>(pawn.Map);
            clock = new System.WeakReference<TickManager>(timer);
            startTick = timer.TicksGame;
            weaponName = weapon.def.defName;
            this.hit = hit;
        }

        internal static void Clear(Thing weapon)
        {
            if (weapon != null) Active.Remove(weapon);
        }

        internal static void Begin(Thing weapon, Pawn pawn, bool hit)
        {
            Clear(weapon);
            if (weapon?.def == null || weapon.Destroyed || Scribe.mode != LoadSaveMode.Inactive ||
                pawn == null || pawn.Dead || pawn.Destroyed || !pawn.Spawned || pawn.Map == null ||
                pawn.equipment?.Primary != weapon || Find.TickManager == null) return;
            Active.Add(weapon, new SSCPnaWeaponVisualState(weapon, pawn, Find.TickManager, hit));
        }

        // 暂停时不推进。换档、换持有者、换地图或时钟回退时丢弃旧动作。
        internal static int Age(Thing weapon, int lifetime, out bool visibleHit)
        {
            visibleHit = false;
            if (weapon == null || !Active.TryGetValue(weapon, out var state)) return -1;
            if (!weapon.Destroyed && weapon.def?.defName == state.weaponName && Scribe.mode == LoadSaveMode.Inactive &&
                state.owner.TryGetTarget(out var pawn) && !pawn.Destroyed && !pawn.Dead && pawn.Spawned &&
                pawn.equipment?.Primary == weapon && state.map.TryGetTarget(out var map) && pawn.Map == map &&
                state.clock.TryGetTarget(out var timer) && timer == Find.TickManager)
            {
                long elapsed = (long)timer.TicksGame - state.startTick;
                if (elapsed >= 0 && elapsed < lifetime)
                {
                    visibleHit = state.hit && map == Find.CurrentMap;
                    return (int)elapsed;
                }
            }
            Clear(weapon);
            return -1;
        }
    }
}
