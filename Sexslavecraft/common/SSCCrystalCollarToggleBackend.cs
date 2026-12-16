using Verse;

namespace SexSlaveCraft
{
    /// <summary>穿戴决定设备的作用对象。玩家可否遥控只影响编辑权限，不参与自然衰减求值。</summary>
    internal sealed class SSCCrystalCollarToggleBackend : SSCAbilityToggleBackend
    {
        private static readonly SSCCrystalCollarToggleBackend Instance = new SSCCrystalCollarToggleBackend();

        // 注册表只持有定义，实物字段由 CompSSCCrystalCollar 负责读写。
        // Unset 不要求佩戴者具有 SSC 身份，普通殖民者和我方囚犯也走这个后端。
        internal static SSCAbilityToggleDefinition Define(string id, int order, bool initial = false) =>
            new SSCAbilityToggleDefinition(id, SSCAbilityToggleGroup.Collar, PawnIdentity.Unset,
                id + "_Label", id + "_Tip", defaultEnabled: initial, backend: Instance, order: order,
                visibleRule: pawn => Supports(id) && CompSSCCrystalCollar.WornBy(pawn) != null);

        // 这里只验证设备支持的控制项。允许发作是一项许可，佩戴者当下不满足发作条件时也能预设。
        private static bool Supports(string id) =>
            id is CompSSCCrystalCollar.Hypnosis or CompSSCCrystalCollar.Maintenance or CompSSCCrystalCollar.Breakdown;

        // 指令由玩家遥控，不依赖征召、清醒、行动能力或角色当前能否接取任务。
        internal static bool CanControl(Pawn pawn) =>
            pawn != null && !pawn.Dead && !pawn.Destroyed && !pawn.Discarded &&
            !SSCPersonalityRuntimeUtility.IsMutating(pawn) &&
            (pawn.IsPrisoner ? pawn.HostFaction?.IsPlayer == true : pawn.Faction?.IsPlayer == true);

        // 框架会核对角色、训练组件和人格。这里额外核对本次佩戴，阻止将旧操作交给换入的项圈。
        public override object CaptureOwner(Pawn pawn) => CompSSCCrystalCollar.WornBy(pawn)?.WearToken;

        public override bool IsOwnerCurrent(Pawn pawn, object owner) =>
            owner != null && ReferenceEquals(owner, CaptureOwner(pawn));

        public override bool GetEnabled(Pawn pawn, SSCAbilityToggleDefinition definition) =>
            CompSSCCrystalCollar.WornBy(pawn)?.Read(definition.Id) == true;

        public override string ActivationFailure(Pawn pawn, SSCAbilityToggleDefinition definition)
        {
            if (!Supports(definition.Id) || CompSSCCrystalCollar.WornBy(pawn) == null)
                return SSCAbilityToggleUtility.Reason("Unavailable");
            // 主人可预设开关，三个选择都保存在实物上，转交时由新佩戴者的资格决定是否生效。
            if (SSCIdentityUtility.IsMaster(pawn))
                return "SSC_Collar_MasterInactive".Translate().ToString();
            if (definition.Id == CompSSCCrystalCollar.Hypnosis && !SSCCorruptionGelEffectUtility.CanReceive(pawn))
                return "SSC_Collar_HypnosisInactive".Translate().ToString();
            return null;
        }

        // 查询和提交共用相同的授权条件。阵营或监管关系可能在操作期间改变，
        // 此时佩戴凭据与人格都还有效，仍须拒绝先前的控制请求。
        private static CompSSCCrystalCollar EditableCollar(Pawn pawn, SSCAbilityToggleDefinition definition) =>
            Supports(definition.Id) && CanControl(pawn) ? CompSSCCrystalCollar.WornBy(pawn) : null;

        public override string ChangeFailure(Pawn pawn, SSCAbilityToggleDefinition definition, bool enabled) =>
            EditableCollar(pawn, definition) != null ? null : SSCAbilityToggleUtility.Reason("Unavailable");

        public override void SetEnabled(Pawn pawn, SSCAbilityToggleDefinition definition, bool enabled) =>
            TrySetEnabled(pawn, definition, enabled, out _);

        // 基类兼容旧的 void setter，默认会报告成功。项圈有拒绝路径，必须把最终结果传回窗口。
        public override bool TrySetEnabled(Pawn pawn, SSCAbilityToggleDefinition definition, bool enabled, out string reason)
        {
            var collar = EditableCollar(pawn, definition);
            if (collar == null)
            {
                reason = SSCAbilityToggleUtility.Reason("Unavailable");
                return false;
            }
            collar.Set(definition.Id, enabled);
            reason = null;
            return true;
        }
    }
}
