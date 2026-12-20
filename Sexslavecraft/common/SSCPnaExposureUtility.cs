// AI 辅助生成
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace SexSlaveCraft
{
    // 来源决定需求补充及已有成瘾的基础增量；事件认领由调用方完成，核心不读取来源任务。
    // 保留旧来源序号与 OrdinaryExposure 的兼容行为，新性交来源各自声明补充规则。
    public enum SSCPnaExposureSource
    {
        Debug, OrdinaryExposure, Ingestion, Weapon, ProducerSex, MasterInfestation, Blast, MistEmitter, CrystalCollar,
#if SSC_RW17
        DesireBeastSex,
#endif
    }

    /// <summary>真实正暴露和钳制后的增量分开；依赖只由成功的满值正输入建立。</summary>
    public struct SSCPnaExposureResult
    {
        // Accepted 表示处理成功；Rooted 表示最终走活化分支，不能据此推断存在锁链或绑定主人。
        public bool Accepted;
        // 暴露合法，但本次剂量尚不足以建立发烟器负荷记录，由来源保留剂量余额。
        public bool Deferred;
        public bool Rooted;
        // 剂量采用 0～1 负荷尺度；真实请求与上限钳制后的实际增加量分别报告。
        public float RequestedDose;
        public float AddedLoad;
        public float FinalLoad;
        // 满值不等于首次依赖；重复满值及免瘾身体都可能不创建新依赖。
        public bool IsFull;
        public bool AddictionCreated;
    }

    /// <summary>管理 PNA 身体负荷、成瘾与需求补充；主人身份免疫，不读取来源任务或侵染开关。</summary>
    public static class SSCPnaExposureUtility
    {
        // 首次入账留出高于 0.5% 清除阈值的余量，确保下一次小剂量能写入现有记录。
        internal const float MinimumMistStartDose = .0075f;
        // 保留既有 DefName 以兼容存档；普通与活化形态共用一份身体负荷。
        public const string LoadDefName = "Hediff_PNA_Debuff";
        public const string RootedLoadDefName = "SSC_Hediff_PnaRootedLoad";
        public const string AddictionDefName = "PNA_Addiction";
        public const string NeedDefName = "Need_PNA";
        // 仅在协调调用期间防止健康回调重入，退出时释放，不保存或缓存角色状态。
        private static readonly HashSet<Pawn> protecting = new HashSet<Pawn>();

        // 静态分类也用于人格标签过滤，避免身体 PNA 状态进入人格载荷。
        public static bool IsLoadDef(HediffDef def) => def != null && def.defName == LoadDefName;
        public static bool IsRootedLoadDef(HediffDef def) => def != null && def.defName == RootedLoadDefName;
        public static bool IsBodyLoadDef(HediffDef def) => IsLoadDef(def) || IsRootedLoadDef(def);
        public static bool IsAddictionDef(HediffDef def) => def != null && def.defName == AddictionDefName;
        /// <summary>受药状态与来源能力分开；主人清药不能移除普通／克隆产出记录。</summary>
        public static bool IsDrugEffectDef(HediffDef def)
            => IsBodyLoadDef(def) || IsAddictionDef(def) || IsLegacyCombatBuffDef(def) ||
               def?.defName == "Hediff_PNA_Consciousness_Record";

        public static bool IsLegacyCombatBuffDef(HediffDef def)
            => def?.defName == "Hediff_PNA_Combat_Buff" || def?.defName == "Hediff_PNA_Combat_Buff_Plus";

        /// <summary>人格与 SSC 克隆共用的身体排除清单；不改变负荷输入或成瘾分类。</summary>
        public static bool IsBodyStateDef(HediffDef def)
        {
            if (IsBodyLoadDef(def) || IsAddictionDef(def)) return true;
            // 临时强化、抗性快照和产出进度也留在当前身体，不随人格或来源复制。
            // 使用明确 DefName，避免把描述中提到纳米机械的人格专精一并排除。
            switch (def?.defName)
            {
                case "Hediff_PNA_Combat_Buff":
                case "Hediff_PNA_Combat_Buff_Plus":
                case "Hediff_PNA_Consciousness_Record":
                case "SSC_Purple_HyperLactation":
                case "SSC_Hediff_RabbitCloneLowPNA":
                    return true;
                default:
                    return false;
            }
        }

        // 以下查询只读取当前健康／需求实例，不补算清除、不创建需求或依赖。
        public static Hediff GetAddiction(Pawn pawn)
            => pawn?.health?.hediffSet?.hediffs.FirstOrDefault(h => IsAddictionDef(h?.def));

        /// <summary>主人、具备活化资格的身体、正式无主一阶以上共用依赖与需求保护。</summary>
        /// <remarks>
        /// 无主阶段本身仅免瘾，仍承载普通负荷。自动维持活化阶段另查真实锁链。
        /// </remarks>
        internal static bool HasAddictionImmunity(Pawn pawn)
        {
#if SSC_RW17
            if (Hediff_SSCOwnerlessSlave.GetActiveStage(pawn) > 0) return true;
#endif
            return SSCIdentityUtility.IsMaster(pawn) || IsRooted(pawn);
        }

        public static Need_Chemical GetNeed(Pawn pawn)
            => SSCDefOf.SSC_PnaNeed == null ? null : pawn?.needs?.TryGetNeed(SSCDefOf.SSC_PnaNeed) as Need_Chemical;

        public static Hediff GetRecord(Pawn pawn)
            => pawn?.health?.hediffSet?.hediffs.FirstOrDefault(h => IsLoadDef(h?.def));

        public static Hediff GetRootedRecord(Pawn pawn)
            => pawn?.health?.hediffSet?.hediffs.FirstOrDefault(h => IsRootedLoadDef(h?.def));

        public static Hediff GetBodyRecord(Pawn pawn)
            => pawn?.health?.hediffSet?.hediffs.FirstOrDefault(h => IsBodyLoadDef(h?.def));

        public static float GetLoad(Pawn pawn) => SSCPnaMath.GetLoad(GetBodyRecord(pawn)?.Severity ?? 0f);

        /// <summary>
        /// PNA 身体活化资格。任一有效锁链（含零阶段）或已提交的欲兽化均可提供，
        /// 供负荷分流、武器吸收、鞭击协同和观察者偏好共用。查询只读，不证明实际绑定或产出能力。
        /// </summary>
        public static bool IsRooted(Pawn pawn)
        {
            if (pawn?.health?.hediffSet == null) return false;
            // 重复链中的第一个可能是无效残留；任一真实有效引用即可保持原绑定保护。
            foreach (Hediff hediff in pawn.health.hediffSet.hediffs)
            {
#if SSC_RW17
                // 直接复用本轮遍历。不能按征召权判断，放生或离图的欲兽仍保留身体适应。
                if (hediff is Hediff_DesireBeast beast && beast.IsActiveOn(pawn))
                    return true;
#endif
                var chain = hediff as Hediff_ChainOfSexSlave;
                Pawn master = chain?.LinkedPawn;
                if (master != null && !master.Destroyed && !master.Discarded) return true;
            }
            return false;
        }

        /// <summary>统一输入准入：只处理可正常更新健康状态的存活肉体。</summary>
        internal static bool IsValidTarget(Pawn pawn)
            => pawn != null && !pawn.Dead && !pawn.Destroyed && !pawn.Discarded && !pawn.Suspended &&
               pawn.RaceProps?.IsFlesh == true && pawn.health?.hediffSet != null;

        // 以下两项仅计算来源差异。调用方负责验证当前身体、需求和依赖实例，并统一执行写入与封顶。
        // 服药可能已由原版补充。武器按真实负荷增量计算，欲兽则用请求剂量，身体满载时仍能补需求。
        private static float NeedRefill(SSCPnaExposureSource source, SSCPnaExposureResult result,
            Need_Chemical need, Need_Chemical originalNeed, bool refillIngestionNeed)
        {
            if (need == null) return 0f;
            switch (source)
            {
                case SSCPnaExposureSource.Ingestion: return refillIngestionNeed ? 1f : 0f;
                case SSCPnaExposureSource.OrdinaryExposure: return .12f;
                case SSCPnaExposureSource.ProducerSex: return .10f;
#if SSC_RW17
                case SSCPnaExposureSource.DesireBeastSex:
                    // 本次新建的需求由首次初始化负责，回调换出的需求也不能领取旧实例的补充。
                    return need == originalNeed
                        ? DesireBeastPnaSupplyUtility.NeedRefill(result.RequestedDose, need.MaxLevel) : 0f;
#endif
                case SSCPnaExposureSource.MasterInfestation:
                case SSCPnaExposureSource.CrystalCollar: return need.MaxLevel;
                case SSCPnaExposureSource.Weapon: return result.AddedLoad * 2f;
                default: return 0f;
            }
        }

        // 仅表示已有依赖的基础增量。末期强化仍由公共入口按写入后的真实负荷判定一次。
        private static float BaseAddictionIncrease(SSCPnaExposureSource source)
        {
            switch (source)
            {
#if SSC_RW17
                case SSCPnaExposureSource.DesireBeastSex:
#endif
                case SSCPnaExposureSource.ProducerSex:
                case SSCPnaExposureSource.Weapon: return .01f;
                case SSCPnaExposureSource.MasterInfestation: return .02f;
                default: return 0f;
            }
        }

        /// <summary>各来源自行认领事件后调用；同 tick 的两个独立输入不会被合并或丢弃。</summary>
        public static SSCPnaExposureResult ApplyExposure(Pawn pawn, float dose, SSCPnaExposureSource source, bool refillIngestionNeed = true)
            => ApplyExposure(pawn, dose, source, null, refillIngestionNeed);

        // 保留原四参数签名；事件调用方通过重载传入局部继续条件，物品/武器无需知道事件结构。
        public static SSCPnaExposureResult ApplyExposure(Pawn pawn, float dose, SSCPnaExposureSource source,
            System.Func<bool> continuationGuard, bool refillIngestionNeed = true)
        {
            // 1. 校验真实正剂量、身体与来源；存读档阶段不能把恢复过程当成新暴露。
            var result = new SSCPnaExposureResult();
            bool Continue() => continuationGuard == null || continuationGuard();
            // 健康通知可能原地更换人格；中止余下写入，不回滚已合法加入的身体负荷。
            if (!Continue()) return result;
#if SSC_RW17
            const SSCPnaExposureSource lastSource = SSCPnaExposureSource.DesireBeastSex;
#else
            const SSCPnaExposureSource lastSource = SSCPnaExposureSource.CrystalCollar;
#endif
            if (Scribe.mode != LoadSaveMode.Inactive || !IsValidTarget(pawn) || !SSCPnaMath.IsFinite(dose) || dose <= 0f ||
                source < SSCPnaExposureSource.Debug || source > lastSource) return result;
            result.RequestedDose = dose;

            // 2. 先协调普通／活化形态并结算已累计的有效健康时间，再处理本次剂量。
            // 不用全局 tick 追补暂停时间，也不让新剂量承担输入前那段清除。
            if (!Continue()) { result.Accepted = false; return result; }
            RefreshBodyState(pawn);
            if (!Continue()) { result.Accepted = false; return result; }
            // 主人先清理遗留受药状态，再拒绝新输入；免疫优先于活化分流。
            if (!IsValidTarget(pawn) || SSCIdentityUtility.IsMaster(pawn)) return result;
            result.Accepted = true;
            Hediff record = GetBodyRecord(pawn);
            (record as HediffWithComps)?.GetComp<HediffComp_SSCPnaLoad>()?.SettlePending();
            // 健康回调可能移走旧实例或建立锁链；必须重新取得真实载体。
            if (!IsValidTarget(pawn)) { result.Accepted = false; return result; }
            if (!Continue()) { result.Accepted = false; return result; }
            RefreshBodyState(pawn);
            if (!Continue()) { result.Accepted = false; return result; }
            if (!IsValidTarget(pawn) || SSCIdentityUtility.IsMaster(pawn)) { result.Accepted = false; return result; }
            record = GetBodyRecord(pawn);

            if (!Continue()) { result.Accepted = false; return result; }
            // 等待自然消退结算后再判断记录是否需要重建，以当前真实载体决定是否暂缓。
            if (source == SSCPnaExposureSource.MistEmitter && record == null && dose < MinimumMistStartDose)
            {
                result.Accepted = false;
                result.Deferred = true;
                return result;
            }
            // 3. 在原始严重度尺度上加量并钳制；无记录时精确写入计算值。
            // 只强化本次身体输入之前已有的成瘾，不把首次创建或回调新建算作已有实例。
            Hediff existingAddiction = GetAddiction(pawn);
            Need_Chemical originalNeed = null;
#if SSC_RW17
            // 输入本身可能触发其他健康补丁重建需求。只允许输入前的同一条需求领取本次按量补充。
            originalNeed = source == SSCPnaExposureSource.DesireBeastSex ? GetNeed(pawn) : null;
#endif
            float before = SSCPnaMath.NormalizeSeverity(record?.Severity ?? 0f);
            float after = SSCPnaMath.AddDose(before, dose);
            if (record == null)
            {
                HediffDef def = IsRooted(pawn) ? SSCDefOf.SSC_PnaRootedLoad : SSCDefOf.SSC_PnaLoad;
                if (def == null) { result.Accepted = false; return result; }
                record = HediffMaker.MakeHediff(def, pawn);
                // MakeHediff 的 Def 初值不构成另一份隐藏剂量。
                record.Severity = after;
                pawn.health.AddHediff(record);
            }
            else record.Severity = after;

            // 4. 严重度写入可能触发健康通知，重新确认载体仍存在且活化资格与负荷形态一致。
            if (!Continue()) { result.Accepted = false; return result; }
            RefreshBodyState(pawn);
            if (!Continue()) { result.Accepted = false; return result; }
            if (!IsValidTarget(pawn) || SSCIdentityUtility.IsMaster(pawn) || GetBodyRecord(pawn) != record ||
                IsRootedLoadDef(record.def) != IsRooted(pawn))
            {
                result.Accepted = false;
                return result;
            }
            result.FinalLoad = SSCPnaMath.GetLoad(record.Severity);
            result.AddedLoad = System.Math.Max(0f, result.FinalLoad - before / SSCPnaMath.MaximumSeverity);
            result.IsFull = record.Severity >= SSCPnaMath.MaximumSeverity;
            result.Rooted = IsRootedLoadDef(record.def);
            Hediff createdAddiction = null;

            // 5. 只有未免瘾身体的满值正输入可以新建依赖。普通负荷满值的无主身体仍免瘾。
            // 已有实例不重复创建，服药增加由原版 CompDrug 处理。
            // 原版依赖需要需求管理器，但不要求一定具备合法的 PNA 需求条。
            if (!HasAddictionImmunity(pawn))
            {
                Need_Chemical previousNeed = GetNeed(pawn);
                if (result.IsFull && pawn.needs != null && GetAddiction(pawn) == null && SSCDefOf.SSC_PnaAddiction != null)
                {
                    Hediff addiction = HediffMaker.MakeHediff(SSCDefOf.SSC_PnaAddiction, pawn);
                    createdAddiction = addiction;
                    addiction.Severity = 1f;
                    pawn.health.AddHediff(addiction);
                    // AddHediff 的第三方回调可能同时绑定或移走记录，不能保留无效的新依赖。
                    if (!Continue()) { result.Accepted = false; return result; }
                    RefreshBodyState(pawn);
                    if (!Continue()) { result.Accepted = false; return result; }
                    if (!IsValidTarget(pawn) || HasAddictionImmunity(pawn) || GetBodyRecord(pawn) != record ||
                        record.Severity < SSCPnaMath.MaximumSeverity)
                    {
                        if (pawn.health?.hediffSet?.hediffs.Contains(addiction) == true) pawn.health.RemoveHediff(addiction);
                    }
                    else result.AddictionCreated = pawn.health.hediffSet.hediffs.Contains(addiction);
                    if (result.AddictionCreated)
                    {
                        // 由原版重新评估需求准入，只将本次首次生成的需求设满。
                        // 已有需求值留给下方来源补充处理，不能因新依赖而额外灌满。
                        pawn.needs?.AddOrRemoveNeedsAsAppropriate();
                        if (!Continue()) { result.Accepted = false; return result; }
                        Need_Chemical createdNeed = GetNeed(pawn);
                        if (previousNeed == null && createdNeed != null) createdNeed.CurLevel = createdNeed.MaxLevel;
                    }
                }
                // 6. 原版服药已补充需求时不再重复加量；首次摄入与独立来源仍在这里补充。
                // 保留旧普通侵蚀 +0.12；产出者性交补 +0.10，主人侵染和项圈注入直接补满。
                // 新来源仍只补已有合法需求，首次新需求初始化继续使用上方原版准入。
                // 枪械按钳制后的实际增量补充；满值输入可建依赖，但不虚构负荷增量。
                if (!Continue()) { result.Accepted = false; return result; }
                Need_Chemical need = GetNeed(pawn);
                float refill = NeedRefill(source, result, need, originalNeed, refillIngestionNeed);
                if (IsValidTarget(pawn) && !HasAddictionImmunity(pawn) && need != null && refill > 0f)
                    need.CurLevel = System.Math.Min(need.MaxLevel, need.CurLevel + refill);

                // 产出者性交与枪械有效输入均对已有成瘾基础 +0.01，末期再额外 +0.2。
                // 枪械沿用一次 Apply 的输入认领，不因部位传播重复加深；服药基础增量仍由原版处理。
                // 主人侵染对已有成瘾基础 +0.02；同场择强只从调用方进入一次。
                // 项圈没有基础成瘾增量，仅对已有依赖沿用末期强化。注入不触发原版服药流程。
                // 初次成瘾仍只由满负荷建立。调试、爆炸和发烟器沿用输入前的已有成瘾进度。
                // 其他适用来源的满值正输入仍算真实暴露，即使实际负荷增量为零。
                if (!Continue()) { result.Accepted = false; return result; }
                if (source != SSCPnaExposureSource.Debug && source != SSCPnaExposureSource.Blast &&
                    source != SSCPnaExposureSource.MistEmitter && existingAddiction != null &&
                    GetAddiction(pawn) == existingAddiction && IsValidTarget(pawn) && !HasAddictionImmunity(pawn) &&
                    GetBodyRecord(pawn) == record)
                {
                    float addictionIncrease = BaseAddictionIncrease(source);
                    if (record.Severity >= (float)(SSCPnaMath.HighLoadThreshold * SSCPnaMath.MaximumSeverity))
                        addictionIncrease += SSCPnaMath.TerminalAddictionIncrease;
                    // 合并为一次写入，沿原版上限钳制；后续统一核对身份、链及健康回调。
                    if (addictionIncrease > 0f) existingAddiction.Severity += addictionIncrease;
                }
            }
            // 7. 依赖和需求变更后再次核对身体；失效清理只撤销本次新依赖。
            // 有链依赖清除仍由协调方法处理，已执行的身体加量不在此回滚。
            if (!Continue()) { result.Accepted = false; return result; }
            RefreshBodyState(pawn);
            if (!Continue()) { result.Accepted = false; return result; }
            if (!IsValidTarget(pawn) || SSCIdentityUtility.IsMaster(pawn) || GetBodyRecord(pawn) != record ||
                IsRootedLoadDef(record.def) != IsRooted(pawn))
            {
                if (createdAddiction != null && pawn.health?.hediffSet?.hediffs.Contains(createdAddiction) == true)
                    pawn.health.RemoveHediff(createdAddiction);
                result.Accepted = false;
                result.AddictionCreated = false;
                return result;
            }
            result.FinalLoad = SSCPnaMath.GetLoad(record.Severity);
            result.IsFull = record.Severity >= SSCPnaMath.MaximumSeverity;
            result.Rooted = IsRooted(pawn);
            result.AddictionCreated &= !HasAddictionImmunity(pawn) && GetAddiction(pawn) != null;
            // 返回实际最终状态，只有仍有效的首次依赖向玩家发送一次通知。
            if (result.AddictionCreated && PawnUtility.ShouldSendNotificationAbout(pawn))
                Messages.Message("SSC_Pna_NewDependence".Translate(pawn.LabelShort), pawn, MessageTypeDefOf.NegativeHealthEvent, true);
            return result;
        }

        /// <summary>旧档只保留最大合法单份进度；不相加、不灌满需求、不从满负荷补建。</summary>
        public static void NormalizeAddiction(Pawn pawn)
        {
            // 完整引用恢复后才执行；没有旧依赖时直接结束，不依据负荷推断历史成瘾。
            if (Scribe.mode != LoadSaveMode.Inactive || pawn?.health?.hediffSet == null) return;
            var records = pawn.health.hediffSet.hediffs.Where(h => IsAddictionDef(h?.def)).ToList();
            if (records.Count == 0) return;
            // 重复记录取最大合法 D，保留一份实际实例，避免相加制造完整依赖。
            Hediff keep = records.OrderByDescending(h => NormalizeDependency(h.Severity)).First();
            foreach (Hediff duplicate in records.Where(h => h != keep)) pawn.health.RemoveHediff(duplicate);
            float value = NormalizeDependency(keep.Severity);
            if (value <= 0f) pawn.health.RemoveHediff(keep);
            else keep.Severity = value;
            // 原版组件会保存速率；迁移只校正到当前 XML 速率，不改变已经恢复的 D。
            var recovery = (keep as HediffWithComps)?.GetComp<HediffComp_SeverityPerDay>();
            var recoveryProps = keep.def.CompProps<HediffCompProperties_SeverityPerDay>();
            if (value > 0f && recovery != null && recoveryProps != null)
                recovery.severityPerDay = recoveryProps.severityPerDay;
            // 交给原版更新需求存在性；已有满足度只做范围清理，不重置到新依赖初值。
            pawn.needs?.AddOrRemoveNeedsAsAppropriate();
            Need_Chemical need = GetNeed(pawn);
            if (need != null) need.CurLevel = SSCPnaMath.IsFinite(need.CurLevel)
                ? System.Math.Max(0f, System.Math.Min(need.MaxLevel, need.CurLevel)) : 0f;
        }

        /// <summary>D 仅表示剩余依赖进度；非有限值归零，有限值限制在 0～1。</summary>
        private static float NormalizeDependency(float value)
            => SSCPnaMath.IsFinite(value) ? System.Math.Max(0f, System.Math.Min(1f, value)) : 0f;

        /// <summary>先清理主人身上的药效或免瘾身体的依赖，再按当前身体资格协调普通与活化负荷。</summary>
        public static void RefreshBodyState(Pawn pawn, bool forceRefresh = false)
        {
            // 同一身体的健康通知可能同步回到此方法；重入调用由外层协调处理。
            if (Scribe.mode != LoadSaveMode.Inactive || pawn?.health?.hediffSet == null || !protecting.Add(pawn)) return;
            try
            {
                // 健康通知可能改身份、绑定、欲兽化或无主阶段。有限重评估保证外层能处理重入期间的新状态。
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    // 废弃旧枪械强化：读档、直接协调及健康入口都在这里清理，不折算成负荷。
                    // 稳态无旧 Buff 时不分配集合；移除前收集快照，避免回调修改正在遍历的健康列表。
                    List<Hediff> legacyBuffs = null;
                    foreach (Hediff hediff in pawn.health.hediffSet.hediffs)
                        if (IsLegacyCombatBuffDef(hediff?.def))
                        {
                            if (legacyBuffs == null) legacyBuffs = new List<Hediff>();
                            legacyBuffs.Add(hediff);
                        }
                    if (legacyBuffs != null)
                        foreach (Hediff legacy in legacyBuffs)
                            if (pawn.health.hediffSet.hediffs.Contains(legacy)) pawn.health.RemoveHediff(legacy);
                    // 清理回调可改变身份／锁链，后续始终读取当前状态，不沿用移除前的判断。
                    if (SSCIdentityUtility.IsMaster(pawn))
                    {
                        // 只移除受药状态；产出能力和生产进度继续属于当前身体。
                        // 先拍移除快照，健康回调可改身份或移走实例，不在活动列表上边遍历边删除。
                        bool removedAddiction = false;
                        foreach (Hediff effect in pawn.health.hediffSet.hediffs.Where(h => IsDrugEffectDef(h?.def)).ToList())
                        {
                            if (!SSCIdentityUtility.IsMaster(pawn)) break;
                            if (!pawn.health.hediffSet.hediffs.Contains(effect)) continue;
                            removedAddiction |= IsAddictionDef(effect.def);
                            pawn.health.RemoveHediff(effect);
                        }
                        // 移除成瘾已有原版需求刷新；无成瘾的孤立旧需求和身份恢复也需重新核对。
                        if (!removedAddiction && (forceRefresh || GetNeed(pawn) != null))
                            pawn.needs?.AddOrRemoveNeedsAsAppropriate();
                        // 回调中退出主人后立即回到普通／有链规则；新加的受药状态交给下一轮清理。
                        if (!SSCIdentityUtility.IsMaster(pawn) ||
                            pawn.health.hediffSet.hediffs.Any(h => IsDrugEffectDef(h?.def))) continue;
                        return;
                    }
                    bool immune = HasAddictionImmunity(pawn);
                    if (immune)
                    {
                        // 无依赖或单份依赖不建临时列表；多份时在移除前按原顺序收集其余实例。
                        // 清理触发同步健康回调，因此不能边枚举健康列表边删除。
                        Hediff firstAddiction = null;
                        List<Hediff> otherAddictions = null;
                        foreach (Hediff hediff in pawn.health.hediffSet.hediffs)
                        {
                            if (!IsAddictionDef(hediff?.def)) continue;
                            if (firstAddiction == null) firstAddiction = hediff;
                            else
                            {
                                if (otherAddictions == null) otherAddictions = new List<Hediff>();
                                otherAddictions.Add(hediff);
                            }
                        }
                        if (firstAddiction != null)
                        {
                            pawn.health.RemoveHediff(firstAddiction);
                            if (otherAddictions != null)
                                foreach (Hediff addiction in otherAddictions) pawn.health.RemoveHediff(addiction);
                            // 每次移除都由既有 RemoveHediff 补丁即时刷新需求，外层不再重复刷新。
                        }
                        // 未移除依赖时仍保留绑定／初始化的强制刷新，覆盖孤立旧需求。
                        else if (forceRefresh) pawn.needs?.AddOrRemoveNeedsAsAppropriate();
                    }
                    // 移除成瘾或刷新需求可同步改变身份；无负荷的身体也必须进入主人清药分支。
                    if (SSCIdentityUtility.IsMaster(pawn) || immune != HasAddictionImmunity(pawn)) continue;
                    // 一次遍历选择最大合法负荷，同值保留首实例；单份稳态不分配临时集合。
                    // 发现第二份才按原顺序建立清理快照，不能按候选更换顺序删除。
                    Hediff keep = null;
                    float maximumSeverity = 0f;
                    List<Hediff> records = null;
                    foreach (Hediff hediff in pawn.health.hediffSet.hediffs)
                    {
                        if (!IsBodyLoadDef(hediff?.def)) continue;
                        float candidateSeverity = SSCPnaMath.NormalizeSeverity(hediff.Severity);
                        if (keep == null)
                        {
                            keep = hediff;
                            maximumSeverity = candidateSeverity;
                            continue;
                        }
                        if (records == null) records = new List<Hediff> { keep };
                        records.Add(hediff);
                        if (candidateSeverity > maximumSeverity)
                        {
                            keep = hediff;
                            maximumSeverity = candidateSeverity;
                        }
                    }
                    if (keep == null) return;
                    if (records != null)
                    {
                        foreach (Hediff duplicate in records)
                            if (duplicate != keep) pawn.health.RemoveHediff(duplicate);
                        if (SSCIdentityUtility.IsMaster(pawn) || immune != HasAddictionImmunity(pawn)) continue;
                    }
                    // 删除回调可能修改保留实例；归一化必须读取回调后的当前值。
                    float severity = SSCPnaMath.NormalizeSeverity(keep.Severity);
                    if (severity <= SSCPnaMath.RemovalSeverity)
                    {
                        pawn.health.RemoveHediff(keep);
                        // 移除最后一份负荷也能触发阶段回调，且此后不再有负荷组件代为刷新。
                        if (SSCIdentityUtility.IsMaster(pawn) || immune != HasAddictionImmunity(pawn)) continue;
                        return;
                    }
                    bool rooted = IsRooted(pawn);
                    HediffDef desired = rooted ? SSCDefOf.SSC_PnaRootedLoad : SSCDefOf.SSC_PnaLoad;
                    if (desired == null || !pawn.health.hediffSet.hediffs.Contains(keep)) return;
                    bool changed = keep.def != desired || keep.Severity != severity || records != null;
                    // 原位换 Def 保留 loadID、组件和未结算时间；不先移除再创建，不增加隐藏初值。
                    keep.def = desired;
                    keep.Severity = severity;
                    if (changed || forceRefresh) pawn.health.Notify_HediffChanged(keep);
                    if (!SSCIdentityUtility.IsMaster(pawn) && rooted == IsRooted(pawn) &&
                        immune == HasAddictionImmunity(pawn)) return;
                }
            }
            // 正常返回、提前结束及异常都释放调用标记，避免后续输入永远被挡住。
            finally { protecting.Remove(pawn); }
        }

        /// <summary>调试清负荷不会清普通对象已有依赖，依赖继续按原版组件恢复。</summary>
        public static void ClearLoad(Pawn pawn)
        {
            // 同时覆盖普通／性奴形态，只移除身体负荷；依赖通过原版严重度衰减退出。
            if (Scribe.mode != LoadSaveMode.Inactive || pawn?.health?.hediffSet == null) return;
            foreach (Hediff record in pawn.health.hediffSet.hediffs.Where(h => IsBodyLoadDef(h?.def)).ToList())
                pawn.health.RemoveHediff(record);
        }
    }
}
