using System;
using HarmonyLib;
using UnityEngine;

namespace MultiplayerCore.Patchers
{
    [HarmonyPatch(typeof(MultiplayerScoreDiffText), nameof(MultiplayerScoreDiffText.AnimateScoreDiff))]
    internal static class ScoreDiffFacingPatcher
    {
        internal static bool IsRemoteLabel(bool active, bool automaticLead, bool? isMe)
            => active && automaticLead && isMe == false;

        internal static float? PanelYaw(float dx, float dz)
        {
            float distanceSquared = dx * dx + dz * dz;
            if (float.IsNaN(distanceSquared) || float.IsInfinity(distanceSquared) || distanceSquared <= 1e-6f) return null;

            // The text and background face local -Z and both have +90 degrees of yaw on the panel.
            return (float)Math.Atan2(dx, dz) * Mathf.Rad2Deg - 90f;
        }

        [HarmonyPostfix]
        private static void Postfix(MultiplayerScoreDiffText __instance)
        {
            // Only the advanced HUD manager updates remote labels. The local duel label
            // uses the same animation method but manages its own lead indicator.
            if (!IsRemoteLabel(__instance.isActiveAndEnabled, __instance._useAutomaticLeadPlayerSelection,
                    __instance._connectedPlayer?.isMe)) return;

            var camera = Camera.main;
            if (camera == null) return;
            var panel = __instance.transform;
            var offset = panel.position - camera.transform.position;
            if (PanelYaw(offset.x, offset.z) is float yaw)
                panel.rotation = Quaternion.Euler(0f, yaw, 0f);
        }
    }
}
