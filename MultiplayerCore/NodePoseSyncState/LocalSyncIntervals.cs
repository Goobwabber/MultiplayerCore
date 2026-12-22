using HarmonyLib;

namespace MultiplayerCore.NodePoseSyncState
{
    // The game copies the intervals into its local send buffer at construction.
    // A later packet must update that same buffer, including after a player leaves.
    internal sealed class LocalSyncIntervals
    {
        internal long? Delta { get; private set; }
        internal long? Full { get; private set; }

        internal void Receive(bool isOwner, long delta, long full)
        {
            if (!isOwner || delta <= 0 || full <= 0) return;
            Delta = delta;
            Full = full;
        }

        internal void Clear(DisconnectedReason _)
        {
            Delta = null;
            Full = null;
        }

        // Only these two constructor fields change. Preserve the current state,
        // previous full-state IDs, delta history and all remote buffers.
        internal void Apply<TBuffer>(TBuffer? buffer) where TBuffer : class
        {
            if (buffer == null || !Delta.HasValue || !Full.HasValue) return;
            ref long delta = ref Fields<TBuffer>.Delta(buffer);
            ref long full = ref Fields<TBuffer>.Full(buffer);
            if (delta != Delta.Value) delta = Delta.Value;
            if (full != Full.Value) full = Full.Value;
        }

        private static class Fields<TBuffer> where TBuffer : class
        {
            internal static readonly AccessTools.FieldRef<TBuffer, long> Delta =
                AccessTools.FieldRefAccess<TBuffer, long>("_deltaUpdateFrequency");
            internal static readonly AccessTools.FieldRef<TBuffer, long> Full =
                AccessTools.FieldRefAccess<TBuffer, long>("_fullStateUpdateFrequency");
        }
    }
}
