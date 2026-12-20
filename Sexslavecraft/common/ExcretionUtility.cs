using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using Verse;
// 这个文件负责人格排泄和人格植入时的数据流转。
// 它会把受害者转换成人格凝胶产物，再把储存的人格数据恢复到空壳角色体内。
namespace SexSlaveCraft
{
    public static class ExcretionUtility
    {
        /// <summary>保存、放置及末端准入通过后清源。临时拒绝撤回本次产物并保留排泄准备。</summary>
        public static void DoExcretion(Pawn victim)
        {
#if SSC_RW17
            // 直接提取与手术、任务使用同一受方准入，只有主人需要移除准备。
            if (!SSCPersonalityExcretionAdmission.CanExtract(victim))
            { SSCPersonalityExcretionAdmission.RemoveForbiddenPreparation(victim); return; }
#endif
            if (victim == null || victim.Map == null) return;
            if (RabbitCloneUtility.IsRabbitClone(victim)) return;
#if SSC_RW17
            // 未知格式不能在提取清源后静默丢失；预检早于创建载体及人格替换。
            if (victim.TryGetComp<CompSexSlaveTraining>()?.romanceConfig?.IsSupported == false)
            { Log.Error("[SSC] Cannot extract an unsupported romance configuration."); return; }
#endif
            // 从采集开始暂停能力并使旧请求失效；作用域仅隔离人格写入，不承诺原流程的完整回滚。
            if (!SSCPersonalityRuntimeUtility.TryBeginMutation(victim, out var mutation)) return;
            using (mutation)
            {
                CompSexSlaveTraining originalComp = victim.TryGetComp<CompSexSlaveTraining>();
#if SSC_RW17
                var originalHealth = victim.health;
                var originalProgress = TrainingOutcomeUtility.GetSexSlaveProgress(victim);
#endif
                // 步骤 1：读取锁链严重度，决定本次产出哪一档人格凝胶。
                ThingDef targetSlimeDef = PersonalityGelUtility.GetPersonalityGelDefForPawn(victim);
                // 步骤 2：生成人格凝胶物品，并把受害者的人格载荷写入其中。
                Thing slime = ThingMaker.MakeThing(targetSlimeDef);
                var comp = slime.TryGetComp<CompPersonalityStore>();
                if (comp == null)
                {
                    Log.Error("[SSC] Personality extraction requires a personality store before stripping the source.");
                    slime.Destroy(DestroyMode.Vanish);
                    return;
                }
                if (comp != null)
                {
                    comp.StorePawnData(victim);
#if SSC_RW17
                    // 快照读取会进入外部回调。受方新近受孕或进入精神状态时，撤回本次凝胶。
                    if (!TryContinueStoredExtraction(victim, slime, mutation, originalComp)) return;
#else
                    if (!mutation.IsCurrent || victim.TryGetComp<CompSexSlaveTraining>() != originalComp) return;
                    PetCatAbilityUtility.DetachAfterExtraction(victim);
                    PetDogAbilityUtility.DetachAfterExtraction(victim);
                    CombatantSpecializationGelUtility.DetachAfterExtraction(victim);
#endif
                }

#if SSC_RW17
                // 地图或位置可在快照回调后失效；原版Spawn可能返回null，失败不能授权后续清源。
                if (GenSpawn.Spawn(slime, victim.Position, victim.Map) == null)
                {
                    if (!slime.Destroyed) slime.Destroy(DestroyMode.Vanish);
                    return;
                }
#else
                GenSpawn.Spawn(slime, victim.Position, victim.Map);
#endif
#if SSC_RW17
                // 放置也可能触发外部回调替换训练组件；已生成的快照不能授权清理后来接管身体的载体。
                if (!TryContinueStoredExtraction(victim, slime, mutation, originalComp) ||
                    !TryTransferBondProgress(victim, slime, originalHealth, originalProgress, detach: false)) return;
                // 1.7只有成功放置并通过末端准入后才清源特化；1.6保留原时序。
                PetCatAbilityUtility.DetachAfterExtraction(victim);
                PetDogAbilityUtility.DetachAfterExtraction(victim);
                CombatantSpecializationGelUtility.DetachAfterExtraction(victim);
                if (!TryContinueStoredExtraction(victim, slime, mutation, originalComp)) return;
                PetSpecializationUtility.DetachRabbitAndFoxAfterExtraction(victim);
                if (!TryContinueStoredExtraction(victim, slime, mutation, originalComp) ||
                    !TryTransferBondProgress(victim, slime, originalHealth, originalProgress, detach: true)) return;
#endif
                // 资格与成长已进入成功生成的凝胶，再清原身体并写当前成长版本。
                // 空壳即使保留主人身份，也不能在以后读档时补回转走的记录。
                if (comp != null)
                {
                    SSCAbilityToggleUtility.ClearPersonalityState(victim);
#if SSC_RW17
                    // 此时凝胶已放置成功，才清原人格偏好；前面的生成失败不应丢失保存值。
                    SSCRomancePreferences.Clear(victim);
                    // 印记已进入成功放置的凝胶，才移出原身体，避免生成失败时丢失收益和永久方向。
                    SSCImprintUtility.Clear(victim);
                    FertilitySpecializationGelUtility.DetachAfterExtraction(victim);
#endif
                    SSCMasterQualificationUtility.ClearPersonalityQualification(victim);
                    SSCMasterProgressionUtility.ClearPersonalityRecord(victim);
                }
                // 步骤 3：剥离社交身份，让身体真正进入空壳状态。
                if (victim.relations != null) victim.relations.ClearAllRelations();

                if (victim.story != null && !victim.story.traits.HasTrait(SSCDefOf.SSC_Trait_PE))
                {
                    victim.story.traits.GainTrait(new Trait(SSCDefOf.SSC_Trait_PE));
                }

                if (victim.skills != null)
                {
                    foreach (var skill in victim.skills.skills)
                    {
                        skill.Level = (skill.def == SkillDefOf.Social) ? 0 : 6;
                        skill.xpSinceLastLevel = 0;
                    }
                }
                // 步骤 4：移除进行中的排泄健康状态，并换成“已排泄完成”的空壳状态。
                var old = victim.health.hediffSet.GetFirstHediffOfDef(SSCDefOf.SSC_PersonalityExcreting);
                if (old != null) victim.health.RemoveHediff(old);

                victim.health.AddHediff(SSCDefOf.SSC_PersonalityExcreted_Done);
                Messages.Message(Strings.Message_PersonalityExcretedComplete(victim.LabelShort), victim, MessageTypeDefOf.NeutralEvent);
            }
        }

#if SSC_RW17
        /// <summary>两条提取入口在回调后共用人格归属和原有准入。失败时撤回本次产物。</summary>
        /// <remarks>同一身体可原地换人格，既要核对作用域凭据，也要核对采集时的训练组件。</remarks>
        internal static bool TryContinueStoredExtraction(Pawn pawn, Thing product,
            SSCPersonalityRuntimeUtility.MutationScope mutation, CompSexSlaveTraining originalComp)
        {
            if (product.Destroyed) return false;
            if (mutation.IsCurrent && pawn.TryGetComp<CompSexSlaveTraining>() == originalComp)
                return SSCPersonalityExcretionAdmission.TryContinueExtraction(pawn, product);
            product.Destroy(DestroyMode.Vanish);
            return false;
        }

