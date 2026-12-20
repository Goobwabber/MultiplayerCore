using HarmonyLib;
using UnityEngine;

namespace MultiplayerCore.Patchers
{
    [HarmonyPatch(typeof(MultiplayerLocalActiveCenterRingLightsController), nameof(MultiplayerLocalActiveCenterRingLightsController.Resize))]
    internal static class CenterRingLightsPatcher
    {
        // The game skips the local track at spot zero but also skips that bank of lights.
        // A null result leaves every layout that fits on the game's original path.
        internal static int? OverflowRingCount(int spots, int rows, int lights)
            => rows == 0 || spots <= 1 || spots <= lights / rows ? null : lights / rows;

        internal static (int firstLine, float angle) RingPlacement(int index, int count, int spots, int rows)
        {
            // Use each registered bank once, wrapping the last bank to zero. For bigger rooms
            // take the midpoint of each equal range of non-local spots, keeping the track angles.
            int spot = 1 + (int)((2L * index + 1) * (spots - 1) / (2L * count));
            return (((index + 1) % count) * rows, (360f / spots) * spot);
        }

        [HarmonyPrefix]
        private static bool Prefix(MultiplayerLocalActiveCenterRingLightsController __instance)
        {
            int spots = __instance._layoutProvider.activePlayerSpotsCount;
            var heights = __instance._verticalLinePositions;
            var lines = __instance._horizontalLines;
            if (OverflowRingCount(spots, heights.Length, lines.Length) is not int count) return true;
            if (count == 0) return false;

            var center = new Vector3(0f, 0f, __instance._beatmapObjectSpawnCenter.spawnCenterDistance);
            float depth = -__instance._centerResizeController.edgeDistanceFromCenter;
            var alignment = Quaternion.Euler(0f, 0f, 90f);
            for (int i = 0; i < count; i++)
            {
                var (firstLine, angle) = RingPlacement(i, count, spots, heights.Length);
                var yaw = Quaternion.Euler(0f, angle, 0f);
                for (int j = 0; j < heights.Length; j++)
                {
                    var line = lines[firstLine + j];
                    line.gameObject.SetActive(true);
                    line.position = yaw * new Vector3(0f, heights[j], depth) + center;
                    line.rotation = yaw * alignment;
                }
            }
            return false;
        }
    }
}
