using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using Xunit;

namespace MultiplayerCore.Tests;

public sealed class BeatSaverCoverTests
{
    // Stop at BeatSaverSharp's HTTP boundary. The URL is the selected version's cover.
    public class CoverRequest(string url, CancellationToken token) : Exception
    {
        public string Url => url;
        public CancellationToken Token => token;
    }

    public class OfflineService : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            Assert.Equal("GetAsync", targetMethod!.Name);
            throw new CoverRequest((string)args![0]!, (CancellationToken)args[1]!);
        }
    }

    [Theory]
    [InlineData("aB", "requested")]
    [InlineData("NEW", "newest")]
    [InlineData("superseded", "first-published")]
    [InlineData("empty", null)]
    [InlineData("missing", null)]
    [InlineData("", null)]
    public async Task MP097_AllCoverPathsRespectTheRevision(string hash, string? expected)
    {
        using var scope = new GameAssemblyScope();
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        Type Level(string name) => scope.Core.GetType("MultiplayerCore.Beatmaps." + name, true)!;
        var remoteType = Level("BeatSaverBeatmapLevel");
        var mapType = remoteType.GetConstructors().Single().GetParameters()[1].ParameterType;
        var clientType = mapType.Assembly.GetType("BeatSaverSharp.BeatSaver", true)!;
        var client = RuntimeHelpers.GetUninitializedObject(clientType);
        var http = clientType.GetField("_httpService", fields)!;
        http.SetValue(client, DispatchProxy.Create(http.FieldType, typeof(OfflineService)));
        var cache = clientType.GetField("_fetchedHashedBeatmaps", fields)!;
        var maps = (IDictionary)Activator.CreateInstance(cache.FieldType)!;
        cache.SetValue(client, maps);

        var map = Activator.CreateInstance(mapType, nonPublic: true)!;
        maps.Add(hash, map);
        var versionsProperty = mapType.GetProperty("Versions")!;
        var type = versionsProperty.PropertyType.GenericTypeArguments.Single();
        var versions = Array.CreateInstance(type, 5);
        void Add(int index, string id, string state, string url)
        {
            var version = Activator.CreateInstance(type, nonPublic: true)!;
            type.BaseType!.GetField("_client", fields)!.SetValue(version, client);
            type.GetProperty("Hash")!.SetValue(version, id);
            type.GetProperty("CoverURL")!.SetValue(version, url);
            var status = type.GetProperty("State")!;
            status.SetValue(version, Enum.Parse(status.PropertyType, state));
            versions.SetValue(version, index);
        }
        Add(0, "new", "Testplay", "newest");
        Add(1, "empty", "Published", "");
        string published = hash == "missing" ? "Uploaded" : "Published";
        Add(2, "old", published, "first-published");
        Add(3, "ab", published, "requested");
        Add(4, "last", published, "last-published");
        versionsProperty.SetValue(map, Activator.CreateInstance(versionsProperty.PropertyType, [versions]));
        mapType.GetProperty("LatestVersion")!.SetValue(map, versions.GetValue(0));

        var preview = Activator.CreateInstance(Level("BeatSaverPreviewMediaData"), client, hash)!;
        var remote = Activator.CreateInstance(remoteType, hash, map)!;
        var packet = Activator.CreateInstance(Level("Packets.MpBeatmapPacket"))!;
        packet.GetType().GetField("levelHash")!.SetValue(packet, hash);
        var network = Activator.CreateInstance(Level("NetworkBeatmapLevel"), packet, client)!;
        using var cancellation = new CancellationTokenSource();
        foreach (var level in new[] { preview, remote, network })
        {
            var method = level == preview ? "GetCoverSpriteAsync" : "TryGetCoverSpriteAsync";
            var call = (Task)level.GetType().GetMethod(method)!.Invoke(level, level == preview ? [] : [cancellation.Token])!;
            if (expected == null)
            {
                await call;
                Assert.Null(call.GetType().GetProperty("Result")!.GetValue(call));
            }
            else
            {
                var request = await Assert.ThrowsAsync<CoverRequest>(() => call);
                Assert.Equal(expected, request.Url);
                Assert.Equal(level == preview ? CancellationToken.None : cancellation.Token, request.Token);
            }
        }
    }
}
