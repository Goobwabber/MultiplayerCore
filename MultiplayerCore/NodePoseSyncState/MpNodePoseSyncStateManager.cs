using MultiplayerCore.Networking;
using SiraUtil.Affinity;
using System;
using Zenject;
using SyncManager = MultiplayerSyncStateManager<global::NodePoseSyncState, global::NodePoseSyncState.NodePose, PoseSerializable, NodePoseSyncStateNetSerializable, NodePoseSyncStateDeltaNetSerializable>;

namespace MultiplayerCore.NodePoseSyncState
{
    internal class MpNodePoseSyncStateManager : IInitializable, IDisposable, IAffinity
    {
        private readonly MpPacketSerializer _packetSerializer;
        private readonly IBeatSaberMultiplayerSessionManager _session;
        private readonly LocalSyncIntervals _intervals = new();

        MpNodePoseSyncStateManager(MpPacketSerializer packetSerializer, IBeatSaberMultiplayerSessionManager session)
        {
            _packetSerializer = packetSerializer;
            _session = session;
        }

        public void Initialize()
        {
            _packetSerializer.RegisterCallback<MpNodePoseSyncStatePacket>(HandleUpdateFrequencyUpdated);
            _session.disconnectedEvent += _intervals.Clear;
        }

        public void Dispose()
        {
            _session.disconnectedEvent -= _intervals.Clear;
            _packetSerializer.UnregisterCallback<MpNodePoseSyncStatePacket>();
        }

        private void HandleUpdateFrequencyUpdated(MpNodePoseSyncStatePacket data, IConnectedPlayer player) =>
            _intervals.Receive(player.isConnectionOwner, data.deltaUpdateFrequency, data.fullStateUpdateFrequency);

        [AffinityPrefix]
        [AffinityPatch(typeof(NodePoseSyncStateManager), "deltaUpdateFrequencyMs", AffinityMethodType.Getter)]
        private bool GetDeltaUpdateFrequencyMs(ref long __result)
        {
            if (!_intervals.Delta.HasValue) return true;
            __result = _intervals.Delta.Value;
            return false;
        }

        [AffinityPrefix]
        [AffinityPatch(typeof(NodePoseSyncStateManager), "fullStateUpdateFrequencyMs", AffinityMethodType.Getter)]
        private bool GetFullStateUpdateFrequencyMs(ref long __result)
        {
            if (!_intervals.Full.HasValue) return true;
            __result = _intervals.Full.Value;
            return false;
        }

        [AffinityPrefix]
        [AffinityPatch(typeof(SyncManager), nameof(SyncManager.LateUpdate))]
        private void BeforeSend(SyncManager __instance) =>
            _intervals.Apply(__instance.localState?._stateBuffer);
    }
}
