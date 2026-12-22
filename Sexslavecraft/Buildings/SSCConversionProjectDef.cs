using System;
using System.Collections.Generic;
using Verse;

namespace SexSlaveCraft
{
    public sealed class SSCConversionTier
    {
        // 与对应需求的内部单位一致，恶堕率的 25 个百分点在 XML 中写作 0.25。
        public float amount;
        public int pnaCost;
    }

    /// <summary>项目定义只持有配置及无状态的处理类，角色、选择和报价均由调用方持有。</summary>
    public sealed class SSCConversionProjectDef : Def
    {
        // category 与 displayOrder 供窗口分组和排序。实际解锁资格独立检查 researchPrerequisite，
        // 便于后续研究给已建成的舱体追加项目，不依赖建造当时的科技状态。
        public string category;
        public ResearchProjectDef researchPrerequisite;
        public int displayOrder;
        public Type workerClass;
        // 无档项目只填 pnaCost，四肢凝胶化按每条肢体计价。分档项目只在各档填写价格。
        public int pnaCost;
        public List<SSCConversionTier> tiers;
        public List<SexSlaveSpecializationType> allowedSpecializations;

        private SSCConversionWorker worker;
        internal SSCConversionWorker Worker => worker;

        public override void ResolveReferences()
        {
            base.ResolveReferences();
            // 每次解析只为本定义创建一个处理实例。先丢弃旧引用，避免重载后错误配置沿用原处理类。
            worker = null;
            if (workerClass != null && typeof(SSCConversionWorker).IsAssignableFrom(workerClass) &&
                !workerClass.IsAbstract && workerClass.GetConstructor(Type.EmptyTypes) != null)
                worker = (SSCConversionWorker)Activator.CreateInstance(workerClass);
        }

        /// <summary>
        /// 加载报错和运行时校验共用这组规则。缺少研究、价格或处理类的项目不可参与报价。
        /// 这里返回给 Def 日志的技术说明，窗口只显示本地化的配置错误提示。
        /// </summary>
        internal string ConfigurationError()
        {
            if (worker == null) return "Invalid conversion worker.";
            if (researchPrerequisite == null || string.IsNullOrWhiteSpace(category))
                return "Conversion projects require research and a category.";
            if (worker is ConversionWorker_Specialization)
            {
                if (allowedSpecializations.NullOrEmpty()) return "Specialization induction requires a non-empty whitelist.";
                for (int i = 0; i < allowedSpecializations.Count; i++)
                {
                    var type = allowedSpecializations[i];
                    if (type == SexSlaveSpecializationType.None || !Enum.IsDefined(type) || allowedSpecializations.IndexOf(type) != i)
                        return "Invalid or duplicate specialization: " + type;
                }
            }
            if (!worker.UsesTiers)
                return pnaCost > 0 && tiers == null ? null : "Expected a fixed positive PNA cost and no tiers.";
            if (pnaCost != 0 || tiers == null || tiers.Count == 0)
                return "Tiered projects require a price on each tier only.";
            float amount = 0f;
            int cost = 0;
            // 严格递增保证先达到上限的档位也是最便宜的档位。正向区间比较同时排除 NaN 和无穷值。
            foreach (var tier in tiers)
            {
                if (tier == null || !(tier.amount > amount && tier.amount <= 1f) || tier.pnaCost <= cost)
                    return "Expected increasing tier amounts in (0, 1] and increasing positive PNA costs.";
                amount = tier.amount;
                cost = tier.pnaCost;
            }
            return null;
        }

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            string problem = ConfigurationError();
            if (problem != null) yield return problem;
        }
    }
}