        /// <summary>放置后复查凝胶进度。清源时交接进度和解绑后效的剩余时间。</summary>
        internal static bool TryTransferBondProgress(Pawn pawn, Thing product, Pawn_HealthTracker originalHealth,
            Hediff originalProgress, bool detach)
        {
            var store = product.TryGetComp<CompPersonalityStore>();
            var chain = originalProgress as Hediff_ChainOfSexSlave;
            var savedChain = store?.chainHediffData;
            var effect = Hediff_SSCBondReleaseAftereffect.Find(pawn);
            // 同阶成长、同实例换主或替换健康载体都会使已放置的快照失效。
            if (pawn.health != originalHealth || TrainingOutcomeUtility.GetSexSlaveProgress(pawn) != originalProgress ||
                store == null || store.ownerlessProgress != ((originalProgress as Hediff_SSCOwnerlessSlave)?.Severity ?? CompPersonalityStore.NoOwnerlessProgress) ||
                (chain == null ? savedChain != null : savedChain == null || savedChain.masterPawn != chain.LinkedPawn || savedChain.severity != chain.Severity))
            {
                product.Destroy(DestroyMode.Vanish);
                return false;
            }
            if (detach)
            {
                // 清除空壳侧旧关系属于转移人格，标准解绑清理不生成无主进度或新的后效。
                // 两个提取入口都在确认清源时冻结原版倒计时，仅移除本次捕获的实例。
                store.bondReleaseRemainingTicks = originalProgress is Hediff_SSCOwnerlessSlave && effect is { ShouldRemove: false }
                    ? effect.GetComp<HediffComp_Disappears>()?.ticksToDisappear ?? 0
                    : 0;
                if (chain != null) SSCBondUtility.Unbind(pawn);
                else if (originalProgress != null) originalHealth.RemoveHediff(originalProgress);
                if (effect != null && pawn.health == originalHealth && originalHealth.hediffSet.hediffs.Contains(effect))
                    originalHealth.RemoveHediff(effect);
            }
            return true;
        }
#endif

        /// <summary>在植入前清理接收身体残留的恶堕、性奴身份、锁链及专精状态。</summary>
        public static void CleanConsumerData(Pawn consumer)
        {
            if (consumer == null) return;
            if (!SSCPersonalityRuntimeUtility.TryBeginMutation(consumer, out var mutation)) return;
            using (mutation) CleanConsumerDataCore(consumer);
        }

