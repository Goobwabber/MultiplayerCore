using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using RemoteChart = BeatSaverSharp.Models.BeatmapDifficulty;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BeatSaverSharp;
using SongCore.Data;
using MultiplayerCore.Beatmaps.Packets;
using Zenject;
using IPALogger = IPA.Logging.Logger;

namespace MultiplayerCore.Objects
{
    public class MpEntitlementChecker : NetworkPlayerEntitlementChecker
    {
        public event Action<string, string, EntitlementsStatus>? receivedEntitlementEvent;

        private ConcurrentDictionary<string, ConcurrentDictionary<string, EntitlementsStatus>> _entitlementsDictionary = new();
        private ConcurrentDictionary<string, ConcurrentDictionary<string, TaskCompletionSource<EntitlementsStatus>>> _tcsDictionary = new();

        private IMultiplayerSessionManager _sessionManager = null!;
        internal EntitlementContext? Menu { get; set; }
        private BeatSaver _beatsaver = null!;
        private IPALogger _logger = null!;

        [Inject]
        internal void Inject(
            IMultiplayerSessionManager sessionManager)
        {
            _sessionManager = sessionManager;
            _beatsaver = Plugin._beatsaver;
            _logger = Plugin.Logger;
        }

        public new void Start()
        {
            base.Start();

            _rpcManager.getIsEntitledToLevelEvent -= base.HandleGetIsEntitledToLevel;
            _rpcManager.getIsEntitledToLevelEvent += HandleGetIsEntitledToLevel;
            _rpcManager.setIsEntitledToLevelEvent += HandleSetIsEntitledToLevel;
        }

        public new void OnDestroy()
        {
            _rpcManager.getIsEntitledToLevelEvent -= HandleGetIsEntitledToLevel;
            _rpcManager.getIsEntitledToLevelEvent += base.HandleGetIsEntitledToLevel;
            _rpcManager.setIsEntitledToLevelEvent -= HandleSetIsEntitledToLevel;

            base.OnDestroy();
        }

        private new async void HandleGetIsEntitledToLevel(string userId, string levelId)
        {
            var menu = Menu;
            var owner = _sessionManager.connectionOwner;
            EntitlementsStatus entitlementStatus = await GetEntitlementStatus(levelId);
            if (Menu != menu || !ReferenceEquals(owner, _sessionManager.connectionOwner)) return;
            menu?.Record(levelId);
            _rpcManager.SetIsEntitledToLevel(levelId, entitlementStatus);
        }

        private void HandleSetIsEntitledToLevel(string userId, string levelId, EntitlementsStatus entitlement)
        {
            if (!_entitlementsDictionary.TryGetValue(userId, out var userDictionary) 
                || !userDictionary.TryGetValue(levelId, out var currentEntitlement) ||
                currentEntitlement != entitlement) // only log if entitlement is different
                _logger.Debug($"Entitlement from '{userId}' for '{levelId}' is {entitlement}");

            if (!_entitlementsDictionary.ContainsKey(userId))
                _entitlementsDictionary[userId] = new ConcurrentDictionary<string, EntitlementsStatus>();
            _entitlementsDictionary[userId][levelId] = entitlement;

            if (_tcsDictionary.TryGetValue(userId, out ConcurrentDictionary<string, TaskCompletionSource<EntitlementsStatus>> userTcsDictionary))
                if (userTcsDictionary.TryGetValue(levelId, out TaskCompletionSource<EntitlementsStatus> entitlementTcs) && !entitlementTcs.Task.IsCompleted)
                    entitlementTcs.SetResult(entitlement);

            receivedEntitlementEvent?.Invoke(userId, levelId, entitlement);
        }

        /// <summary>
        /// Gets the local user's entitlement for a level.
        /// </summary>
        /// <param name="levelId">Level to check entitlement</param>
        /// <returns>Level entitlement status</returns>
        public new Task<EntitlementsStatus> GetEntitlementStatus(string levelId)
        {
            string? levelHash = Utilities.HashForLevelID(levelId);
            if (string.IsNullOrEmpty(levelHash))
                return base.GetEntitlementStatus(levelId);

            return GetCustomEntitlement(levelId, levelHash!);
        }

        // null means absent from disk; false means installed but unsupported.
        internal bool? LocalPlayability(string levelId)
        {
            var hash = Utilities.HashForLevelID(levelId);
            if (hash == null || !SongCore.Collections.songWithHashPresent(hash)) return null;
            var data = SongCore.Collections.GetCustomLevelSongData(levelId);
            return CanPlayLocal(data?._difficulties, Menu?.ChartFor(levelId), SongCore.Collections.capabilities);
        }

        private async Task<EntitlementsStatus> GetCustomEntitlement(string levelId, string hash)
        {
            var installed = SongCore.Collections.songWithHashPresent(hash);
            var remote = installed ? null : await _beatsaver.BeatmapByHash(hash);
            // A selection or download may have completed while BeatSaver was answering.
            if (LocalPlayability(levelId) is bool playable)
                return playable ? EntitlementsStatus.Ok : EntitlementsStatus.NotOwned;

            var packets = Menu?.Players?.PacketsFor(hash);
            var version = remote?.Versions.FirstOrDefault(v => string.Equals(v.Hash, hash, StringComparison.OrdinalIgnoreCase));
            return version is not null && CanPlayRemote(version.Difficulties, Menu?.ChartFor(levelId), SongCore.Collections.capabilities, packets)
                ? EntitlementsStatus.NotDownloaded : EntitlementsStatus.NotOwned;
        }

