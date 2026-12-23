using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace MultiplayerCore.Patches
{
    [HarmonyPatch]
    internal static class FreshSessionStatePatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            var controller = typeof(MultiplayerLobbyConnectionController);
            yield return AccessTools.Method(controller, nameof(MultiplayerLobbyConnectionController.CreateParty));
            yield return AccessTools.Method(controller, nameof(MultiplayerLobbyConnectionController.ConnectToParty));
            yield return AccessTools.Method(controller, nameof(MultiplayerLobbyConnectionController.CreateOrConnectToDestinationParty));
            yield return AccessTools.Method(controller, nameof(MultiplayerLobbyConnectionController.ConnectToServer));
            yield return AccessTools.Method(controller, nameof(MultiplayerLobbyConnectionController.ConnectToMatchmaking));
        }

        // StartSession can reuse the existing manager without initializing a new session.
        private static void Prefix(IMultiplayerSessionManager ____multiplayerSessionManager)
        {
            ____multiplayerSessionManager.SetLocalPlayerState("finished_level", false);
            ____multiplayerSessionManager.SetLocalPlayerState("was_active_at_level_start", false);
            ____multiplayerSessionManager.SetLocalPlayerState("is_active", false);
        }
    }
}