        // 独立清理入口建立作用域；植入入口已持有外层作用域时直接复用此核心，避免嵌套被拒绝。
        /// <summary>复用人格替换作用域清理旧人格；先移出印记锁再清身份，身体开发与外观保持原归属。</summary>
        private static void CleanConsumerDataCore(Pawn consumer)
        {
            SSCAbilityToggleUtility.ClearPersonalityState(consumer);
#if SSC_RW17
            // 清掉接收者旧人格选择；来源缺字段时也不能把这些值混入新人格。
            SSCRomancePreferences.Clear(consumer);
            // 这是移出旧人格，必须早于后续普通身份清理；不为原人格开放解除永久锁的身份操作。
            SSCImprintUtility.Clear(consumer);
            // 无主记录本身锁定身份。先移出旧人格的载体，后面才能写入来源身份。
            var health = consumer.health;
            if (health?.hediffSet != null)
                foreach (var progress in health.hediffSet.hediffs.Where(h =>
                    h is Hediff_SSCOwnerlessSlave or Hediff_SSCBondReleaseAftereffect).ToArray())
                    health.RemoveHediff(progress);
#endif
            // 清宿主时同时封住旧档补建，且必须早于下面的普通身份清理；
            // 后续若来源没有成长，空记录就是植入的最终结果。
            SSCMasterQualificationUtility.ClearPersonalityQualification(consumer);
            SSCMasterProgressionUtility.ClearPersonalityRecord(consumer);
            // 清理准备接收人格的身体，移除残留恶堕、性奴特质和锁链状态。
            var corNeed = consumer.needs?.TryGetNeed<Need_Corruption>();
            if (corNeed != null) corNeed.SetCorruption(0f, true);

#if SSC_RW17
            else SSCIdentityUtility.SyncSexSlaveTraitFromHighestCorruption(consumer);
#else
            TraitDef ssDef = DefDatabase<TraitDef>.GetNamedSilentFail("SexSlaveCraft_SexSlave");
            if (ssDef != null && consumer.story?.traits?.allTraits != null)
            {
                consumer.story.traits.allTraits.RemoveAll(x => x.def == ssDef);
            }
#endif

            SSCBondUtility.Unbind(consumer);
            SSCIdentityUtility.TrySetIdentity(consumer, PawnIdentity.Unset);

            if (SSCDefOf.SSC_Hediff_Bus != null)
            {
                var targetHediff = consumer.health.hediffSet.GetFirstHediffOfDef(SSCDefOf.SSC_Hediff_Bus);
                if (targetHediff != null) consumer.health.RemoveHediff(targetHediff);
            }

            if (SSCDefOf.SSC_Hediff_Bus_Final != null)
            {
                var targetHediff = consumer.health.hediffSet.GetFirstHediffOfDef(SSCDefOf.SSC_Hediff_Bus_Final);
                if (targetHediff != null) consumer.health.RemoveHediff(targetHediff);
            }

            if (SSCDefOf.SSC_Hediff_Cow != null)
            {
                var targetHediff = consumer.health.hediffSet.GetFirstHediffOfDef(SSCDefOf.SSC_Hediff_Cow);
                if (targetHediff != null) consumer.health.RemoveHediff(targetHediff);
            }

            if (SSCDefOf.SSC_Hediff_Cow_Final != null)
            {
                var targetHediff = consumer.health.hediffSet.GetFirstHediffOfDef(SSCDefOf.SSC_Hediff_Cow_Final);
                if (targetHediff != null) consumer.health.RemoveHediff(targetHediff);
            }

            PetSpecializationUtility.RemoveAllPetStates(consumer);
            // 同时清除无终极标记却残留在宿主能力追踪器中的猫、狗技能。
            PetCatAbilityUtility.RemoveAbility(consumer);
            PetDogAbilityUtility.RemoveAbility(consumer);

            // 清除接收身体的普通、有效终极和禁用终极标签。必须在源人格
            // 的方向和进度恢复前完成，避免宿主完成记录或普通严重度混入。
            TrainerSpecializationGelUtility.RemoveAllTrainerStates(consumer);
            CombatantSpecializationGelUtility.RemoveAllStates(consumer);
#if SSC_RW17
            FertilitySpecializationGelUtility.RemoveAllStates(consumer);
            var trainingComp = consumer.TryGetComp<CompSexSlaveTraining>();
            if (trainingComp != null)
            {
                trainingComp.fertilityCareTicks = 0;
                trainingComp.foxResearchPointRemainder = 0d;
            }
#endif
        }