        // An ID-only request may precede the server selection. At least one entire
        // chart must be playable. Missing SongCore metadata is checked again at load.
        private static bool CanPlayLocal(SongData.DifficultyData[]? charts, BeatmapKey? key, IEnumerable<string> capabilities) =>
            charts == null || charts.Length == 0 || charts.Any(chart =>
                (key == null || (chart._difficulty == key.Value.difficulty &&
                    (chart._beatmapCharacteristicName == key.Value.beatmapCharacteristic.serializedName ||
                     chart._beatmapCharacteristicName == key.Value.beatmapCharacteristic.characteristicNameLocalizationKey))) &&
                chart.additionalDifficultyData?._requirements?.All(r => string.IsNullOrEmpty(r) || capabilities.Contains(r)) != false);

        // A forwarded preview may contain only one difficulty. Combine matching
        // packets without treating optional BeatSaver features as requirements.
        private static IEnumerable<string> RemoteRequirements(RemoteChart chart, IEnumerable<MpBeatmapPacket>? packets)
        {
            if (chart.MappingExtensions) yield return "Mapping Extensions";
            if (chart.NoodleExtensions) yield return "Noodle Extensions";
            if (packets == null || !Enum.TryParse<BeatmapDifficulty>(chart.Difficulty.ToString(), out var difficulty))
                yield break;
            var style = chart.Characteristic.ToString().TrimStart('_');
            foreach (var packet in packets)
                if (packet.characteristicName == style && packet.requirements.TryGetValue(difficulty, out var names))
                    foreach (var name in names)
                        if (!string.IsNullOrEmpty(name)) yield return name;
        }

        private static bool CanPlayRemote(IEnumerable<RemoteChart> charts, BeatmapKey? key,
            IEnumerable<string> capabilities, IEnumerable<MpBeatmapPacket>? packets) =>
            charts.Any(chart => (key == null ||
                (chart.Difficulty.ToString() == key.Value.difficulty.ToString() &&
                 chart.Characteristic.ToString().TrimStart('_') == key.Value.beatmapCharacteristic.serializedName)) &&
                RemoteRequirements(chart, packets).All(capabilities.Contains));

        /// <summary>
        /// Gets a remote user's entitlement for a level.
        /// </summary>
        /// <param name="userId">Remote user</param>
        /// <param name="levelId">Level to check entitlement</param>
        /// <returns>Level entitlement status</returns>
        public Task<EntitlementsStatus> GetUserEntitlementStatus(string userId, string levelId)
        {
            if (!string.IsNullOrEmpty(Utilities.HashForLevelID(levelId)) && !_sessionManager.GetPlayerByUserId(userId).HasState("modded"))
                return Task.FromResult(EntitlementsStatus.NotOwned);

            if (userId == _sessionManager.localPlayer.userId)
                return GetEntitlementStatus(levelId);

            if (_entitlementsDictionary.TryGetValue(userId, out ConcurrentDictionary<string, EntitlementsStatus> userDictionary))
                if (userDictionary.TryGetValue(levelId, out EntitlementsStatus entitlement))
                    return Task.FromResult(entitlement);

            if (!_tcsDictionary.ContainsKey(userId))
                _tcsDictionary[userId] = new ConcurrentDictionary<string, TaskCompletionSource<EntitlementsStatus>>();
            if (!_tcsDictionary[userId].ContainsKey(levelId))
                _tcsDictionary[userId][levelId] = new TaskCompletionSource<EntitlementsStatus>();
            _rpcManager.GetIsEntitledToLevel(levelId);
            return _tcsDictionary[userId][levelId].Task;
        }

        /// <summary>
        /// Gets a remote user's entitlement for a level without sending a packet requesting it.
        /// </summary>
        /// <param name="userId">Remote user</param>
        /// <param name="levelId">Level to check entitlement</param>
        /// <returns>Level entitlement status</returns>
        public EntitlementsStatus GetKnownEntitlement(string userId, string levelId)
        {
            if (_entitlementsDictionary.TryGetValue(userId, out ConcurrentDictionary<string, EntitlementsStatus> userDictionary))
                if (userDictionary.TryGetValue(levelId, out EntitlementsStatus entitlement))
                    return entitlement;

            return EntitlementsStatus.Unknown;
        }

        /// <summary>
        /// Returns a task that will be completed once a remote user's entitlement for a level is 'Ok'.
        /// </summary>
        /// <param name="userId">Remote user</param>
        /// <param name="levelId">Level to check entitlement</param>
        /// <param name="cancellationToken">Token to cancel task</param>
        /// <returns>Task that is completed on 'Ok' entitlement</returns>
        public async Task WaitForOkEntitlement(string userId, string levelId, CancellationToken cancellationToken)
        {
            if (_entitlementsDictionary.TryGetValue(userId, out ConcurrentDictionary<string, EntitlementsStatus> userDictionary))
                if (userDictionary.TryGetValue(levelId, out EntitlementsStatus entitlement) && entitlement == EntitlementsStatus.Ok)
                    return;

            if (!_tcsDictionary.ContainsKey(userId))
                _tcsDictionary[userId] = new ConcurrentDictionary<string, TaskCompletionSource<EntitlementsStatus>>();
            if (!_tcsDictionary[userId].ContainsKey(levelId))
                _tcsDictionary[userId][levelId] = new TaskCompletionSource<EntitlementsStatus>();

            cancellationToken.Register(() => _tcsDictionary[userId][levelId].TrySetCanceled());

            EntitlementsStatus result = EntitlementsStatus.Unknown;
            while (result != EntitlementsStatus.Ok && !cancellationToken.IsCancellationRequested)
            {
                result = await _tcsDictionary[userId][levelId].Task.ContinueWith(t => t.IsCompleted ? t.Result : EntitlementsStatus.Unknown);
                _tcsDictionary[userId][levelId] = new TaskCompletionSource<EntitlementsStatus>();
            }
        }
    }
}
