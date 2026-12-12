using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using RimWorld;
using Verse;

namespace SexSlaveCraft
{
    // =========================================================
    // 1. 数据存储辅助类 (保持不变)
    // =========================================================

    public class StoredChainHediffData : IExposable
    {
        public float severity;
        public Pawn masterPawn;
        /// <summary>保存或读取锁链的严重度与主人引用，供人格植入时重建绑定关系。</summary>
        public void ExposeData()
        {
            Scribe_Values.Look(ref severity, "severity", 0f);
            Scribe_References.Look(ref masterPawn, "masterPawn", saveDestroyedThings: true);
        }
    }

    public class StoredSkillData : IExposable
    {
        public SkillDef def;
        public int level;
        public float xp;
        public Passion passion;
        /// <summary>保存或读取技能定义、等级、经验和热情。</summary>
        public void ExposeData()
        {
            Scribe_Defs.Look(ref def, "def");
            Scribe_Values.Look(ref level, "level", 0);
            Scribe_Values.Look(ref xp, "xp", 0f);
            Scribe_Values.Look(ref passion, "passion", Passion.None);
        }
    }

    public class StoredRelationData : IExposable
    {
        public PawnRelationDef def;
        public Pawn otherPawn;
        /// <summary>保存或读取直接关系的定义与关联角色引用。</summary>
        public void ExposeData()
        {
            Scribe_Defs.Look(ref def, "def");
            Scribe_References.Look(ref otherPawn, "otherPawn", saveDestroyedThings: true);
        }
    }

    // =========================================================
    // 2. 组件定义
    // =========================================================
    public class CompProperties_PersonalityStore : CompProperties
    {
        /// <summary>将组件配置关联到人格存储组件的实现类型。</summary>
        public CompProperties_PersonalityStore()
        {
            this.compClass = typeof(CompPersonalityStore);
        }
    }

    // =========================================================
    // 3. 主组件逻辑
    // =========================================================
    public partial class CompPersonalityStore : ThingComp
    {
        // --- 基础信息 ---
        public string firstName;
        public string nickName;
        public string lastName;

        // --- 特殊状态 ---
        public bool hasSexSlaveTrait = false;
        public int sexSlaveDegree = 0;
        public PawnIdentity sscIdentity = PawnIdentity.Slave;
        public bool masterQualificationUnlocked;
        public int masterQualificationVersion = CompSexSlaveTraining.CurrentMasterQualificationVersion;
        public float corruptionLevel = -1f;
        public float highestCorruptionLevel = -1f;
        public SexSlaveSpecializationType specializationType = SexSlaveSpecializationType.None;
        public float specializationProgress = 0f;
#if SSC_RW17
        // 凝胶以原始严重度作为无主进度的唯一保存值。体内阶段由接收者按 Hediff 阈值重算。
        // -1 表示无记录或旧凝胶缺字段，0 是保留身份锁的零阶记录。
        internal const float NoOwnerlessProgress = -1f;
        internal float ownerlessProgress = NoOwnerlessProgress;
        // 仅保存清源时剩余的 tick。人格离体期间此值不变，旧凝胶缺字段时为 0。
        internal int bondReleaseRemainingTicks;
        public int fertilityCareTicks;
        internal double foxResearchPointRemainder;
        // 生育技能仅迁移绝对冷却截止tick；不迁移身体预设或孕次。
        public int fertilityConceptionCooldownEndTick;
#endif
        // 空引用表示旧凝胶没有保存历史；空字典表示新快照确实没有任何方向的进度。
        public Dictionary<string, float> specializationProgressByType;
        // 猫技能随人格保存绝对冷却结束 tick；0 表示可用或旧快照缺少此字段。
        public int petCatComfortCooldownEndTick;
        // 狗技能使用同一绝对时间约定；存放及加工期间仍随游戏时钟流逝。
        public int petDogTameCooldownEndTick;
        public bool personalityExcretionCompleted = false;
        public bool milkProductionEnabled = true;

