using HarmonyLib;
using MultiplayerCore.Objects;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MultiplayerCore.Patches.OverridePatches
{
	[HarmonyPatch(typeof(LobbyPlayersDataModel))]
	internal class PlayersDataModelOverride
	{

		[HarmonyPrefix]
		[HarmonyPatch(nameof(LobbyPlayersDataModel.SetLocalPlayerBeatmapLevel))]
		private static void SetLocalPlayerBeatmapLevel_override(LobbyPlayersDataModel __instance, ref BeatmapKey beatmapKey)
		{
			var canonical = CanonicalLevelId(beatmapKey.levelId);
			if (canonical != null)
				beatmapKey = new BeatmapKey(canonical, beatmapKey.gameplayType, beatmapKey.characteristic, beatmapKey.difficulty);

			Plugin.Logger.Debug("Called LobbyPlayersDataModel.SetLocalPlayerBeatmapLevel Override Patch");
			((MpPlayersDataModel)__instance).SetLocalPlayerBeatmapLevel_override(beatmapKey);
		}

		// SongCore gives duplicate folders a machine-specific suffix. Keep the
		// native recommendation in sync with the hash-only multiplayer packet.
		private static string? CanonicalLevelId(string? id)
		{
			const int canonicalLength = 13 + 40;
			if (id == null || id.Length <= canonicalLength + 1 || id[canonicalLength] != '_'
				|| !id.StartsWith("custom_level_", StringComparison.Ordinal) || id.EndsWith(" WIP", StringComparison.Ordinal))
				return null;

			var hash = Utilities.HashForLevelID(id);
			if (hash == null) return null;
			var level = SongCore.Loader.GetLevelByHash(hash);
			return level != null && string.Equals(level.levelID, id.Substring(0, canonicalLength), StringComparison.OrdinalIgnoreCase)
				? level.levelID : null;
		}
	}
}
