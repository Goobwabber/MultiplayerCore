using HarmonyLib;

namespace MultiplayerCore.Patches
{
    [HarmonyPatch]
    internal static class FreshSessionStatePatch
    {
        [HarmonyPrefix]
        [HarmonyPatch(typeof(MultiplayerLobbyConnectionController), nameof(MultiplayerLobbyConnectionController.TryCreatePartyConnection))]
        private static void BeforePartyConnection(IBeatSaberMultiplayerSessionManager ____multiplayerSessionManager)
            => ResetRoundState(____multiplayerSessionManager);

        [HarmonyPrefix]
        [HarmonyPatch(typeof(MultiplayerLobbyConnectionController), nameof(MultiplayerLobbyConnectionController.ConnectToServer))]
        private static void BeforeDirectConnection(IBeatSaberMultiplayerSessionManager ____multiplayerSessionManager)
            => ResetRoundState(____multiplayerSessionManager);

        private static void ResetRoundState(IBeatSaberMultiplayerSessionManager session)
        {
            // Joining another room can reuse the manager and skip session initialization.
            // Clear the previous result before the first identity advertises it to new peers.
            session.SetLocalPlayerState("finished_level", false);
            session.SetLocalPlayerState("was_active_at_level_start", false);
            session.SetLocalPlayerState("is_active", false);
        }
    }
}
