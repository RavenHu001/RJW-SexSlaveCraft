// AI 辅助生成
using Verse;
using RimWorld;

namespace SexSlaveCraft
{
    [DefOf]
    public static class DesireBeastDefOf
    {
        public static HediffDef SSC_Hediff_DesireBeast;
        public static WorkGiverDef HaulGeneral;
        public static WorkGiverDef HaulCorpses;
        static DesireBeastDefOf() => DefOfHelper.EnsureInitializedInCtor(typeof(DesireBeastDefOf));
    }

    // 身体只保存一个改造记录。原版 Pawn 自己保存 drafter 和队列。
    public sealed class Hediff_DesireBeast : Hediff
    {
        internal readonly DesireBeastOrderTracker Orders = new();
        internal Pawn_DraftController OwnController;
        internal int Revision { get; private set; }
        private bool createdDrafter;

        public override void ExposeData()
        {
            base.ExposeData();
            if (Scribe.mode == LoadSaveMode.Saving)
                createdDrafter = OwnController != null && pawn.drafter == OwnController;
            Scribe_Values.Look(ref createdDrafter, "sscCreatedDrafter");
            Orders.ExposeData();
            if (Scribe.mode == LoadSaveMode.PostLoadInit && createdDrafter)
                OwnController = pawn.drafter;
        }

        public override void PostAdd(DamageInfo? dinfo)
        {
            base.PostAdd(dinfo);
            DesireBeastControlUtility.EnsureController(this);
        }

        public override void TickInterval(int delta)
        {
            base.TickInterval(delta);
            if (pawn.Spawned && pawn.IsHashIntervalTick(60, delta))
                DesireBeastControlUtility.Maintain(this);
        }

        internal void Invalidate()
        {
            Revision++;
            Orders.Clear();
        }

        public override void PostRemoved()
        {
            base.PostRemoved();
            Revision++;
            DesireBeastControlUtility.Release(this);
        }
    }
}
