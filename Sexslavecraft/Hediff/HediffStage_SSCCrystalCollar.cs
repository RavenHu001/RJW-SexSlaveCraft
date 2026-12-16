// AI 辅助生成：项圈的自然衰减由穿戴状态提供，开关只保存在装备实物上。
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace SexSlaveCraft
{
    /// <summary>同一 XML 阶段的四种只读组合。保持单一严重度和心情阶段，不把控制选择编码进存档。</summary>
    public sealed class HediffStage_SSCCrystalCollar : HediffStage
    {
        // 两位分别代表主动催眠和恶堕维持。奴性爆发许可只参与发作准入，不改变属性阶段。
        private const int Hypnosis = 1;
        private const int Maintenance = 2;
        [Unsaved(false)] private HediffStage[] variants;

        internal void Prepare()
        {
            // 两个开关都关闭时直接使用 XML 原阶段。派生阶段只替换要暂停的乘数，保留其他字段和外部补丁加入的效果。
            variants = new[] { Variant(Hypnosis), Variant(Maintenance), Variant(Hypnosis | Maintenance) };
        }

        private HediffStage Variant(int switches)
        {
            // 浅复制保留原阶段的其他效果。只有 XML 模板持有组合表，重新解析 Def 时也不能把旧表带进副本。
            var stage = (HediffStage_SSCCrystalCollar)MemberwiseClone();
            stage.variants = null;
            if (statFactors == null) return stage;

            // 不能在原列表或原 StatModifier 上改值，否则其他项圈和制作预览会同时改变。
            stage.statFactors = new List<StatModifier>(statFactors.Count);
            foreach (var modifier in statFactors)
            {
                int flag = modifier.stat?.defName switch
                {
                    SSCNaturalDecayStats.HypnosisDefName => Hypnosis,
                    SSCNaturalDecayStats.CorruptionDefName => Maintenance,
                    _ => 0
                };
                stage.statFactors.Add((switches & flag) == 0 ? modifier :
                    new StatModifier { stat = modifier.stat, value = 0f });
            }
            return stage;
        }

        // 只有无实物的制作预览传 null。失去装备引用的穿戴记录由调用方直接返回中性阶段。
        internal HediffStage ForCollar(CompSSCCrystalCollar collar)
        {
            int index = collar?.ActiveHypnosis == true ? Hypnosis : 0;
            if (collar?.MaintainCorruption ?? CompSSCCrystalCollar.DefaultMaintenance) index |= Maintenance;
            // 原版查询属性时会多次读取 CurStage。这里按位选择共享阶段，不分配列表或回写佩戴者。
            // 索引 0 是 XML 原阶段。定义解析完成前没有组合表，先保留 XML 原值。
            return index == 0 || variants == null ? this : variants[index - 1];
        }
    }
}
