using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BeatSaverSharp.Models;
using UnityEngine;

namespace MultiplayerCore.Beatmaps
{
    internal static class BeatSaverVersion
    {
        internal static BeatmapVersion? FindExact(Beatmap beatmap, string hash)
            => string.IsNullOrWhiteSpace(hash) ? null : beatmap.Versions?.FirstOrDefault(
                version => string.Equals(version.Hash, hash, StringComparison.OrdinalIgnoreCase));

        internal static async Task<Sprite> LoadCoverAsync(Beatmap beatmap, string hash, CancellationToken token)
        {
            if (string.IsNullOrWhiteSpace(hash)) return null!;

            // A superseded hash can resolve to a map that no longer lists that version.
            // Only artwork may fall back to a published revision of the same map.
            var version = FindExact(beatmap, hash) ?? beatmap.Versions?.FirstOrDefault(v =>
                v.State == BeatmapVersion.VersionState.Published && !string.IsNullOrWhiteSpace(v.CoverURL));
            if (version is null || string.IsNullOrWhiteSpace(version.CoverURL)) return null!;

            var bytes = await version.DownloadCoverImage(token);
            if (bytes == null || bytes.Length == 0) return null!;

            var texture = new Texture2D(2, 2);
            Sprite? sprite = null;
            try
            {
                if (!texture.LoadImage(bytes)) return null!;
                sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0, 0), 100f);
                return sprite;
            }
            finally
            {
                if (sprite == null) UnityEngine.Object.Destroy(texture);
            }
        }
    }
}
