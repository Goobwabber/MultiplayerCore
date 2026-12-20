using SiraUtil.Affinity;

namespace MultiplayerCore.Patchers
{
    internal sealed class LateJoinCancellationPatcher : IAffinity
    {
        private readonly GameServerLobbyFlowCoordinator _flow;

        public LateJoinCancellationPatcher(GameServerLobbyFlowCoordinator flow)
        {
            _flow = flow;
        }

        [AffinityPrefix]
        [AffinityPatch(typeof(LobbyGameStateController), nameof(LobbyGameStateController.HandleMenuRpcManagerCancelledLevelStart))]
        private void BeforeCancel(LobbyGameStateController __instance, string userId)
        {
            if (!_flow || !_flow.isActivated || !ReferenceEquals(_flow._lobbyGameStateController, __instance))
                return;

            if (!TryRestoreLobby(__instance._lobbyGameStateModel, __instance.state, __instance.levelStartInitiated,
                    __instance._multiplayerSessionManager.connectionOwner?.userId, userId))
                return;

            // GetInitialGameState skipped these steps because the first reply was Game.
            if (!_flow._multiplayerLobbyController.lobbyActivated)
                _flow._multiplayerLobbyController.ActivateMultiplayerLobby();
            _flow._fadeInOutController.FadeIn();
        }

        private static bool TryRestoreLobby(LobbyGameStateModel model, MultiplayerLobbyState state,
            bool levelStartInitiated, string? ownerId, string userId)
        {
            // The song ended between GetMultiplayerGameState and GetStartedLevel.
            // The client has already unsubscribed from subsequent game state replies.
            if (ownerId == null || ownerId != userId || levelStartInitiated ||
                state != MultiplayerLobbyState.LobbySetup || model.gameState != MultiplayerGameState.Game)
                return false;

            model.SetGameState(MultiplayerGameState.Lobby);
            return true;
        }
    }
}
