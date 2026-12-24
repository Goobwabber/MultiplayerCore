using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace MultiplayerCore.Patches
{
    [HarmonyPatch]
    internal class IntroAnimationPatches
    {
        private const int RemotesPerTimeline = 4;
        private static PlayableDirector? _originalDirector;
        private static int _iteration = 0;

        [HarmonyPrefix]
        [HarmonyPatch(typeof(MultiplayerIntroAnimationController), nameof(MultiplayerIntroAnimationController.PlayIntroAnimation))]
        private static void BeginPlayIntroAnimation(ref Action onCompleted, Action ____onCompleted, ref bool ____bindingFinished, ref PlayableDirector ____introPlayableDirector)
        {
            Plugin.Logger.Debug($"Creating intro PlayableDirector for iteration '{_iteration}'.");

            _originalDirector = ____introPlayableDirector;

            // Create new gameobject to play the animation after first
            if (_iteration != 0)
            {
                GameObject newPlayableGameObject = new GameObject();
                ____introPlayableDirector = newPlayableGameObject.AddComponent<PlayableDirector>();
                ____introPlayableDirector.playableAsset = _originalDirector.playableAsset;

                // Cleanup gameobject
                onCompleted = () => {
                    GameObject.Destroy(newPlayableGameObject);

                    // Make sure old action happens by calling it
                    ____onCompleted.Invoke();
                };
            }

            // Mute audio if animation is not first animation, so audio only plays once
            foreach (TrackAsset track in ((TimelineAsset)____introPlayableDirector.playableAsset).GetOutputTracks())
            {
                track.muted = track is AudioTrack && _iteration != 0;
            }

            // Makes animator rebind to new playable
            ____bindingFinished = false;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(MultiplayerIntroAnimationController), nameof(MultiplayerIntroAnimationController.PlayIntroAnimation))]
        private static void EndPlayIntroAnimation(ref MultiplayerIntroAnimationController __instance, float maxDesiredIntroAnimationDuration, Action onCompleted, ref PlayableDirector ____introPlayableDirector, MultiplayerPlayersManager ____multiplayerPlayersManager)
        {
            _iteration++;
            ____introPlayableDirector = _originalDirector!;
            IEnumerable<IBeatSaberConnectedPlayer> players = ____multiplayerPlayersManager.allActiveAtGameStartPlayers.Where(p => !p.isMe);
            if (_iteration < ((players.Count() + RemotesPerTimeline - 1) / RemotesPerTimeline))
                __instance.PlayIntroAnimation(maxDesiredIntroAnimationDuration, onCompleted);
            else
                _iteration = 0; // Reset
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(MultiplayerIntroAnimationController), nameof(MultiplayerIntroAnimationController.TransitionToAfterIntroAnimationState))]
        private static void FinishSkippedIntro(MultiplayerPlayersManager ____multiplayerPlayersManager)
        {
            // Skipping the intro evaluates only the first timeline. The remaining avatars
            // are still at the zero scale set by their individual intro directors.
            var players = ____multiplayerPlayersManager.allActiveAtGameStartPlayers;
            foreach (var player in players.Where(p => !p.isMe).Skip(RemotesPerTimeline))
            {
                if (____multiplayerPlayersManager.TryGetConnectedPlayerController(player.userId, out var facade))
                    FinishIntro(facade);
            }
        }

        private static void FinishIntro(MultiplayerConnectedPlayerFacade facade)
        {
            if (facade == null || facade.introAnimator == null) return;
            var director = facade.introAnimator._introPlayableDirector;
            if (director == null) return;
            director.time = director.duration;
            director.Evaluate();
        }

        private static readonly MethodInfo _getActivePlayersMethod = AccessTools.PropertyGetter(typeof(MultiplayerPlayersManager), nameof(MultiplayerPlayersManager.allActiveAtGameStartPlayers));

        [HarmonyTranspiler]
        [HarmonyPatch(typeof(MultiplayerIntroAnimationController), nameof(MultiplayerIntroAnimationController.BindTimeline))]
        private static IEnumerable<CodeInstruction> PlayIntroPlayerCount(IEnumerable<CodeInstruction> instructions)
        {
            var codes = instructions.ToList();
            for (int i = 0; i < codes.Count; i++)
            {
                if (codes[i].Calls(_getActivePlayersMethod))
                {
                    codes[i] = new CodeInstruction(codes[i]) { opcode = OpCodes.Call, operand = SymbolExtensions.GetMethodInfo(() => GetActivePlayersAttacher(null!)) };
                }
            }
            return codes.AsEnumerable();
        }

        private static IReadOnlyList<IBeatSaberConnectedPlayer> GetActivePlayersAttacher(MultiplayerPlayersManager contract)
        {
            IEnumerable<IBeatSaberConnectedPlayer> players = contract.allActiveAtGameStartPlayers.Where(p => !p.isMe);
            players = players.Skip(_iteration * RemotesPerTimeline).Take(RemotesPerTimeline);
            if (_iteration == 0 && contract.allActiveAtGameStartPlayers.Any(p => p.isMe))
                players = players.Append(contract.allActiveAtGameStartPlayers.First(p => p.isMe));
            return players.ToList();
        }
    }
}
