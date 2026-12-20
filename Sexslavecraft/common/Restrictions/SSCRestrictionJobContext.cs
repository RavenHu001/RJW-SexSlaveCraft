using rjw;
using Verse;
using Verse.AI;

namespace SexSlaveCraft
{
    /// <summary>将普通、日常调教及仪式任务转换为有方向的统一请求；这里只识别上下文，不决定许可。</summary>
    internal static class SSCRestrictionJobContext
    {
        /// <summary>仅为 RJW 任务获取缓存驱动，避免在全局 AI 和命令入口提前构造无关任务驱动。</summary>
        public static JobDriver_Sex GetDriver(Job job, Pawn pawn)
        {
            if (job?.def?.driverClass == null || !typeof(JobDriver_Sex).IsAssignableFrom(job.def.driverClass)) return null;
            return job.GetCachedDriver(pawn) as JobDriver_Sex;
        }

        /// <summary>沿接收任务的实际 Partner 查找指回本人的发起任务，不从调教员身份或装备猜测用途。</summary>
        public static JobDriver_SexBaseInitiator FindInitiator(JobDriver_SexBaseReciever receiver)
        {
            var actor = receiver?.Partner?.jobs?.curDriver as JobDriver_SexBaseInitiator;
            return actor != null && actor.Partner == receiver.pawn ? actor : null;
        }

        /// <summary>识别所有 RJW 基类任务及双方方向；上下文缺失也提交 Unknown 请求，不回退旧保护或白名单。</summary>
        public static bool TryCreate(JobDriver_Sex driver, out SSCRestrictionRequest request)
        {
            request = null;
            if (driver == null) return false;
#if SSC_RW17
            // 先使用本次已登记的 UAP 准备方向，覆盖共享接收者先安装而发起驱动尚未就绪的时序。
            if (SSCUapGroupRuntime.Context(driver, out request)) return true;
#endif
            if (driver is JobDriver_SexBaseReciever receiver)
            {
                JobDriver_SexBaseInitiator actor = FindInitiator(receiver);
                if (actor != null) return TryCreate(actor, out request);
                // BeOnahole同时承担家具占用和睡眠，无发起场景时不是性爱许可请求。
                // 一旦存在真实发起者，上面的分支仍完整进入统一判定；不能凭家具身份放行任何参与者。
                if (OnaholeCompatibilityUtility.IsBeOnaholeDriver(receiver)) return false;
                // 接收方持有的数据可能属于已离开的第一位参与者，不能用它冒充当前发起任务。
                request = new SSCRestrictionRequest(receiver.Partner, receiver.pawn, SSCInteractionKind.Unknown, false);
                return true;
            }

            Pawn initiator = driver.pawn;
            Pawn partner = driver.Partner;
            bool known = driver is JobDriver_SexBaseInitiator && initiator != null;
            SSCInteractionKind kind;
            if (driver is JobDriver_Training || driver is JobDriver_RitualTraining)
#if SSC_RW17
                // 发作特批进入接收调教条目，无锁链也不改为首次建链准备。
                kind = MentalState_SSCSlaveBreakdown.IsBreakdownTraining(driver.job) ? SSCInteractionKind.DailyTraining :
                    SSCRestrictionTrainingUtility.CreateRequest(initiator, partner, driver is JobDriver_RitualTraining).Kind;
#else
                kind = SSCRestrictionTrainingUtility.CreateRequest(initiator, partner, driver is JobDriver_RitualTraining).Kind;
#endif
            else if (driver is JobDriver_SelfTraining)
            {
                kind = SSCInteractionKind.SelfTraining;
                // 单人任务必须确实以本人为 A 目标；不能凭驱动类型接受被替换的参与者。
                known = known && partner == initiator && driver.Target == initiator;
            }
            else if (driver is JobDriver_Masturbate && (partner == null || partner == initiator))
                kind = SSCInteractionKind.Masturbation;
            else if (driver is JobDriver_PE)
                kind = SSCInteractionKind.PersonalityExcretion;
            else if (partner == null || partner == initiator)
                kind = SSCInteractionKind.Unknown;
#if SSC_RW17
            else if (driver is JobDriver_Mating &&
                (driver.Sexprops ?? initiator?.GetRMBSexPropsCache()) is { dictionaryKey: not null } native &&
                native.initiator == initiator && native.recipient == partner)
            {
                // Mating 继承 Rape，但 RJW 可为该驱动选择非强制互动。统一许可只读同一对
                // 参与者的原生分类，优先使用已开始场次的数据。无匹配数据时沿用下方驱动规则，
                // 不依赖 Job.source、不触发姿势解析，也不改变 RJW 对缓存的消费与回退。
                kind = native.isRape ? SSCInteractionKind.Forced : SSCInteractionKind.Consensual;
            }
#endif
            else
                kind = driver is JobDriver_Rape || partner.Dead || driver.Sexprops?.isRape == true ||
                    partner.jobs?.curDriver is JobDriver_SexBaseRecieverRaped
                    ? SSCInteractionKind.Forced : SSCInteractionKind.Consensual;

            SexProps props = driver.Sexprops;
            // 姿势反转 isRevese 不影响发起方向；已有数据必须与当前任务的有向参与者一致。
            if (props != null && (props.initiator != initiator ||
                (props.recipient != partner && !((kind == SSCInteractionKind.Masturbation ||
                    kind == SSCInteractionKind.SelfTraining) && props.recipient == initiator))))
                known = false;
            request = new SSCRestrictionRequest(initiator, partner, kind, known);
            return true;
        }
    }
}
