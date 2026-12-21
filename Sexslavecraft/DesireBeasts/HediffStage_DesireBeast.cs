// AI 辅助生成
using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace SexSlaveCraft
{
    /// <summary>
    /// XML 中每档是所有物种共用的模板。常规修正仍由原版读取，仅战斗部分需要按个体展开。
    /// 训练等级直接引用 Core 定义，不要求 Odyssey，也不改变物种的智力分类。
    /// </summary>
    public sealed class HediffStage_DesireBeast : HediffStage
    {
        public float armorOffset, meleeDamageBonus, incomingDamageReduction;
        public TrainabilityDef minTrainability;
        // 每档给出完整倍率，不随体型放大。未写此项的兼容阶段默认保持原速。
        public float agingRateFactor = 1f;

        internal bool Scales => armorOffset != 0f || meleeDamageBonus != 0f || incomingDamageReduction != 0f;

        // 曲线可由其他模组修改，中间节点也可能高于末点。分段线性曲线的极值一定出现在节点上。
        internal string Error(float maxFactor)
        {
            // 零值会让年龄永久停滞，负数或 NaN 会破坏原版保存的生理年龄余量。
            if (!DesireBeastGrowth.Positive(agingRateFactor) || agingRateFactor > 1f) return nameof(agingRateFactor);
            if (!float.IsFinite(armorOffset * maxFactor) || armorOffset < 0f) return nameof(armorOffset);
            if (!float.IsFinite(meleeDamageBonus * maxFactor) || meleeDamageBonus < 0f) return nameof(meleeDamageBonus);
            if (!float.IsFinite(incomingDamageReduction) || incomingDamageReduction < 0f ||
                incomingDamageReduction * maxFactor >= 1f) return nameof(incomingDamageReduction);
            return null;
        }

        /// <summary>
        /// 每个 Hediff 只持有当前一档的实例。模板的身体能力、训练下限等数据只读共享，
        /// 仅复制两个属性列表和五个受体型影响的条目。阶段变化时才重新绑定模板。
        /// </summary>
        internal sealed class Instance
        {
            internal readonly HediffStage_DesireBeast Template, Stage;
            internal float Factor { get; private set; }
            private readonly Modifier sharp, blunt, heat, melee, incoming;

            internal Instance(HediffStage_DesireBeast template)
            {
                Template = template;
                Stage = (HediffStage_DesireBeast)template.MemberwiseClone();
                Stage.statOffsets = Copy(template.statOffsets, 3);
                // 携带能力和可选的 VEF 负重沿用 XML 的固定倍率。原版已经按实际体型计算基础量，
                // 这里只为近战、承伤两个动态倍率预留位置，体型改变时也不改写共享的搬运条目。
                Stage.statFactors = Copy(template.statFactors, 2);
                sharp = new(Stage.statOffsets, StatDefOf.ArmorRating_Sharp, 0f);
                blunt = new(Stage.statOffsets, StatDefOf.ArmorRating_Blunt, 0f);
                heat = new(Stage.statOffsets, StatDefOf.ArmorRating_Heat, 0f);
                melee = new(Stage.statFactors, StatDefOf.MeleeDamageFactor, 1f);
                incoming = new(Stage.statFactors, StatDefOf.IncomingDamageFactor, 1f);
            }

            // 预留插入战斗条目的容量，避免复制现有修正后再扩容。
            private static List<StatModifier> Copy(List<StatModifier> source, int extra)
            {
                var list = new List<StatModifier>((source?.Count ?? 0) + extra);
                if (source != null) list.AddRange(source);
                return list;
            }

            // 曲线各点均为正值，首次计算一定会写入。平坦区间的体型变化无需重复写属性。
            internal void Update(float factor)
            {
                if (Factor == factor) return;
                Factor = factor;
                float armor = Template.armorOffset * factor;
                sharp.Add(armor);
                blunt.Add(armor);
                heat.Add(armor);
                melee.Scale(1f + Template.meleeDamageBonus * factor);
                incoming.Scale(1f - Template.incomingDamageReduction * factor);
            }

            /// <summary>
            /// 原版只取列表内首个同名项。保留其位置和 XML 合并后的基值，替换为本实例私有的条目。
            /// 每次从基值重新计算，避免体型往返时不断累加护甲或连乘伤害。缺失的 Def 跳过。
            /// </summary>
            private readonly struct Modifier
            {
                private readonly StatModifier entry;
                private readonly float baseline;

                internal Modifier(List<StatModifier> list, StatDef stat, float identity)
                {
                    baseline = identity;
                    entry = null;
                    if (stat == null) return;
                    entry = new StatModifier { stat = stat };
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (list[i].stat != stat) continue;
                        baseline = list[i].value;
                        list[i] = entry;
                        return;
                    }
                    list.Add(entry);
                }

                internal void Add(float offset)
                {
                    if (entry != null) entry.value = baseline + offset;
                }

                internal void Scale(float multiplier)
                {
                    if (entry != null) entry.value = baseline * multiplier;
                }
            }
        }
    }
}
