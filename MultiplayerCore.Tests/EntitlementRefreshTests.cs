using System.Reflection;
using Xunit;

namespace MultiplayerCore.Tests;

public sealed class EntitlementRefreshTests
{
    [Fact]
    public void MP083_SongReloadInvalidatesChangedAnswersOnceOutsideDownloads()
    {
        using var scope = new GameAssemblyScope();
        var type = scope.Core.GetType("MultiplayerCore.Objects.EntitlementRefresh", true)!;
        var refresh = Activator.CreateInstance(type)!;
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        void Record(string id, bool? answer) => type.GetMethod("Record", flags)!.Invoke(refresh, [id, answer]);
        var installed = new Dictionary<string, bool?>();
        Func<string, bool?> current = id => installed.GetValueOrDefault(id);
        bool Notify(bool inLobby = true, string? loading = null) =>
            (bool)type.GetMethod("ConsumeChange", flags)!.Invoke(refresh, [inLobby, loading, current])!;

        Record("A", null);
        installed["B"] = true;
        Assert.False(Notify());
        installed["A"] = true;
        Assert.False(Notify(inLobby: false));
        Assert.True(Notify());
        Assert.False(Notify());
        Record("A", true);
        Assert.False(Notify());
        installed["A"] = false;
        Assert.True(Notify());
        Record("A", false);
        installed.Remove("A");
        Assert.True(Notify());
        Record("A", null);
        installed["A"] = true;
        Assert.False(Notify(loading: "A"));
        Assert.False(Notify());
        Record("A", true);
        type.GetMethod("Clear", flags)!.Invoke(refresh, null);
        installed.Clear();
        Assert.False(Notify());
    }
}
