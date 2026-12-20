// AI 辅助生成
using System;
using System.Runtime.CompilerServices;
using Verse;

namespace SexSlaveCraft
{
    /// <summary>人格归属凭据不存档、不依赖训练组件；同组件原地换人格也使旧请求失效。</summary>
    public static class SSCPersonalityRuntimeUtility
    {
        private sealed class State
        {
            public object Token = new object();
            public MutationScope Mutation;
#if SSC_RW17
            public bool HollowObserved, Hollow;
#endif
        }
        // 凭据只服务当前进程的回调归属；弱引用不延长 Pawn 生命周期，也不额外写入存档。
        private static readonly ConditionalWeakTable<Pawn, State> states = new ConditionalWeakTable<Pawn, State>();
        /// <summary>取得当前进程的人格凭据；弱引用状态不存档、不依赖训练组件的存活。</summary>
        public static object Capture(Pawn pawn) => pawn == null ? null : states.GetOrCreateValue(pawn).Token;
        /// <summary>精确比较原 token，防止同一 Comp 原地换人格后继续使用旧点击。</summary>
        public static bool IsCurrent(Pawn pawn, object token)
            => pawn != null && token != null && ReferenceEquals(Capture(pawn), token);
        /// <summary>只读检查是否处于已取得的替换作用域，不统一暂停身体或关系的实际消费。</summary>
        public static bool IsMutating(Pawn pawn)
            => pawn != null && states.TryGetValue(pawn, out State state) && state.Mutation != null;

#if SSC_RW17
        /// <summary>观察空壳健康事件；真实进入空壳时使旧人格凭据失效，加载基线和重复通知不制造替换。</summary>
        internal static bool ObserveHollow(Pawn pawn, bool hollow, bool baseline = false)
        {
            if (pawn == null || Scribe.mode != LoadSaveMode.Inactive) return false;
            State state = states.GetOrCreateValue(pawn);
            bool changed = !state.HollowObserved || state.Hollow != hollow;
            bool entered = hollow && changed;
            // 先写观察值再撤权，避免健康维护重入时把同一次新增当成第二次人格变化。
            state.HollowObserved = true;
            state.Hollow = hollow;
            if (baseline || state.Mutation != null) return false;
            if (entered)
            {
                // 外部健康事件也能让身体变为空壳，撤销旧凭据及进行中的发作。
                state.Token = new object();
                Building_SSCConversionPod.RevokeFor(pawn);
                MentalState_SSCSlaveBreakdown.CurrentFor(pawn)?.InvalidatePersonality();
            }
            if (changed)
            {
                // 进出空壳都可能不经过身份设置。进入时停表撤权，离开后重新检查在任和阶段。
                SSCMasterProgressionUtility.GetRecord(pawn)?.RefreshMasterAbilities();
                MapComponent_SSCMeditationDecorations.RefreshEligibility(pawn);
                MapComponent_SSCCrystalLamps.RefreshEligibility(pawn);
            }
            return entered;
        }
#endif

        /// <summary>拒绝加载期与重入，开始时立即替换人格 token；不承诺对原人格流程做事务回滚。</summary>
        public static bool TryBeginMutation(Pawn pawn, out MutationScope scope)
        {
            // 拒绝加载期和同 Pawn 的嵌套替换；开始时立即换 token，使旧 UI/事件请求失效。
            scope = null;
            if (pawn == null || Scribe.mode != LoadSaveMode.Inactive) return false;
            State state = states.GetOrCreateValue(pawn);
            if (state.Mutation != null) return false;
            state.Token = new object();
            scope = new MutationScope(pawn, state.Token);
            state.Mutation = scope;
#if SSC_RW17
            // 先占用作用域，再暂停前任冷却和清理其命令。此时不能按身体上尚未更新的身份重新授权。
            SSCMasterProgressionUtility.GetRecord(pawn)?.RefreshMasterAbilities();
            // 读档后发作可能还没重新捕获运行期凭据，立即失效以免认领换入后的人格。
            Building_SSCConversionPod.RevokeFor(pawn);
            MentalState_SSCSlaveBreakdown.CurrentFor(pawn)?.InvalidatePersonality();
            // 已换 token 且已占用替换作用域后，才终止前任待用种子任务，阻止其结果落到换入者。
            SSCImprintUtility.CancelPendingSeedUse(pawn);
            // 即使后续替换失败也不恢复旧命令，持久世代与进程内 token 同时撤销。
            SSCRomanceLifecycle.InvalidatePersonality(pawn);
            // 暂停身体指令的派生效果，不把身体选择清到人格字典或转移到新人格载荷。
            SSCOrgasmSensitivityUtility.NotifyStateChanged(pawn);
            MapComponent_SSCMeditationDecorations.RefreshEligibility(pawn);
            MapComponent_SSCCrystalLamps.RefreshEligibility(pawn);
#endif
            return true;
        }

        public sealed class MutationScope : IDisposable
        {
            private readonly Pawn pawn;
            private readonly object token;
            private bool disposed;
            /// <summary>绑定本次角色和新 token；只有创建它的作用域能够释放该次替换。</summary>
            internal MutationScope(Pawn pawn, object token) { this.pawn = pawn; this.token = token; }
            public bool IsCurrent => !disposed && SSCPersonalityRuntimeUtility.IsCurrent(pawn, token);
            /// <summary>成功、提前退出或异常均释放自身作用域，按最终状态同步派生标记；重复释放无副作用。</summary>
            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                // 只释放自己拥有的作用域，能力在全部人格写入结束后才重新协调标记。
                State state = states.GetOrCreateValue(pawn);
                if (!ReferenceEquals(state.Mutation, this)) return;
                state.Mutation = null;
#if SSC_RW17
                // 植入期间可能已换掉整份成长记录。释放后重新查询，只给最终人格恢复相应的剩余冷却。
                SSCMasterProgressionUtility.GetRecord(pawn)?.RefreshMasterAbilities();
                SSCRomanceLifecycle.Notify(pawn);
                // 全部人格写入结束后，按最终身份／空壳状态恢复当前身体的有效档位。
                SSCOrgasmSensitivityUtility.NotifyStateChanged(pawn);
                // 装备留在原身体上，即使交接中没有穿脱通知，也要按最终身份核对主人免疫。
                CompSSCApparelHediff.RefreshEligibility(pawn);
                // 替换期间曾暂停受药资格，作用域释放后才按当前身份恢复两类结晶设施的效果。
                MapComponent_SSCMeditationDecorations.RefreshEligibility(pawn);
                MapComponent_SSCCrystalLamps.RefreshEligibility(pawn);
#endif
                SSCAbilityToggleUtility.SyncMarkers(pawn);
            }
        }
    }
}
