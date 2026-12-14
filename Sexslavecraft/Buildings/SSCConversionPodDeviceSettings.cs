// AI 辅助生成
using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace SexSlaveCraft
{
    // 保存玩家相对于自动定位的修正。高度按 256 像素的舱体画布计，正值向上。
    // 隐藏时仍保留尺寸和高度，重新显示时可以接着调。
    internal readonly record struct PodDeviceAdjustment(int Percent, int Lift, bool Hidden)
    {
        internal const int MinPercent = 10, MaxPercent = 300, MaxLift = 128;
        internal static readonly PodDeviceAdjustment Auto = new(100, 0, false);

        internal PodDeviceAdjustment Clamped => new(Math.Clamp(Percent, MinPercent, MaxPercent),
            Math.Clamp(Lift, -MaxLift, MaxLift), Hidden);
    }

    internal readonly record struct PodDeviceLayout(PodDeviceAdjustment Visor, PodDeviceAdjustment Cover)
    {
        internal static readonly PodDeviceLayout Auto = new(PodDeviceAdjustment.Auto, PodDeviceAdjustment.Auto);
    }

    // 个人设置跟随角色身体换舱。种族和体型只用于共享默认值，不使用可变的名称或语言标签。
    internal readonly record struct PodDeviceOwner(int Id, ThingDef Race, BodyTypeDef Body)
    {
        internal static PodDeviceOwner Capture(Pawn pawn) =>
            new(pawn.thingIDNumber, pawn.def, pawn.story?.bodyType);

        internal string GroupKey => string.IsNullOrEmpty(Race?.defName) || string.IsNullOrEmpty(Body?.defName)
            ? null : Race.defName + "/" + Body.defName;
    }

    /// <summary>
    /// 当前存档内的舱内外观设置。只保存有差异的装置，不持有 Pawn 引用，也不在角色身上增加组件。
    /// 眼罩和遮片各自继承。如果只调整眼罩，后续修改同类遮片时这个人仍会跟着变化。
    /// </summary>
    public sealed class SSCConversionPodDeviceSettings : GameComponent
    {
        private Dictionary<int, Overrides> personal = new();
        private Dictionary<string, Overrides> groups = new();
        // 只给当前游戏内的绘制缓存使用。一次确认可能影响同类的多个舱，
        // 各舱在下一次可见时按版本重新解析，无需遍历地图或重建人物图。
        internal int Revision { get; private set; }

        public SSCConversionPodDeviceSettings(Game game) { }

        private sealed class Overrides : IExposable
        {
            internal PodDeviceAdjustment? Visor, Cover;

            public Overrides() { }

            internal PodDeviceLayout Apply(PodDeviceLayout fallback) =>
                new(Visor ?? fallback.Visor, Cover ?? fallback.Cover);

            public void ExposeData()
            {
                Look(ref Visor, "visor");
                Look(ref Cover, "cover");
            }

            private static void Look(ref PodDeviceAdjustment? part, string prefix)
            {
                // 合法尺寸从 10% 开始，缺省 0 只表示跟随上级。显式的 100% 可以覆盖同类修正。
                int percent = part?.Percent ?? 0, lift = part?.Lift ?? 0;
                bool hidden = part?.Hidden ?? false;
                Scribe_Values.Look(ref percent, prefix + "Percent");
                Scribe_Values.Look(ref lift, prefix + "Lift");
                Scribe_Values.Look(ref hidden, prefix + "Hidden");
                if (Scribe.mode == LoadSaveMode.LoadingVars)
                    part = percent == 0 ? null : new PodDeviceAdjustment(percent, lift, hidden).Clamped;
            }
        }

        public override void ExposeData()
        {
            Scribe_Collections.Look(ref personal, "personal", LookMode.Value, LookMode.Deep);
            Scribe_Collections.Look(ref groups, "groups", LookMode.Value, LookMode.Deep);
            if (Scribe.mode != LoadSaveMode.PostLoadInit) return;
            personal ??= new();
            groups ??= new();
            Revision++;
        }

        // 将来如有种族 XML 预设，在自动布局与存档内同类修正之间解析。
        internal PodDeviceLayout Shared(PodDeviceOwner owner) =>
            owner.GroupKey is string key && groups.TryGetValue(key, out var entry) && entry != null
                ? entry.Apply(PodDeviceLayout.Auto) : PodDeviceLayout.Auto;

        internal PodDeviceLayout Resolve(PodDeviceOwner owner)
        {
            var shared = Shared(owner);
            return personal.TryGetValue(owner.Id, out var entry) && entry != null ? entry.Apply(shared) : shared;
        }

        internal void Save(PodDeviceOwner owner, PodDeviceLayout value, bool share)
        {
            if (share)
            {
                if (owner.GroupKey is not string key) return;
                Store(groups, key, value, PodDeviceLayout.Auto);
                // 当前角色立即跟随新默认。其他人的独立修正保持不变。
                personal.Remove(owner.Id);
            }
            else Store(personal, owner.Id, value, Shared(owner));
            Revision++;
        }

        private static void Store<TKey>(Dictionary<TKey, Overrides> records, TKey key,
            PodDeviceLayout value, PodDeviceLayout fallback)
        {
            var visor = value.Visor.Clamped;
            var cover = value.Cover.Clamped;
            if (visor == fallback.Visor && cover == fallback.Cover)
            {
                records.Remove(key);
                return;
            }
            // 以一件装置为继承单位。与上级相同就清掉该项覆盖，下一次修改同类默认时仍能跟随。
            // 隐藏、缩放与高度一起保存，重新显示后恢复这件装置上次调整的位置和大小。
            records[key] = new Overrides
            {
                Visor = visor == fallback.Visor ? null : visor,
                Cover = cover == fallback.Cover ? null : cover
            };
        }
    }
}
