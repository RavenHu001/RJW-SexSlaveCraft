// AI 辅助生成：分娩调用范围内汇总活产，不保存孕次、不接管出生或临产。
using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace SexSlaveCraft
{
    /// <summary>原版递归、月经循环及RJW出生共享的临时汇总；所有退出均释放，不参与Scribe。</summary>
    internal static class SSCFertilityBirthUtility
    {
        [ThreadStatic] private static Scope current;

        internal sealed class Scope
        {
            internal readonly Scope Parent, Root;
            internal readonly Pawn Mother, Father;
            internal readonly bool HasParents;
            private readonly SSCFertilityPreconceptionContext context;
            private List<Pawn> offspring;
            private bool failed, ended;
            private readonly HashSet<string> warnings = new HashSet<string>();

            /// <summary>固定原人格；同一怀胎者的嵌套出生共用根汇总，其他怀胎者独立处理。</summary>
            internal Scope(Pawn mother, Pawn father, bool hasParents)
            {
                Parent = current; Mother = mother; Father = father; HasParents = hasParents;
                Root = Parent != null && Parent.Mother == mother ? Parent.Root : this;
                // 分娩开始时固定凭据，不冻结开关或培养阶段。同一胎的递归调用沿用最外层身体。
                context = Root == this ? SSCFertilityPreconceptionUtility.Capture(mother) : Root.context;
                current = this;
            }

            /// <summary>
            /// 培养按分娩结算，动物印记按个体结算。只收集成功放置的后代，不要求
            /// Spawned，原版把后代送入远行队也算放置成功。分娩中途不改动健康或训练。
            /// </summary>
            internal void Observe(Pawn baby)
            {
                if (ended || Mother?.RaceProps?.Humanlike != true || baby == null ||
                    baby.Dead || baby.Destroyed || baby.Discarded) return;
                if (baby.RaceProps?.Humanlike == true || baby.RaceProps?.Animal == true)
                    (Root.offspring ??= new List<Pawn>()).Add(baby);
            }

            /// <summary>异常不补造完成；最外层结束时才提交一次培养，之后恢复原临时上下文。</summary>
            internal void Finish(Exception exception)
            {
                if (ended) return;
                ended = true;
                if (exception != null) Root.failed = true;
                current = Parent;
                if (!ReferenceEquals(Root, this) || failed || offspring == null) return;
                // 先按分娩时的资格赋予印记，避免同胎培养刚好解锁开关而追授。
                // 培养本身仍只验证原组件与人格，不额外要求子宫记录或印记开关。
                if (context.Owner?.OffspringImprintEnabled == true)
                    SSCFertilityOffspringUtility.ApplyAnimalImprints(context, offspring);
                // 放置和产后回调之间仍可能失去后代。以本次分娩最终至少一个活产为准，
                // 类人、动物、混合多胎共用同一个根范围；预生成、追加胚胎均不会触发此处。
                if (!offspring.Exists(b => !b.Dead && !b.Destroyed && !b.Discarded) ||
                    Mother == null || Mother.Dead || Mother.Destroyed || Mother.Discarded ||
                    context.Comp == null || Mother.TryGetComp<CompSexSlaveTraining>() != context.Comp ||
                    !SSCPersonalityRuntimeUtility.IsCurrent(Mother, context.PersonalityToken)) return;
                FertilitySpecializationUtility.TryGainProgress(Mother, .08f);
            }

            /// <summary>同次出生只提示一次相同原因；随调用退出释放，不按Pawn长期缓存。</summary>
            internal bool AddWarning(string key) => Root.warnings.Add(key);
        }

        /// <summary>生成预设不保存在这里；只保留出生期间的真实亲代参数和人格领取凭据。</summary>
        internal static Scope Begin(Pawn mother, Pawn father = null, bool hasParents = false)
            => new Scope(mother, father, hasParents);

        /// <summary>月经回退生成没有father参数，从正在执行的原版出生调用取得，不查绑定／伴侣。</summary>
        internal static Pawn CurrentFather(Pawn mother)
        {
            for (Scope scope = current; scope != null; scope = scope.Parent)
                if (scope.Mother == mother && scope.HasParents) return scope.Father;
            return null;
        }

        /// <summary>RJW放置成功后旁路记录；不把仅有存活预生成个体认作已经分娩。</summary>
        internal static void Observe(Pawn mother, Pawn baby)
        {
            if (current != null && current.Mother == mother) current.Observe(baby);
        }

        /// <summary>分娩外的独立生成仍可提示；分娩内按原因去重，不形成长期去重记录。</summary>
        internal static bool ShouldWarn(Pawn mother, string key)
            => current == null || current.Mother != mother || current.AddWarning(key);
    }
}