        // --- 复杂数据对象 ---
        public StoredChainHediffData chainHediffData = null;

        // --- 列表数据 ---
        public List<Trait> storedTraits = new List<Trait>();
        // 版本 0：旧快照可能混有原身体基因授予的特质。
        // 版本 1：仅保存普通人格特质，包括暂时受到抑制的条目。
        public int traitSnapshotVersion;
        public List<StoredMemoryData> storedMemories = new List<StoredMemoryData>();
        public List<StoredSkillData> storedSkills = new List<StoredSkillData>();
        public List<StoredRelationData> storedRelations = new List<StoredRelationData>();

        // 背景故事
        public BackstoryDef childhood;
        public BackstoryDef adulthood;

        // 状态标签字典：键为健康状态定义，值为严重度。
        // ---------------------------------------------------------
        public Dictionary<HediffDef, float> hediffTags = new Dictionary<HediffDef, float>();

        // ---------------------------------------------------------
        // 数据保存/读取 (Scribe)
        // ---------------------------------------------------------
        /// <summary>保存或读取人格快照、印记等健康标签及各方向进度，保留旧凝胶缺失历史的标记。</summary>
        public override void PostExposeData()
        {
            base.PostExposeData();

            // 基础值
            Scribe_Values.Look(ref firstName, "firstName");
            Scribe_Values.Look(ref nickName, "nickName");
            Scribe_Values.Look(ref lastName, "lastName");
            Scribe_Values.Look(ref hasSexSlaveTrait, "hasSexSlaveTrait", false);
            Scribe_Values.Look(ref sexSlaveDegree, "sexSlaveDegree", 0);
            Scribe_Values.Look(ref sscIdentity, "sscIdentity", PawnIdentity.Slave);
            Scribe_Values.Look(ref masterQualificationUnlocked, "masterQualificationUnlocked", false);
            Scribe_Values.Look(ref masterQualificationVersion, "masterQualificationVersion", 0);
            // 独立保存成长标量与格式版本；身份已读入，成长模块在 PostLoadInit 解释旧凝胶。
            ExposeMasterProgressionSnapshot();
            ExposeAbilityToggleSnapshot();
#if SSC_RW17
            // 凝胶只携带浪漫偏好，来源载体的命令及授权世代留在原执行上下文。
            ExposeRomanceSnapshot();
#endif
            Scribe_Values.Look(ref corruptionLevel, "corruptionLevel", -1f);
            Scribe_Values.Look(ref highestCorruptionLevel, "highestCorruptionLevel", -1f);
            Scribe_Values.Look(ref specializationType, "specializationType", SexSlaveSpecializationType.None);
            Scribe_Values.Look(ref specializationProgress, "specializationProgress", 0f);
#if SSC_RW17
            // float 走原版 Scribe 的往返精度，植入时再核对范围及身份。读档不补建进度。
            Scribe_Values.Look(ref ownerlessProgress, "sscOwnerlessProgress", NoOwnerlessProgress);
            Scribe_Values.Look(ref bondReleaseRemainingTicks, "sscBondReleaseRemainingTicks", 0);
            Scribe_Values.Look(ref fertilityCareTicks, "fertilityCareTicks", 0);
            Scribe_Values.Look(ref foxResearchPointRemainder, "foxResearchPointRemainder", 0d);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                foxResearchPointRemainder = CompSexSlaveTraining.NormalizeFoxResearchPointRemainder(foxResearchPointRemainder);
            Scribe_Values.Look(ref fertilityConceptionCooldownEndTick, "fertilityConceptionCooldownEndTick", 0);
            if (Scribe.mode == LoadSaveMode.PostLoadInit) fertilityCareTicks = Math.Clamp(fertilityCareTicks, 0, 2499);
#endif
            Scribe_Collections.Look(ref specializationProgressByType, "specializationProgressByType", LookMode.Value, LookMode.Value);
            Scribe_Values.Look(ref petCatComfortCooldownEndTick, "petCatComfortCooldownEndTick", 0);
            Scribe_Values.Look(ref petDogTameCooldownEndTick, "petDogTameCooldownEndTick", 0);
            Scribe_Values.Look(ref personalityExcretionCompleted, "personalityExcretionCompleted", false);
            Scribe_Values.Look(ref milkProductionEnabled, "milkProductionEnabled", true);

            // 复杂对象
            Scribe_Deep.Look(ref chainHediffData, "chainHediffData");

            // 列表
            Scribe_Collections.Look(ref storedTraits, "storedTraits", LookMode.Deep);
            Scribe_Values.Look(ref traitSnapshotVersion, "traitSnapshotVersion", 0);
            Scribe_Collections.Look(ref storedMemories, "storedMemories", LookMode.Deep);
            Scribe_Collections.Look(ref storedSkills, "storedSkills", LookMode.Deep);
            Scribe_Collections.Look(ref storedRelations, "storedRelations", LookMode.Deep);

            // 背景故事定义
            Scribe_Defs.Look(ref childhood, "childhood");
            Scribe_Defs.Look(ref adulthood, "adulthood");

            // 保存状态标签字典。
            // 使用定义引用模式保存键，使用数值模式保存严重度。
            // 1.7印记的形态直接由这条 Def 引用保存，不另写永久身份锁字段。
            Scribe_Collections.Look(ref hediffTags, "hediffTags", LookMode.Def, LookMode.Value);

            // 防止读档后字典为null导致报错
            if (Scribe.mode == LoadSaveMode.PostLoadInit && hediffTags == null)
            {
                hediffTags = new Dictionary<HediffDef, float>();
            }
            if (Scribe.mode == LoadSaveMode.PostLoadInit) NormalizeMasterQualification();
        }