        /// <summary>预检凝胶后替换人格、印记、身份与特化历史，恢复记忆；成功才消耗凝胶，沿原流程处理恢复失败。</summary>
        public static bool InheritEverything(Pawn consumer, CompPersonalityStore data)
        {
            if (consumer == null || data == null) return false;
#if SSC_RW17
            // 多印记、损坏严重度或定型方向与保存身份矛盾时，必须在清空宿主前拒绝。
            if (!SSCImprintUtility.CanRestore(consumer, data))
            { Log.Error("[SSC] Personality insertion has an invalid imprint snapshot."); return false; }
            float ownerlessProgress = data.ownerlessProgress;
            // 已保存的链快照仍可承载进度，即使主人引用在读档时已经丢失。
            // 归属在植入时按主人现况决定，载体和严重度预检则早于清空宿主。
            bool hasSavedChain = data.chainHediffData != null;
            Pawn savedMaster = data.chainHediffData?.masterPawn;
            float savedSeverity = data.chainHediffData?.severity ?? 0f;
            bool hasSavedOwnerless = ownerlessProgress != CompPersonalityStore.NoOwnerlessProgress;
            int savedBondReleaseTicks = hasSavedOwnerless ? data.bondReleaseRemainingTicks : 0;
            HediffDef ownerlessDef = null;
            if (hasSavedOwnerless || hasSavedChain)
            {
                // 先验证来源载荷，宿主的旧进度与锁定状态到实际植入时才会清除。
                ownerlessDef = DefDatabase<HediffDef>.GetNamedSilentFail(Hediff_SSCOwnerlessSlave.DefName);
                // 旧凝胶缺字段视为无记录。损坏的数值、错误方向或两种载体同存都在清除宿主前拒绝。
                if (ownerlessDef?.hediffClass != typeof(Hediff_SSCOwnerlessSlave) ||
                    (hasSavedChain && (hasSavedOwnerless || !float.IsFinite(savedSeverity) || savedSeverity < 0 || savedSeverity > ownerlessDef.maxSeverity)) ||
                    (hasSavedOwnerless && (!float.IsFinite(ownerlessProgress) || ownerlessProgress < 0 || ownerlessProgress > ownerlessDef.maxSeverity)) ||
                    data.sscIdentity != PawnIdentity.Slave ||
                    consumer.health?.hediffSet == null || consumer.TryGetComp<CompSexSlaveTraining>() == null)
                { Log.Error("[SSC] Personality insertion has an invalid ownerless progress snapshot."); return false; }
            }
            var aftereffectDef = Hediff_SSCBondReleaseAftereffect.Definition;
            if ((hasSavedChain || savedBondReleaseTicks > 0) &&
                aftereffectDef?.hediffClass != typeof(Hediff_SSCBondReleaseAftereffect))
                return false;
            // 快照先复制并校验，缺配置表示来源默认；不能把宿主旧选择混入来源。
            SSCRomanceConfig romanceSnapshot = data.romanceConfig?.Copy();
            if (!SSCRomancePreferences.CanRestore(consumer, romanceSnapshot) ||
                consumer.TryGetComp<CompSexSlaveTraining>()?.romanceConfig?.IsSupported == false)
            { Log.Error("[SSC] Personality insertion cannot preserve the romance configuration."); return false; }
#endif
            // 缺失快照不等于合法的空特质人格。
            // 必须在修改身体或消耗凝胶前拒绝此类植入。
            if (consumer.story?.traits?.allTraits == null || data.storedTraits == null)
            {
                Log.Error("[SSC] Personality insertion requires a valid trait snapshot and a humanlike trait tracker.");
                return false;
            }
            if (data.sscIdentity != PawnIdentity.Unset && data.sscIdentity != PawnIdentity.Slave &&
                data.sscIdentity != PawnIdentity.Master)
            {
                Log.Error("[SSC] Personality insertion has an invalid saved SSC identity.");
                return false;
            }
            data.NormalizeMasterQualification();
            // 植入和旧凝胶加工副本都可能尚未经过读档，修改宿主前先解释独立成长版本。
            data.NormalizeMasterProgressionSnapshot();
            if (data.masterQualificationUnlocked && consumer.TryGetComp<CompSexSlaveTraining>() == null)
            {
                Log.Error("[SSC] Personality insertion cannot preserve Master qualification without an SSC training component.");
                return false;
            }

            // 手动主人可能没有永久资格但有成长，必须在清空身体前独立预检。
            if (data.masterGrowthPoints >= 0f && !SSCMasterProgressionUtility.CanCarryRecord(consumer))
            {
                Log.Error("[SSC] Personality insertion cannot preserve Master progression in this body.");
                return false;
            }

            SSCAbilityToggleState toggleSnapshot = data.abilityToggles?.Copy() ?? new SSCAbilityToggleState();
            CompSexSlaveTraining originalComp = consumer.TryGetComp<CompSexSlaveTraining>();
            if (toggleSnapshot.HasEntries && originalComp == null)
            {
                Log.Error("[SSC] Personality insertion cannot preserve personal ability preferences without an SSC training component.");
                return false;
            }
            if (!SSCPersonalityRuntimeUtility.TryBeginMutation(consumer, out var mutation)) return false;
#if SSC_RW17
            object restoredToken = SSCPersonalityRuntimeUtility.Capture(consumer);
            var originalHealth = consumer.health;
            Hediff restoredImprint;
            Hediff originalHollow = null;
            Hediff_SSCOwnerlessSlave restoredOwnerless = null;
            Hediff_ChainOfSexSlave restoredChain = null;
            Hediff_SSCBondReleaseAftereffect restoredAftereffect = null;
            bool lostSavedMaster = false;
            bool ownerlessCommitted = false;
            bool SameRecipient() => mutation.IsCurrent && consumer.health == originalHealth &&
                consumer.TryGetComp<CompSexSlaveTraining>() == originalComp;
            bool OwnerlessProgressRestored() => SameRecipient() &&
                Hediff_SSCOwnerlessSlave.GetPersonalityProgress(consumer) == restoredOwnerless &&
                restoredOwnerless.Severity == ownerlessProgress;
#endif
            using (mutation)
            {
                try
                {
                    // 先移除已排泄完成的空壳状态，开始恢复人格。
                    if (SSCDefOf.SSC_PersonalityExcreted_Done != null)
                    {
                        Hediff doneHediff = consumer.health?.hediffSet?.GetFirstHediffOfDef(SSCDefOf.SSC_PersonalityExcreted_Done);
                        if (doneHediff != null)
                        {
#if SSC_RW17
                            if (ownerlessDef != null) originalHollow = doneHediff;
#endif
                            consumer.health.RemoveHediff(doneHediff);
                        }
                    }
                    // 步骤 1：在恢复新人格前，先清空旧空壳残留数据。
                    CleanConsumerDataCore(consumer);
                    // 步骤 2：开始恢复人格身份卡，首先恢复空壳角色的名字。
                    if (!string.IsNullOrEmpty(data.nickName))
                    {
                        consumer.Name = new NameTriple(data.firstName ?? string.Empty, data.nickName, data.lastName ?? string.Empty);
                    }
                    // 步骤 3：恢复腐化度，让 SSC 的成长系统从原进度继续。
                    if (data.corruptionLevel >= 0 && consumer.needs != null)
                    {
                        var corNeed = consumer.needs.TryGetNeed<Need_Corruption>();
                        if (corNeed != null) corNeed.RestoreCorruption(data.corruptionLevel, data.highestCorruptionLevel);
                    }
                    // 步骤 4：恢复童年/成年背景，并刷新工作限制。
                    if (consumer.story != null)
                    {
                    if (data.childhood != null) consumer.story.Childhood = data.childhood;

                        if (data.adulthood != null)
                        {
                            consumer.story.Adulthood = data.adulthood;
                        }
                        else
                        {
                            if (consumer.ageTracker.AgeBiologicalYears >= 18)
                            {
                                BackstoryDef genericAdult = DefDatabase<BackstoryDef>.GetNamedSilentFail("Colonist");
                                consumer.story.Adulthood = genericAdult;
                            }
                            else
                            {
                                consumer.story.Adulthood = null;
                            }
                        }
                        consumer.Notify_DisabledWorkTypesChanged();
                    }

                    // 步骤 5：旧快照（版本 0）无法可靠辨认基因来源，按已存条目恢复人格特质。
                    // 与版本 1 一样保留宿主基因，不猜测旧数据的来源。
                    PersonalityTraitUtility.RestoreTraits(consumer, data.storedTraits);

#if !SSC_RW17
                    // 旧版本按历史最高恶堕重建派生特质。
                    SSCIdentityUtility.SyncSexSlaveTraitFromHighestCorruption(consumer);
#endif

                    CompSexSlaveTraining trainingComp = consumer.TryGetComp<CompSexSlaveTraining>();
                    if (trainingComp != null)
                    {
                        // 整体替换历史，避免普通方向切换将宿主的旧进度混入新人格。
                        trainingComp.RestoreSpecializationProgress(data.specializationType,
                            data.specializationProgress, data.specializationProgressByType);
#if SSC_RW17
                        trainingComp.fertilityCareTicks = Math.Clamp(data.fertilityCareTicks, 0, 2499);
                        trainingComp.foxResearchPointRemainder = trainingComp.GetUnfinishedFoxResearchPointRemainder(
                            data.foxResearchPointRemainder);
#endif
                        // 原泌乳字段按来源精确覆盖，包括 false；不与人格字典合并或套用身体开关默认。
                        trainingComp.milkProductionEnabled = data.milkProductionEnabled;
                        if (!SSCIdentityUtility.TryRestorePersonalityIdentity(consumer, data.sscIdentity,
                            data.masterQualificationUnlocked))
                        {
                            Log.Error("[SSC] Personality insertion could not restore the saved SSC identity.");
                            return false;
                        }
                    }
#if SSC_RW17
                    // 精确恢复来源印记；无印记来源不继承宿主印记，旧链恢复也不触发分化。
                    // 记下新挂载的实例，后面的绑定恢复、人格写入和凝胶消耗均成功后才考虑发送植入信。
                    if (!SSCImprintUtility.Restore(consumer, data, out restoredImprint))
                    { Log.Error("[SSC] Personality insertion could not restore the imprint."); return false; }
#endif
                    // 身份恢复成功后再重建来源成长；同为主人也不能跳过此步骤。
                    // 无记录来源保持清空，退出主人后的来源则恢复暂停记录；通用标签不能取最大值覆盖它。
                    if (!SSCMasterProgressionUtility.RestoreRecord(consumer, data.masterGrowthPoints))
                    {
                        Log.Error("[SSC] Personality insertion could not restore the saved Master progression.");
                        return false;
                    }
#if SSC_RW17
                    // 仍在本次人格写入作用域内。退出后才恢复能力，避免宿主旧冷却覆盖来源。
                    if (SSCMasterProgressionUtility.GetRecord(consumer) is { } growth)
                        growth.pausedShapeTicks = System.Math.Max(0, data.pausedShapeTicks);
                    if (hasSavedChain)
                    {
                        if (!SameRecipient() || SSCBondUtility.GetChain(consumer) != null) return false;
                        // 凝胶中的人格离体期间没有活跃绑定。只看这次植入时的资格，已复活可恢复原关系。
                        lostSavedMaster = !SSCBondUtility.CanRestorePersonalityMaster(savedMaster, consumer);
                        if (lostSavedMaster) ownerlessProgress = savedSeverity;
                        else if (!SSCBondUtility.RestorePersonalityBindingAtSeverity(savedMaster, consumer, savedSeverity,
                            SameRecipient, out restoredChain)) return false;
                    }
                    if (hasSavedOwnerless || lostSavedMaster)
                    {
                        if (!SameRecipient() ||
                            !SSCIdentityUtility.IsSexSlave(consumer) || TrainingOutcomeUtility.GetSexSlaveProgress(consumer) != null)
                            return false;
                        // 先写精确严重度，再挂载实例。标准 PostAdd 由此直接读取源阶段，并刷新身份锁、行为及自动敏感度。
                        // 先保留待提交的实例引用，挂载回调中断时仍能按该实例撤回本次写入。
                        restoredOwnerless = (Hediff_SSCOwnerlessSlave)HediffMaker.MakeHediff(ownerlessDef, consumer);
                        restoredOwnerless.Severity = ownerlessProgress;
                        originalHealth.AddHediff(restoredOwnerless);
                        if (!OwnerlessProgressRestored()) return false;
                    }
#else
                    // 步骤 6：重建来源已有锁链，让系统继续知道实际主人；1.7专用入口禁止重放首次分化。
                    if (data.chainHediffData?.masterPawn != null && consumer.health != null &&
                        SSCBondUtility.Bind(data.chainHediffData.masterPawn, consumer, true))
                    {
                        Hediff_ChainOfSexSlave chain = SSCBondUtility.GetChain(consumer);
                        if (chain != null)
                        {
                            chain.Severity = data.chainHediffData.severity;
                        }
                    }
#endif
                    // 步骤 7：根据存储的人格数据恢复技能等级、热情和经验。
                    if (consumer.skills != null && data.storedSkills != null)
                    {
                        foreach (var sData in data.storedSkills)
                        {
                            var skill = consumer.skills.GetSkill(sData.def);
                            if (skill != null)
                            {
                                skill.Level = sData.level;
                                skill.xpSinceLastLevel = sData.xp;
                                skill.passion = sData.passion;
                            }
                        }
                    }
                    // 步骤 8：恢复记忆和直接关系，让角色重新拿回原本的社会历史。
                    // 先恢复旧记忆堆，再把直接社交关系重新搭回去。
                    PersonalityMemoryUtility.Restore(consumer, data.storedMemories);
                    if (consumer.relations != null && data.storedRelations != null && data.storedRelations.Count > 0)
                    {
                        consumer.relations.ClearAllRelations();
                        foreach (var relData in data.storedRelations)
                        {
                            if (relData.otherPawn != null && !relData.otherPawn.Destroyed && relData.otherPawn != consumer)
                            {
                                // 旧凝胶可能存有第三方或旧主人关系；实际锁链恢复失败时也不能回放奖励关系。
                                if (relData.def == SSCDefOf.SSC_FlawedLovers &&
                                    !SSCBondRelationUtility.IsValidPair(consumer, relData.otherPawn)) continue;
                                consumer.relations.AddDirectRelation(relData.def, relData.otherPawn);
                            }
                        }
                    }
                    // 步骤 9：重新应用自定义健康状态标签，恢复凝胶保存的模组状态。
                    if (data.hediffTags != null && data.hediffTags.Count > 0 && consumer.health != null)
                    {
                        foreach (var tag in data.hediffTags)
                        {
                            HediffDef hediffDef = tag.Key;
                            float severity = tag.Value;
#if SSC_RW17
                            // 历史／外部凝胶的身体开发、库存、药效和设施标签均由宿主自己的状态接管。
                            if (SSCBodyDevelopmentUtility.IsBodyStateDef(hediffDef) || SSCCorruptionGelProductionUtility.IsBodyStateDef(hediffDef) ||
                                SSCCorruptionGelEffectUtility.IsEffectDef(hediffDef) || HediffComp_SSCCrystalFacility.IsEffectDef(hediffDef)) continue;
                            // 印记和无主进度各有精确恢复入口。扩展配方的普通标签仍走下方的严重度合并规则。
                            if (SSCImprintUtility.IsImprintDef(hediffDef) || FertilitySpecializationUtility.IsTag(hediffDef) ||
                                hediffDef?.defName is Hediff_SSCOwnerlessSlave.DefName or Hediff_SSCBondReleaseAftereffect.DefName) continue;
#endif
                            // 全部 PNA 身体状态留在宿主，历史／外部凝胶中的同类标签也不恢复。
                            // 宿主原有记录及 Need_PNA 值由身体保留，不参与下方最大值合并。
                            // 能力标记也不得按标签还原：偏好由专用容器精确替换，标记在流转结束后派生。
                            if (SSCPnaExposureUtility.IsBodyStateDef(hediffDef) || SSCAbilityToggleUtility.IsMarkerDef(hediffDef)) continue;

                            // 主人经验已由专用标量恢复；跳过历史或外部加入的同名标签，
                            // 防止下方通用最大值合并把无记录或低经验再次替换为宿主旧高经验。
                            if (SSCMasterProgressionUtility.IsProgressionDef(hediffDef)) continue;

                            if (hediffDef == SSCDefOf.SSC_Hediff_Bus || hediffDef == SSCDefOf.SSC_Hediff_Bus_Final)
                            {
                                continue;
                            }

                            if (hediffDef == SSCDefOf.SSC_Hediff_Cow || hediffDef == SSCDefOf.SSC_Hediff_Cow_Final)
                            {
                                continue;
                            }

                            if (PetSpecializationUtility.IsPetTag(hediffDef))
                            {
                                continue;
                            }

                            // 训导官与战斗员标签由下方互斥恢复统一处理。通用路径
                            // 对严重度采取取较大值，会把宿主旧进度并入源人格。
                            if (TrainerSpecializationGelUtility.IsTrainerTag(hediffDef) ||
                                CombatantSpecializationGelUtility.IsCombatantTag(hediffDef))
                            {
                                continue;
                            }

                            if (hediffDef != null)
                            {
                                try
                                {
                                    Log.Warning($"[SSC Tag Debug] 正在尝试将 Tag: {hediffDef.defName} (严重度: {severity}) 注入到 {consumer.LabelShort} 体内...");

                                    Hediff existingHediff = consumer.health.hediffSet.GetFirstHediffOfDef(hediffDef);
                                    if (existingHediff != null)
                                    {
                                        existingHediff.Severity = severity > existingHediff.Severity ? severity : existingHediff.Severity;
                                    }
                                    else
                                    {
                                        Hediff newHediff = consumer.health.AddHediff(hediffDef);
                                        if (newHediff != null)
                                        {
                                            newHediff.Severity = severity > 0f ? severity : 1f;
                                        }
                                    }
                                }
                                catch (Exception ex)
                                {
                                    Log.Error($"[SSC Tag Debug] 注入 Tag 失败: {hediffDef.defName}, pawn={consumer.LabelShort}, err={ex}");
                                }
                            }
                        }

                        BusSpecializationUtility.ApplyExclusiveBusTags(consumer, data);
                        BusSpecializationUtility.ApplyExclusiveCowTags(consumer, data);
                        PetSpecializationUtility.ApplyExclusivePetTags(consumer, data);
                    }
                    else
                    {
                        Log.Warning($"[SSC Tag Debug] ⚠️ 被塞入的这个雕像/凝胶体内，没有任何 Tag 数据！");
                    }

                    // 即使旧凝胶没有任何标签，仍须保证接收身体的训导官标签
                    // 已被清空；有标签时只恢复源人格所持的一个权威状态。
                    // 阶段 2 的外层恢复作用域会在身份、绑定和标签全部就位后
                    // 决定终极标记是否应转为禁用，不能在此处提前维护。
                    TrainerSpecializationGelUtility.ApplyExclusiveTrainerTags(consumer, data);
                    CombatantSpecializationGelUtility.ApplyExclusiveTags(consumer, data);
#if SSC_RW17
                    FertilitySpecializationGelUtility.ApplyExclusiveTags(consumer, data);
                    FertilityAbilityUtility.RestoreCooldown(consumer, data.fertilityConceptionCooldownEndTick);
#endif

                    // 同步组件与刚恢复的健康状态，使凝胶携带的专精立即被识别并可持续训练。
                    CompSexSlaveTraining.ReconcileSpecialization(consumer);

                    // 终极标记与全部人格字段就位后立即恢复技能的剩余冷却。
                    // 只携带绝对结束时间，不复制原身体的 Ability 实例或临时激励。
                    PetCatAbilityUtility.RestoreCooldown(consumer, data.petCatComfortCooldownEndTick);
                    PetDogAbilityUtility.RestoreCooldown(consumer, data.petDogTameCooldownEndTick);

                    // 身份、锁链、专精及其健康回调全部完成后，按当前身体的最终有效链核对 PNA。
                    // 不从凝胶恢复负荷／成瘾或补充需求；仍合法存在的需求保留宿主自己的满足度。
                    SSCPnaExposureUtility.RefreshBodyState(consumer);
                    consumer.needs?.AddOrRemoveNeedsAsAppropriate();

                    if (!mutation.IsCurrent || consumer.TryGetComp<CompSexSlaveTraining>() != originalComp) return false;
                    // 完整恢复成功后精确替换，明确关闭及未知能力键均保留；作用域结束才重新启用能力。
                    SSCAbilityToggleUtility.RestorePreference(consumer, toggleSnapshot);
#if SSC_RW17
                    // 最终人格和锁链已恢复，再精确覆盖来源配置；作用域退出后按最终状态协调。
                    if (!SSCRomancePreferences.Restore(consumer, romanceSnapshot)) return false;
                    if (!mutation.IsCurrent || consumer.TryGetComp<CompSexSlaveTraining>() != originalComp) return false;
                    // 绑定恢复与需求刷新均已完成，由接收者最终身份和需求重建派生特性。
                    SSCIdentityUtility.SyncSexSlaveTraitFromHighestCorruption(consumer);
                    if (!mutation.IsCurrent || consumer.TryGetComp<CompSexSlaveTraining>() != originalComp) return false;
#endif

                    // 健康、专精及能力恢复可能触发后续回调，成功出口再按最终锁链核对一次。
                    // 此处只清理失效关系，不把凝胶里的旧社会历史解释为一次新的仪式奖励。
                    SSCBondRelationUtility.RemoveInvalidRelations(consumer);
#if SSC_RW17
                    // 凝胶内已有后效从保存值续计。此时才发生的原主人失效沿用原版组件的两日初值。
                    if (lostSavedMaster || savedBondReleaseTicks > 0)
                    {
                        if (!OwnerlessProgressRestored()) return false;
                        restoredAftereffect = (Hediff_SSCBondReleaseAftereffect)HediffMaker.MakeHediff(aftereffectDef, consumer);
                        if (restoredAftereffect.GetComp<HediffComp_Disappears>() is not { } timer) return false;
                        if (!lostSavedMaster)
                            timer.ticksToDisappear = Math.Min(savedBondReleaseTicks, timer.ticksToDisappear);
                        originalHealth.AddHediff(restoredAftereffect);
                        if (Hediff_SSCBondReleaseAftereffect.Active(consumer) != restoredAftereffect) return false;
                    }
                    // 健康与关系回调也可能改动记录，消耗凝胶前再核对本次写入的进度载体和归属。
                    if (restoredOwnerless != null && !OwnerlessProgressRestored()) return false;
                    if (restoredChain != null && (!SameRecipient() || SSCBondUtility.GetChain(consumer) != restoredChain ||
                        restoredChain.LinkedPawn != savedMaster || restoredChain.Severity != savedSeverity ||
                        !SSCBondUtility.CanRestorePersonalityMaster(savedMaster, consumer) ||
                        SSCBondUtility.GetBridle(savedMaster)?.targets.Contains(consumer) != true)) return false;
#else
                    Messages.Message(Strings.Message_PersonalityFusionComplete(consumer.LabelShort, data.nickName), consumer, MessageTypeDefOf.NeutralEvent);
#endif

                    if (data.parent != null && !data.parent.Destroyed)
                    {
                        data.parent.Destroy(DestroyMode.Vanish);
                    }
#if SSC_RW17
                    ownerlessCommitted = true;
#endif
                }
                catch (Exception ex)
                {
                    Log.Error($"[SSC] InheritEverything failed for {consumer?.LabelShort ?? "null"}: {ex}");
                    return false;
                }
#if SSC_RW17
                finally
                {
                    // 拒绝或异常只撤回本次挂入的无主进度。凝胶还在时归还原空壳标记，让同一身体可重试。
                    // 仍需持有接收人格、组件及健康载体，避免清理后来接管身体的记录。
                    if (ownerlessDef != null && !ownerlessCommitted && data.parent?.Destroyed != true && SameRecipient())
                    {
                        if (restoredOwnerless != null && originalHealth.hediffSet.hediffs.Contains(restoredOwnerless))
                            originalHealth.RemoveHediff(restoredOwnerless);
                        if (restoredAftereffect != null && originalHealth.hediffSet.hediffs.Contains(restoredAftereffect))
                            originalHealth.RemoveHediff(restoredAftereffect);
                        if (restoredChain != null && SSCBondUtility.GetChain(consumer) == restoredChain && restoredChain.LinkedPawn == savedMaster)
                            SSCBondUtility.Unbind(consumer);
                        if (originalHollow != null && SameRecipient() && !SSCMasterProgressionUtility.IsHollow(consumer))
                            originalHealth.AddHediff(originalHollow);
                    }
                }
#endif
            }
#if SSC_RW17
            Messages.Message(Strings.Message_PersonalityFusionComplete(consumer.LabelShort, data.nickName), consumer, MessageTypeDefOf.NeutralEvent);
            if (SSCPersonalityRuntimeUtility.IsCurrent(consumer, restoredToken) && consumer.TryGetComp<CompSexSlaveTraining>() == originalComp)
            {
                // 人格替换作用域释放后先检查最终恶堕。来源是初始印记时由满值流程通知。
                // 植入信仅接受仍挂载的原恢复实例，因此满值流程新产生的定型印记不会再领一封植入信。
                SSCFullCorruptionImprint.AfterPersonalityRestore(consumer);
                SSCImprintLetters.SendAcquired(consumer, restoredImprint, SSCImprintAcquisition.Implantation);
            }
#endif
            return true;
        }

    }
}
