using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Zenject;

namespace MultiplayerCore.Objects
{
    internal sealed class EntitlementRefresh
    {
        private readonly Dictionary<string, bool?> _reported = new();

        internal void Record(string levelId, bool? playable) => _reported[levelId] = playable;
        internal void Clear() => _reported.Clear();

        internal bool ConsumeChange(bool inLobby, string? loading, Func<string, bool?> current)
        {
            if (!inLobby) return false;
            if (loading != null)
            {
                // A download triggers SongsLoaded before the loader reports the final status.
                _reported.Remove(loading);
                return false;
            }
            if (!_reported.Any(pair => current(pair.Key) != pair.Value)) return false;

            // One invalidation covers the entire library. New requests repopulate the answers.
            Clear();
            return true;
        }
    }

    // The entitlement checker survives scene changes. Only retain the current menu's
    // loader and authoritative selection while that menu is alive.
    internal sealed class EntitlementContext : IInitializable, IDisposable
    {
        private readonly MpEntitlementChecker _checker;
        private readonly MpLevelLoader _loader;
        private readonly ILobbyGameStateController _lobby;
        internal readonly MpPlayersDataModel? Players;

        private readonly EntitlementRefresh _refresh = new();

        public EntitlementContext(NetworkPlayerEntitlementChecker checker, MpLevelLoader loader, ILobbyGameStateController lobby,
            ILobbyPlayersDataModel players)
        {
            _checker = (MpEntitlementChecker)checker;
            _loader = loader;
            _lobby = lobby;
            Players = players as MpPlayersDataModel;
        }

        public void Initialize()
        {
            _checker.Menu = this;
            _loader._sessionManager.disconnectedEvent += OnDisconnected;
            SongCore.Loader.SongsLoadedEvent += OnSongsLoaded;
        }

        public void Dispose()
        {
            SongCore.Loader.SongsLoadedEvent -= OnSongsLoaded;
            _loader._sessionManager.disconnectedEvent -= OnDisconnected;
            if (_checker.Menu == this)
                _checker.Menu = null;
        }

        internal void Record(string levelId)
        {
            if (Utilities.HashForLevelID(levelId) != null)
                _refresh.Record(levelId, _checker.LocalPlayability(levelId));
        }

        private void OnDisconnected(DisconnectedReason _) => _refresh.Clear();

        private void OnSongsLoaded(SongCore.Loader _, ConcurrentDictionary<string, BeatmapLevel> levels)
        {
            var inLobby = _checker.Menu == this && _loader._sessionManager.isConnected &&
                _lobby.state is MultiplayerLobbyState.LobbySetup or MultiplayerLobbyState.LobbyCountdown or MultiplayerLobbyState.GameStarting;
            if (_refresh.ConsumeChange(inLobby, _loader.CurrentLoadingData?.beatmapKey.levelId, _checker.LocalPlayability))
                _loader._rpcManager.InvalidateLevelEntitlementStatuses();
        }

        internal BeatmapKey? ChartFor(string levelId) => Resolve(levelId,
            _loader.CurrentLoadingData?.beatmapKey, _lobby.selectedLevelGameplaySetupData?.beatmapKey);

        private static BeatmapKey? Resolve(string levelId, BeatmapKey? loading, BeatmapKey? selected)
        {
            // StartLevel can supply a different per-player difficulty.
            if (loading?.levelId == levelId) return loading;
            return selected?.levelId == levelId ? selected : null;
        }
    }
}