        /// <summary>旧主人凝胶一次性补资格；新格式的 Master + false 必须保持未解锁。</summary>
        public void NormalizeMasterQualification()
        {
            if (masterQualificationVersion >= CompSexSlaveTraining.CurrentMasterQualificationVersion) return;
            masterQualificationUnlocked = sscIdentity == PawnIdentity.Master;
            masterQualificationVersion = CompSexSlaveTraining.CurrentMasterQualificationVersion;
        }

        // ---------------------------------------------------------
        // 界面显示信息
        // ---------------------------------------------------------
        /// <summary>生成凝胶检查文字；除原摘要外，1.7单列印记形态与永久身份锁，不将其表示为培养进度。</summary>
        public override string CompInspectStringExtra()
        {
            string info = Strings.Inspect_Personality(nickName ?? Strings.Inspect_PersonalityNone);
            if (hasSexSlaveTrait) info += Strings.Inspect_SexSlaveTag;

            if (storedRelations != null && storedRelations.Count > 0)
            {
                info += Strings.Inspect_RelationsCount(storedRelations.Count);
            }

            if (chainHediffData != null && chainHediffData.masterPawn != null)
            {
                info += Strings.Inspect_BelongsTo(chainHediffData.masterPawn.LabelShort);
            }

            // 显示状态标签信息。
            if (hediffTags != null && hediffTags.Count > 0)
            {
                info += Strings.Inspect_ExtraStatus;
                foreach (var pair in hediffTags)
                {
#if SSC_RW17
                    // 印记严重度固定为1，不是100%的培养进度；统一留给下方形态与锁说明呈现。
                    if (SSCImprintUtility.IsImprintDef(pair.Key)) continue;
#endif
                    info += $"\n - {pair.Key.LabelCap}: {pair.Value.ToStringPercent()}";
                }
            }
#if SSC_RW17
            // 从凝胶本身读取，即使尚未分配接收身体，也能说明来源人格的永久方向。
            info += "\n" + SSCImprintUtility.GelLabel(this);
#endif

            return info;
        }

