// AI 辅助生成：通用涂覆伤害，先执行原物理流程，再按本次实际开放伤口投药。
using Verse;

namespace SexSlaveCraft
{
    /// <summary>携液伤害的 XML 扩展；同一处理器通过不同 DamageDef 配置各武器的剂量。</summary>
    public class SSCPnaCoatingExtension : DefModExtension
    {
        /// <summary>归一化基础负荷：0.15 表示 15 个百分点，不是旧枪扩展的原始严重度。</summary>
        public float baseLoad;

        /// <summary>既有高意识抗性快照的定义；严重度保存意识除数，不保存本次药量。</summary>
        public HediffDef recordHediff;

        internal bool IsValid => recordHediff != null && SSCPnaMath.IsFinite(baseLoad) && baseLoad > 0f;
    }

    /// <summary>先完成通用物理伤害，再按本次实际开放伤口输入一次 PNA。</summary>
    /// <remarks>
    /// 三种载体共用此类，伤害、穿甲、伤势及剂量由各自定义配置。
    /// 继承通用 AddInjury，不执行 Stab 工人专有的主动内部命中与内外层伤害分摊，
    /// 也不继承旧 PNA 发射器的固定创伤、有效链无伤与治疗逻辑。
    /// </remarks>
    public class DamageWorker_SSCPnaCoated : DamageWorker_AddInjury
    {
        /// <summary>以一次 Apply 为一次携液命中；多个部位结果只共同决定是否能够投药。</summary>
        /// <remarks>药效配置或目标不合格时仍执行父类，并原样返回其结果，保留原战斗日志与伤势。</remarks>
        public override DamageResult Apply(DamageInfo dinfo, Thing thing)
        {
            // 转移的是物理损伤，不是一次新的药液接触。仍执行同一 AddInjury 流程，
            // 但在任何意识取样、快照、负荷或受药反馈之前结束携液分支。
            if (SSCPnaDamageShareUtility.IsRedirectedHit(thing)) return base.Apply(dinfo, thing);
            Pawn pawn = thing as Pawn;
            var extension = dinfo.Def?.GetModExtension<SSCPnaCoatingExtension>();
            // 无效配置也只禁用药效。物理入口在任一路径都恰好执行一次。
            if (Scribe.mode != LoadSaveMode.Inactive || !SSCPnaExposureUtility.IsValidTarget(pawn) ||
                pawn.RaceProps.body == null || extension?.IsValid != true) return base.Apply(dinfo, thing);

            HediffDef recordDef = extension.recordHediff;
            var resistance = SSCPnaWeaponDoseUtility.Capture(pawn, recordDef);
            float dose = SSCPnaWeaponDoseUtility.FromLoad(extension.baseLoad, resistance);
            var hit = new SSCPnaCoatedHit(pawn);
            DamageResult result = base.Apply(dinfo, thing);
            if (!SSCPnaMath.IsFinite(dose) || dose <= 0f || !HasOpenWound(pawn, result, ref hit)) return result;

            // 原版伤势写入和身体协调都可能同步触发回调，因而不能沿用命中前的身份。
            // 先协调遗留状态，再判主人免疫；锁链分流由共享入口按届时的真实关系处理。
            SSCPnaExposureUtility.RefreshBodyState(pawn);
            bool CanContinue() => Scribe.mode == LoadSaveMode.Inactive &&
                SSCPnaExposureUtility.IsValidTarget(pawn) && !SSCIdentityUtility.IsMaster(pawn) &&
                HasOpenWound(pawn, result, ref hit);
            if (!CanContinue()) return result;

            var exposure = SSCPnaWeaponDoseUtility.Deliver(pawn, dose, recordDef, resistance,
                CanContinue, refreshAfterSnapshot: true);
            // 反馈一次已被接受的真实投送；满负荷时 AddedLoad 为零也应显示，传播伤口不逐个冒心。
            if (exposure.Accepted) SSCPnaWeaponEffectsUtility.ShowAbsorption(pawn);
            return result;
        }

        /// <summary>首批只接原版刺伤与切割伤；反曲弓箭矢的 Arrow 伤害在肉体上产生 Cut。</summary>
        // 检查实际伤势而非最初 DamageDef，因此护甲转钝伤产生的 Bruise／Crush 不会投药。
        // 不用实时 BleedRate 判断：不流血的种族、基因或止血状态不等于没有开放伤口。
        private static bool IsOpenInjury(HediffDef injury)
            => injury?.defName == "Stab" || injury?.defName == "Cut";

        /// <summary>只承认本次结果中、当前仍实际写入受击身体的合格新伤口。</summary>
        /// <remarks>
        /// 原版 Stab／Cut 不合并，实例身份可作为依据；第三方改写伤口合并时须另行适配。
        /// 本方法只读取状态，可在协调、快照写入及共享药效的回调边界重复调用。
        /// </remarks>
        private static bool HasOpenWound(Pawn pawn, DamageResult result, ref SSCPnaCoatedHit hit)
        {
            if (!SSCPnaExposureUtility.IsValidTarget(pawn) || result?.hediffs == null ||
                !result.wounded || result.totalDamageDealt <= 0f) return false;
            // wounded／总伤害只作粗筛，不能单独证明破皮；整次 deflected 也不能直接否决，
            // 因为传播中可能同时存在被挡住的部位和真正形成伤口的部位。
            foreach (Hediff record in result.hediffs)
            {
                // 结果条目可能只是尝试添加的对象，或已被健康回调移除，须核对真实实例。
                if (record == null || record.pawn != pawn || record.Part == null ||
                    !hit.WasEligible(pawn, record) ||
                    !pawn.health.hediffSet.hediffs.Contains(record)) continue;
                // 命中前合格、现在也合格才承认：期间安装人工部位或移除伤口应立即失效。
                if (record is Hediff_Injury injury && IsOpenInjury(injury.def) &&
                    SSCPnaMath.IsFinite(injury.Severity) && injury.Severity > 0f &&
                    SSCPnaWeaponBodyUtility.IsOrganic(pawn, record.Part)) return true;
                // 断肢时原伤口可能已被原版清理，以本次实际留下的新鲜自然缺失确认开口。
                if (record is Hediff_MissingPart missing && missing.IsFresh &&
                    IsOpenInjury(missing.lastInjury) && SSCPnaWeaponBodyUtility.IsOrganic(pawn, record.Part, freshLoss: true)) return true;
            }
            return false;
        }
    }
}
