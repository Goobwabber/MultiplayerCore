using HarmonyLib;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;

namespace MultiplayerCore.Patches
{
    [HarmonyPatch(typeof(GameServerLobbyFlowCoordinator),
        nameof(GameServerLobbyFlowCoordinator.HandleServerPlayerListViewControllerSelectSuggestedBeatmap))]
    internal static class SuggestedBeatmapPatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var setter = AccessTools.Method(typeof(GameServerLobbyFlowCoordinator),
                nameof(GameServerLobbyFlowCoordinator.SetLocalPlayerSelectedLevel));
            var state = AccessTools.Field(typeof(GameServerLobbyFlowCoordinator),
                nameof(GameServerLobbyFlowCoordinator._lastSimpleLevelSelectionFlowCoordinatorState));

            // The handler already publishes the key, even for a missing level or pack.
            // Keep the conditional picker update without publishing the selection again.
            var codes = instructions.ToList();
            var calls = codes.Where(instruction => instruction.Calls(setter)).ToArray();
            if (calls.Length != 1) return codes;
            var save = calls[0];
            save.opcode = OpCodes.Stfld;
            save.operand = state;
            return codes;
        }
    }
}