        // ---------------------------------------------------------
        // 核心功能：数据深拷贝 (CopyFrom)
        // ---------------------------------------------------------
        /// <summary>建立独立人格载荷副本；保留印记Def与严重度、特化历史和记忆，不重新分化或共享可变字典。</summary>
        public void CopyFrom(CompPersonalityStore other)
        {
            if (other == null) return;

            // 1. 基础值复制
            this.firstName = other.firstName;
            this.nickName = other.nickName;
            this.lastName = other.lastName;
            this.hasSexSlaveTrait = other.hasSexSlaveTrait;
            this.sexSlaveDegree = other.sexSlaveDegree;
            this.sscIdentity = other.sscIdentity;
            this.masterQualificationUnlocked = other.masterQualificationUnlocked;
            this.masterQualificationVersion = other.masterQualificationVersion;
            // 所有普通复制和加工经过此入口，保留经验及旧格式版本，不共享健康实例。
            CopyMasterProgressionSnapshot(other);
            // 普通复制和配方加工共享该入口，但各凝胶必须持有独立的原始开关字典。
            CopyAbilityToggleSnapshot(other);
#if SSC_RW17
            // 凝胶加工属于人格复制；只有新生克隆采用恢复默认的例外。
            CopyRomanceSnapshot(other);
#endif
            this.corruptionLevel = other.corruptionLevel;
            this.highestCorruptionLevel = other.highestCorruptionLevel;
            this.specializationType = other.specializationType;
            this.specializationProgress = other.specializationProgress;
#if SSC_RW17
            // 加工只复制标量，产物随后替换专精标签时不影响来源严重度。
            ownerlessProgress = other.ownerlessProgress;
            bondReleaseRemainingTicks = other.bondReleaseRemainingTicks;
            this.fertilityCareTicks = Math.Clamp(other.fertilityCareTicks, 0, 2499);
            foxResearchPointRemainder = CompSexSlaveTraining.NormalizeFoxResearchPointRemainder(other.foxResearchPointRemainder);
            this.fertilityConceptionCooldownEndTick = other.fertilityConceptionCooldownEndTick;
#endif
            this.specializationProgressByType = other.specializationProgressByType == null
                ? null
                : new Dictionary<string, float>(other.specializationProgressByType);
            // 加工只复制截止时间，不在新凝胶上重新启动或冻结冷却。
            this.petCatComfortCooldownEndTick = other.petCatComfortCooldownEndTick;
            this.petDogTameCooldownEndTick = other.petDogTameCooldownEndTick;
            this.personalityExcretionCompleted = other.personalityExcretionCompleted;
            this.milkProductionEnabled = other.milkProductionEnabled;
            this.childhood = other.childhood;
            this.adulthood = other.adulthood;

            // 2. 复杂对象复制
            if (other.chainHediffData != null)
            {
                this.chainHediffData = new StoredChainHediffData
                {
                    severity = other.chainHediffData.severity,
                    masterPawn = other.chainHediffData.masterPawn
                };
            }
            else
            {
                this.chainHediffData = null;
            }

            // 3. 复制列表，为保存的数据建立独立实例。
            // 缺失快照必须保留为 null，不能转成合法空列表，
            // 否则植入时会误清空接收者的普通特质。
            this.storedTraits = other.storedTraits?
                .Where(t => t?.def != null)
                .Select(t => new Trait(t.def, t.Degree, t.ScenForced))
                .ToList();
            this.traitSnapshotVersion = other.traitSnapshotVersion;

            this.storedSkills.Clear();
            if (other.storedSkills != null)
            {
                foreach (var s in other.storedSkills)
                    this.storedSkills.Add(new StoredSkillData { def = s.def, level = s.level, xp = s.xp, passion = s.passion });
            }

            this.storedMemories.Clear();
            if (other.storedMemories != null)
            {
                foreach (var m in other.storedMemories)
                {
                    if (m != null) this.storedMemories.Add(PersonalityMemoryUtility.Copy(m));
                }
            }

            this.storedRelations.Clear();
            if (other.storedRelations != null)
            {
                foreach (var r in other.storedRelations)
                    this.storedRelations.Add(new StoredRelationData { def = r.def, otherPawn = r.otherPawn });
            }

            // 4. 复制状态标签字典。
            // 印记沿原 Def＋数值复制到新字典，复制行为本身不发放资格或触发首次绑定定型。
            this.hediffTags.Clear();
            if (other.hediffTags != null)
            {
                foreach (var pair in other.hediffTags)
                {
#if SSC_RW17
                    // 加工／复制剔除身体开发、凝胶库存、药效和设施派生状态，保留原载荷。
                    if (SSCBodyDevelopmentUtility.IsBodyStateDef(pair.Key) || SSCCorruptionGelProductionUtility.IsBodyStateDef(pair.Key) ||
                        SSCCorruptionGelEffectUtility.IsEffectDef(pair.Key) || HediffComp_SSCMeditationDecoration.IsEffectDef(pair.Key)) continue;
#endif
                    // 能力标记不是人格标签；由独立偏好与接收身体的最终身份重新派生。
                    if (SSCAbilityToggleUtility.IsMarkerDef(pair.Key)) continue;
                    this.hediffTags.Add(pair.Key, pair.Value);
                }
            }
        }

