// AI 辅助生成
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace SexSlaveCraft
{
    // 后三种都是停止计时、等待释放的决定。正常完成写入有效项，中止只结算催眠和折算后效，
    // 归属撤销则不结算。放置失败不改变决定，重试也不重新付费。
    internal enum SSCConversionPhase { Running, Completed, Aborted, Revoked }

    /// <summary>
    /// 一次已付款的疗程。进度只记录通电工作量，断电无需另存状态。
    /// Completed 和 Aborted 都可能因落点受阻而继续留在舱内，不能退回运行态。
    /// </summary>
    internal sealed class SSCConversionPlan : IExposable
    {
        // 只存稳定键。等级以十进制文本显式写出，缺字段和解析失败都不能被当作合法的 0 级。
        private sealed class SavedTrait : IExposable
        {
            private string defName, degree;

            public SavedTrait() { }
            internal SavedTrait(SSCBeautyTraitKey key)
            {
                defName = key.DefName;
                degree = key.Degree.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            internal SSCBeautyTraitKey? Key => !defName.NullOrEmpty() &&
                int.TryParse(degree, System.Globalization.NumberStyles.Integer,
                    System.Globalization.CultureInfo.InvariantCulture, out int value) ? new(defName, value) : null;

            public void ExposeData()
            {
                Scribe_Values.Look(ref defName, "defName");
                Scribe_Values.Look(ref degree, "degree");
            }
        }

        // 存档记录稳定的项目名、档位、原报价和可选的身体目标。项目被移除时保留这一行，供结算跳过，
        // 不依赖当前 XML 重新计算已付总价、执行顺序和工时。
        private sealed class SavedItem : IExposable
        {
            private string project;
            private int tier, cost;
            private SSCConversionMeasure measure;
            private float before, after;
            private bool invalidated;
            // 首批心智项目及旧档没有该字段。身体项目必须保留付款时的清单，不能在 Bind 时补选。
            private List<SSCConversionTarget> targets;
            // 付款时的方向，旧疗程默认 None。恢复时不能从当前训练组件补选。
            private SexSlaveSpecializationType specialization;
            // 文化实例属于世界，按原版加载 ID 保存。读档不按名称、菜单顺序或主流文化补选。
            private string sourceIdeoId, targetIdeoId;
            private SavedTrait targetTrait;
            private List<SavedTrait> removedTraits;

            public SavedItem() { }

            internal SavedItem(SSCConversionPreview item)
            {
                project = item.Selection.Project.defName;
                tier = item.Selection.Tier;
                measure = item.Measure;
                before = item.Before;
                after = item.After;
                cost = item.PnaCost;
                targets = item.Targets;
                specialization = item.Specialization;
                sourceIdeoId = item.SourceIdeoId;
                targetIdeoId = item.Selection.TargetIdeoId;
                if (item.Selection.TargetTrait is { } key)
                {
                    targetTrait = new SavedTrait(key);
                    removedTraits = item.RemovedTraits?.Select(t => new SavedTrait(t)).ToList();
                }
            }

            internal SSCConversionPreview Restore(Pawn pawn)
            {
                // 保留行、档位和费用。已失效的行与已移除的 Def 走同一条跳过路径，
                // 不能因为读档生成了新的访客跟踪器或需求对象就重新获得写入权限。
                var def = invalidated || project.NullOrEmpty()
                    ? null : DefDatabase<SSCConversionProjectDef>.GetNamedSilentFail(project);
                if (measure == SSCConversionMeasure.BeautyTrait)
                {
                    var key = targetTrait?.Key;
                    var removed = removedTraits?.All(t => t?.Key != null) == true
                        ? removedTraits.Select(t => t.Key.Value).ToArray() : null;
                    SSCBeautyTraitChange change = null;
                    // 仅首次绑定可重建运行期引用。缺失清单不同于确认过的空清单。
                    if (def?.Worker is not ConversionWorker_BeautyTrait || !key.HasValue || removed == null ||
                        SSCBeautyTraitUtility.Preview(pawn, key.Value, out change, out _) != SSCBeautyTraitStatus.Ready ||
                        !removed.SequenceEqual(change.Removed))
                    {
                        invalidated = true;
                        change = null;
                    }
                    return new(new(def, tier, TargetTrait: key), measure, before, after, cost,
                        RemovedTraits: removed, TraitChange: change);
                }
                return new SSCConversionPreview(new SSCConversionSelection(def, tier, targetIdeoId),
                    measure, before, after, cost, targets, specialization, sourceIdeoId);
            }

            internal void CheckTracker(SSCConversionSubject original, Pawn pawn, SSCConversionPreview item)
            {
                if (!original.HasTracker(pawn, measure) ||
                    measure == SSCConversionMeasure.BeautyTrait && item.TraitChange?.OriginalsPresent != true)
                    invalidated = true;
            }

            public void ExposeData()
            {
                Scribe_Values.Look(ref project, "project");
                Scribe_Values.Look(ref tier, "tier");
                Scribe_Values.Look(ref measure, "measure");
                Scribe_Values.Look(ref before, "before");
                Scribe_Values.Look(ref after, "after");
                Scribe_Values.Look(ref cost, "cost");
                Scribe_Values.Look(ref invalidated, "invalidated");
                Scribe_Collections.Look(ref targets, "targets", LookMode.Deep);
                Scribe_Values.Look(ref specialization, "specialization", SexSlaveSpecializationType.None);
                // 只给文化项目追加稳定 ID。旧项目保持原格式，目标缺失时也不回退到当前第一项。
                if (measure == SSCConversionMeasure.Ideology)
                {
                    Scribe_Values.Look(ref sourceIdeoId, "sourceIdeoId");
                    Scribe_Values.Look(ref targetIdeoId, "targetIdeoId");
                }
                if (measure == SSCConversionMeasure.BeautyTrait)
                {
                    Scribe_Deep.Look(ref targetTrait, "targetTrait");
                    Scribe_Collections.Look(ref removedTraits, "removedTraits", LookMode.Deep);
                }
            }
        }

        private Pawn subject;
        private List<SavedItem> items;
        private int paid, workTicks, elapsedTicks;
        private SSCConversionPhase phase;
        private bool waitingForSpace;
        // 结算前舱体已解除对本计划的引用。此标记只防本次调用栈内的重复回调，不需要持久化。
        private bool settled;

        internal Pawn Subject => subject;
        internal SSCConversionQuote Quote { get; private set; }
        internal SSCConversionPhase Phase => phase;
        internal bool Running => phase == SSCConversionPhase.Running;
        internal bool WaitingForSpace => waitingForSpace;
        internal int RemainingTicks => workTicks - elapsedTicks;
        internal float Progress => workTicks > 0 ? (float)elapsedTicks / workTicks : 0f;

        /// <summary>
        /// 运行时供中止确认预估，出舱时供实际结算。调用前须先 Bind，以恢复存档中的原项目行。
        /// 完工后即便跳过失效项目也按原方案恢复。停电和等待弹出都不会增加有效工时。
        /// </summary>
        internal int RecoveryTicks
        {
            get
            {
                if (phase == SSCConversionPhase.Completed) return Quote.RecoveryTicks;
                if (phase == SSCConversionPhase.Revoked || elapsedTicks <= 0) return 0;

                // 四项疗程的 75000 × 45000 已超出 Int32。先转 long 再相乘，避免用界面进度反推。
                // 正数除法向上取整到 tick。12／24 小时恰好是整数 tick，余数跨界时仍落在较重一档。
                long scaledTicks = (long)Quote.RecoveryTicks * elapsedTicks;
                return (int)((scaledTicks + workTicks - 1) / workTicks);
            }
        }

        public SSCConversionPlan() { }

        internal SSCConversionPlan(Pawn pawn, SSCConversionQuote quote)
        {
            subject = pawn;
            Quote = quote;
            items = quote.Items.Select(item => new SavedItem(item)).ToList();
            paid = quote.PnaCost;
            workTicks = quote.WorkTicks;
        }

        public void ExposeData()
        {
            // 人格 token 与身体、访客、需求对象的引用只能在当前进程比较。存下比较结果，
            // 不能存这些运行期引用。若加载后尚未首次绑定就再保存，直接保留原记录。
            // 保存期间不切换舱体功耗或尝试放人，当前游戏仍由 TickConversion 处理归属变化。
            var savedPhase = phase;
            if (Scribe.mode == LoadSaveMode.Saving && Quote != null)
            {
                if (!Quote.Subject.IsOwner(subject))
                    savedPhase = SSCConversionPhase.Revoked;
                else
                    for (int i = 0; i < items.Count; i++)
                        items[i].CheckTracker(Quote.Subject, subject, Quote.Items[i]);
            }
            Scribe_References.Look(ref subject, "subject");
            Scribe_Collections.Look(ref items, "items", LookMode.Deep);
            Scribe_Values.Look(ref paid, "paid");
            Scribe_Values.Look(ref workTicks, "workTicks");
            Scribe_Values.Look(ref elapsedTicks, "elapsedTicks");
            Scribe_Values.Look(ref savedPhase, "phase");
            if (Scribe.mode == LoadSaveMode.LoadingVars) phase = savedPhase;
            Scribe_Values.Look(ref waitingForSpace, "waitingForSpace");
        }

        // 只在恢复引用后首次使用时重新建立运行期凭据。正常运行期间永不刷新旧 token。
        internal bool Bind(Pawn occupant)
        {
            if (Scribe.mode != LoadSaveMode.Inactive || settled || phase == SSCConversionPhase.Revoked ||
                subject == null || subject != occupant || !SSCCorruptionGelEffectUtility.CanReceive(subject))
                return false;
            if (Quote == null)
            {
                if (items.NullOrEmpty() || items.Any(i => i == null) || workTicks <= 0 ||
                    elapsedTicks < 0 || elapsedTicks > workTicks || paid <= 0) return false;
                Quote = new SSCConversionQuote(new SSCConversionSubject(subject),
                    items.Select(item => item.Restore(subject)).ToList(), paid);
            }
            return Quote.Subject.IsOwner(subject);
        }

        // 只有跨过终点的那一 tick 返回 true。受阻后的重试只尝试放人，不再推进工时。
        internal bool Advance(bool powered, bool finishNow = false)
        {
            if (!Running || (!powered && !finishNow)) return false;
            // 开发命令补齐有效工时，保持完成进度为 100%，与正常走到终点的存档一致。
            elapsedTicks = finishNow ? workTicks : elapsedTicks + 1;
            if (elapsedTicks < workTicks) return false;
            phase = SSCConversionPhase.Completed;
            return true;
        }

        internal void Abort()
        {
            if (Running) phase = SSCConversionPhase.Aborted;
        }

        internal void Revoke() => phase = SSCConversionPhase.Revoked;

        // 自动放人只尝试一次。舱门受阻后由玩家手动重试，即使期间存读档也不重复弹提示。
        internal void MarkBlocked() => waitingForSpace = true;

        /// <summary>
        /// 仅在原角色成功回到地图后调用。健康或恶堕满值回调可能重入，先消耗结算资格，
        /// 再执行项目。中止时即使有效工时为零也施加满催眠。
        /// </summary>
        /// <param name="released">实际从容器落地的角色。Bind 会再次核对原身体与人格。</param>
        /// <param name="interruptedBy">仅拆图路径可能传入。主动中止、正常完工及重试弹出均不附带移除原因。</param>
        internal void Settle(Pawn released, DestroyMode? interruptedBy = null)
        {
            if (Running || released == null || !released.Spawned || released.Suspended || !Bind(released)) return;
            settled = true;
            // 结果随本次结算创建和消费。受阻存档只保存原计划，不能用当时的预览值提前生成信件。
            // 完工时即使所有项目都失效，也保留每一行的跳过原因。中止则从未执行项目复核。
            List<SSCConversionResult> results = null;
            if (phase == SSCConversionPhase.Completed)
            {
                results = new List<SSCConversionResult>(Quote.Items.Count);
                SSCConversionUtility.ApplyProjects(released, Quote, results);
            }
            if (Quote.Subject.IsOwner(released))
                SSCHypnosisUtility.TryApply(released, 1f);
            // 满催眠与后遗症分开结算。立即中止也会催眠，但 RecoveryTicks 为零，不创建状态。
            // 沿用已付款的受术者凭据，避免催眠回调更换人格后把后遗症交给新的人格。
            HediffComp_SSCConversionRecovery.Apply(released, Quote.Subject, RecoveryTicks);
            // 催眠或后遗症的健康回调也可能改变角色归属。最后核对一次，防止把新人格当作定位对象。
            // 通知使用保存的付款和通电计时，停电、等落点和后续调价都不改变这两项。
            if (released.Spawned && !released.Dead && Quote.Subject.IsOwner(released))
                SSCConversionLetter.Send(released, results, interruptedBy, paid, elapsedTicks, workTicks);
        }
    }
}
