using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Xunit;

namespace MultiplayerCore.Tests;

internal sealed class GameAssemblyScope : IDisposable
{
    private readonly string _game = Environment.GetEnvironmentVariable("BEATSABER_TEST_GAME")!;
    private readonly AssemblyLoadContext _context = AssemblyLoadContext.Default;
    public GameAssemblyScope() => _context.Resolving += Resolve;
    public void Dispose() => _context.Resolving -= Resolve;
    public Assembly Core => _context.LoadFromAssemblyPath(Environment.GetEnvironmentVariable("MULTIPLAYERCORE_TEST_DLL")!);
    public Assembly Game(string name) => _context.LoadFromAssemblyPath(Path.Combine(_game, "Beat Saber_Data", "Managed", name + ".dll"));

    private Assembly? Resolve(AssemblyLoadContext context, AssemblyName name)
    {
        foreach (string dir in new[] { "Beat Saber_Data/Managed", "Libs", "Plugins" })
        {
            string path = Path.Combine(_game, dir, name.Name + ".dll");
            if (File.Exists(path)) return context.LoadFromAssemblyPath(path);
        }
        return null;
    }
}

public sealed class ChartLoadTests
{
    public class Rpc : DispatchProxy
    {
        public readonly List<(string, string)> Replies = new();
        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            Assert.Equal("SetIsEntitledToLevel", method!.Name);
            Replies.Add(((string)args![0]!, args[1]!.ToString()!));
            return null;
        }
    }

    [Theory]
    [InlineData(false, false, null, "NotOwned")]
    [InlineData(true, false, null, "NotOwned")]
    [InlineData(true, true, "MissingMod", "NotOwned")]
    [InlineData(true, true, "InstalledMod", "Ok")]
    [InlineData(true, true, null, "Ok")]
    public void MP084_ReportOnlyTheFinalPlayableChart(bool loaded, bool hasChart, string? requirement, string expected)
    {
        using var scope = new GameAssemblyScope();
        var models = scope.Game("DataModels");
        var level = models.GetType("FileSystemBeatmapLevelData", true)!;
        var chartsType = level.GetConstructors().Single().GetParameters()[3].ParameterType;
        var charts = (IDictionary)Activator.CreateInstance(chartsType)!;
        var keyType = models.GetType("BeatmapKey", true)!;
        var key = Activator.CreateInstance(keyType)!;
        keyType.GetField("levelId")!.SetValue(key, "custom_level_A");
        if (hasChart)
            charts.Add(Activator.CreateInstance(chartsType.GenericTypeArguments[0])!,
                RuntimeHelpers.GetUninitializedObject(chartsType.GenericTypeArguments[1]));
        var data = loaded ? Activator.CreateInstance(level, "test", "", "", charts) : null;
        var rpc = (Rpc)DispatchProxy.Create(scope.Game("BeatSaber.Multiplayer.Core").GetType("IMenuRpcManager", true)!, typeof(Rpc));
        var report = scope.Core.GetType("MultiplayerCore.Objects.MpLevelLoader", true)!
            .GetMethod("ReportLoadStatus", BindingFlags.Static | BindingFlags.NonPublic)!;
        object?[] args = [rpc, key, data, requirement == null ? null : new[] { requirement }, new[] { "InstalledMod" }];
        report.Invoke(null, args);
        Assert.Equal(("custom_level_A", expected), Assert.Single(rpc.Replies));
        Assert.Same(expected == "Ok" ? data : null, args[2]);
    }
}