        // ---------------------------------------------------------
        // 状态标签操作接口
        // ---------------------------------------------------------
        /// <summary>写入或更新指定健康状态标签的严重度。</summary>
        public void SetTag(HediffDef def, float severity)
        {
            if (hediffTags == null) hediffTags = new Dictionary<HediffDef, float>();
            if (hediffTags.ContainsKey(def))
                hediffTags[def] = severity;
            else
                hediffTags.Add(def, severity);
        }

        /// <summary>读取指定标签的严重度，不存在时返回零。</summary>
        public float GetTagSeverity(HediffDef def)
        {
            if (hediffTags != null && hediffTags.TryGetValue(def, out float val)) return val;
            return 0f;
        }

        /// <summary>从人格快照中移除指定健康状态标签。</summary>
        public void RemoveTag(HediffDef def)
        {
            if (hediffTags != null && hediffTags.ContainsKey(def)) hediffTags.Remove(def);
        }

        /// <summary>判断人格快照是否包含指定健康状态标签。</summary>
        public bool HasTag(HediffDef def)
        {
            return hediffTags != null && hediffTags.ContainsKey(def);
        }

        // ---------------------------------------------------------
        // 核心功能：存储角色数据
        // ---------------------------------------------------------
        /// <summary>采集身份、技能、记忆、普通特质、关系、印记及特化进度，生成与原身体独立的人格快照。</summary>
        public void StorePawnData(Pawn p)
        {
            if (p == null) return;

            // 1. 存名字
            if (p.Name is NameTriple triple)
            {
                this.firstName = triple.First;
                this.nickName = triple.Nick;
                this.lastName = triple.Last;
            }
            else
            {
                this.nickName = p.Name.ToString();
            }

            // 2. 存特殊特质
            var ssTrait = p.story?.traits?.allTraits.FirstOrDefault(x => x.def.defName == "SexSlaveCraft_SexSlave");
            if (ssTrait != null)
            {
                this.hasSexSlaveTrait = true;
                this.sexSlaveDegree = ssTrait.Degree;
            }

            // 3. 保存恶堕数据。
            if (p.needs != null)
            {
                var corNeed = p.needs.TryGetNeed<Need_Corruption>();
                if (corNeed != null)
                {
                    this.corruptionLevel = corNeed.CurLevelPercentage;
                    this.highestCorruptionLevel = corNeed.HighestCorruptionLevel;
                }
            }

            // 4. 保存当前性奴化载体。
#if SSC_RW17
            // 重复采集时覆盖上次的进度和绑定。锁链优先，体内交接时残留的无主记录不会进入快照。
            chainHediffData = null;
            ownerlessProgress = Hediff_SSCOwnerlessSlave.GetPersonalityProgress(p)?.Severity ?? NoOwnerlessProgress;
            bondReleaseRemainingTicks = 0;
#endif
            var chainHediff = p.health.hediffSet.hediffs.FirstOrDefault(x => x.def.defName == "Hediff_ChainOfSexSlave");
            if (chainHediff is HediffWithTarget hTarget)
            {
                this.chainHediffData = new StoredChainHediffData
                {
                    severity = chainHediff.Severity,
                    masterPawn = hTarget.target as Pawn
                };
            }

            // 5. 存技能
            storedSkills.Clear();
            if (p.skills != null)
            {
                foreach (var s in p.skills.skills)
                {
                    storedSkills.Add(new StoredSkillData
                    {
                        def = s.def,
                        level = s.Level,
                        xp = s.xpSinceLastLevel,
                        passion = s.passion
                    });
                }
            }

            // 6. 存记忆
            storedMemories.Clear();
            if (p.needs?.mood?.thoughts?.memories != null)
            {
                foreach (var mem in p.needs.mood.thoughts.memories.Memories)
                {
                    if (mem == null || mem.def == null) continue;

#if SSC_RW17
                    // SSC 暂存候选尚未提交，采集会明确返回空；不把空项计入凝胶的历史条数。
                    var capturedMemory = PersonalityMemoryUtility.Capture(mem);
                    if (capturedMemory != null) storedMemories.Add(capturedMemory);
#else
                    storedMemories.Add(PersonalityMemoryUtility.Capture(mem));
#endif
                }
            }

            CompSexSlaveTraining trainingComp = p.TryGetComp<CompSexSlaveTraining>();
            SSCMasterQualificationMigration.MigratePawn(p);
            // 每次采集覆盖旧值，缺少组件也不能保留这份凝胶上一次的资格。
            masterQualificationUnlocked = trainingComp?.masterQualificationUnlocked ?? false;
            masterQualificationVersion = CompSexSlaveTraining.CurrentMasterQualificationVersion;
            // 抽取清源前采集成长，即使当前已退出主人也保存其暂停记录；无记录覆盖旧快照。
            CaptureMasterProgression(p);
            // 暂停/退出身份的开启值同样要迁移，不能只采集当前显示的标记。
            CaptureAbilityToggles(p);
#if SSC_RW17
            // 即使来源退阶或解绑，也采集原始选择，不能以当前规则是否生效筛掉数据。
            CaptureRomance(p);
#endif
            specializationProgressByType = trainingComp?.ExportSpecializationProgress()
                ?? new Dictionary<string, float>();
            petCatComfortCooldownEndTick = PetCatAbilityUtility.CaptureCooldownDeadline(p);
            // 每次重新采集都覆盖旧值；没有有效狗终极资格或实际冷却时记为零。
            petDogTameCooldownEndTick = PetDogAbilityUtility.CaptureCooldownDeadline(p);
            if (trainingComp != null)
            {
                sscIdentity = trainingComp.pawnIdentity;
                specializationType = trainingComp.specializationType;
                specializationProgress = trainingComp.specializationProgress;
                // 泌乳保留独立旧字段；此条件分支沿旧行为，缺 Comp 时不改写复用凝胶已有的原字段。
                milkProductionEnabled = trainingComp.milkProductionEnabled;
            }
            personalityExcretionCompleted = false;

            // 基因及其授予特质属于身体。被抑制的普通特质仍属于人格，
            // 保存定义/等级，在新身体上重新决定是否受抑制。
            storedTraits = PersonalityTraitUtility.CaptureTraits(p);
            traitSnapshotVersion = 1;

            // 8. 存社会关系
            storedRelations.Clear();
            if (p.relations != null && p.relations.DirectRelations != null)
            {
                foreach (var rel in p.relations.DirectRelations)
                {
                    if (rel.otherPawn != null)
                    {
                        storedRelations.Add(new StoredRelationData
                        {
                            def = rel.def,
                            otherPawn = rel.otherPawn
                        });
                    }
                }
            }

            // 9. 背景故事
            if (p.story != null)
            {
                this.childhood = p.story.Childhood;
                this.adulthood = p.story.Adulthood;
            }

            // ---------------------------------------------------------
            // 10. 收集角色已有的专精状态标签，存入新凝胶。
            // ---------------------------------------------------------
            if (this.hediffTags == null) this.hediffTags = new Dictionary<HediffDef, float>();
            this.hediffTags.Clear();

            // 遍历特化配方，但排除全部 PNA 身体状态；负荷、成瘾、强化及产出记录留在原身体。
            // Need_PNA 的满足度不进入此标签字典，也不新增人格侧的需求快照。
            foreach (var recipe in DefDatabase<RecipeDef>.AllDefs.OfType<RecipeDef_PSTag>())
            {
#if SSC_RW17
                // 身体开发、凝胶库存、药效和设施派生状态留在身体。无主记录由独立字段承接。
                if (SSCBodyDevelopmentUtility.IsBodyStateDef(recipe.hediffToAdd) || SSCCorruptionGelProductionUtility.IsBodyStateDef(recipe.hediffToAdd) ||
                    SSCCorruptionGelEffectUtility.IsEffectDef(recipe.hediffToAdd) || HediffComp_SSCMeditationDecoration.IsEffectDef(recipe.hediffToAdd) ||
                    recipe.hediffToAdd?.defName is Hediff_SSCOwnerlessSlave.DefName or Hediff_SSCBondReleaseAftereffect.DefName) continue;
#endif
                if (recipe.hediffToAdd != null && !SSCPnaExposureUtility.IsBodyStateDef(recipe.hediffToAdd) &&
                    !SSCAbilityToggleUtility.IsMarkerDef(recipe.hediffToAdd))
                {
                    // 在角色身上查找配方对应的健康状态。
                    Hediff existingTag = p.health.hediffSet.GetFirstHediffOfDef(recipe.hediffToAdd);

                    if (existingTag != null)
                    {
                        // 找到后，保存它和它的严重度
                        this.hediffTags[recipe.hediffToAdd] = existingTag.Severity;
                    }
                }
            }

            BusSpecializationUtility.StoreExclusiveBusTags(this, p);
            BusSpecializationUtility.StoreExclusiveCowTags(this, p);
            PetSpecializationUtility.StoreExclusivePetTags(this, p);

            // 训导官的禁用终极标记没有配方输出，通用枚举无法发现。
            // 显式保存还会归并普通/有效/禁用三种互斥状态，并以组件
            // 的当前进度作为普通标签的权威值。
            TrainerSpecializationGelUtility.StoreExclusiveTrainerTags(this, p);
            CombatantSpecializationGelUtility.StoreExclusiveTags(this, p);
#if SSC_RW17
            fertilityCareTicks = Math.Clamp(trainingComp?.fertilityCareTicks ?? 0, 0, 2499);
            foxResearchPointRemainder = trainingComp?.GetUnfinishedFoxResearchPointRemainder(
                trainingComp.foxResearchPointRemainder) ?? 0d;
            FertilitySpecializationGelUtility.StoreExclusiveTags(this, p);
            fertilityConceptionCooldownEndTick = FertilityAbilityUtility.CaptureCooldown(p);
#endif
#if SSC_RW17
            // 印记没有配方输出，通用配方枚举不会发现；最后显式采集并覆盖复用载荷中的旧印记。
            SSCImprintUtility.Store(this, p);
#endif
        }
    }
}
