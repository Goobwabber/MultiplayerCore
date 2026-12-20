using System.Reflection;
using System.Runtime.CompilerServices;
using Xunit;

namespace MultiplayerCore.Tests;

public sealed class ChartEntitlementTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MP085_RequirementsFollowTheRequestedChart(bool remote)
    {
        using var scope = new GameAssemblyScope();
        var checker = scope.Core.GetType("MultiplayerCore.Objects.MpEntitlementChecker", true)!;
        var check = checker.GetMethod(remote ? "CanPlayRemote" : "CanPlayLocal", BindingFlags.Static | BindingFlags.NonPublic)!;
        var chartsType = check.GetParameters()[0].ParameterType;
        var chartType = remote ? chartsType.GenericTypeArguments[0] : chartsType.GetElementType()!;
        var keyType = scope.Game("DataModels").GetType("BeatmapKey", true)!;
        object Key(string characteristic, string difficulty)
        {
            var key = Activator.CreateInstance(keyType)!;
            keyType.GetField("levelId")!.SetValue(key, "A");
            foreach (var (field, value) in new[] { ("characteristic", characteristic), ("difficulty", difficulty) })
            {
                var f = keyType.GetField(field)!;
                f.SetValue(key, Enum.Parse(f.FieldType, value));
            }
            return key;
        }

        object Chart(string characteristic, string difficulty, bool missing)
        {
            var chart = RuntimeHelpers.GetUninitializedObject(chartType);
            if (remote)
            {
                foreach (var (prop, value) in new[] { ("Characteristic", characteristic), ("Difficulty", difficulty) })
                {
                    var field = chartType.GetField($"<{prop}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!;
                    field.SetValue(chart, Enum.Parse(field.FieldType, value));
                }
                chartType.GetField("<NoodleExtensions>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(chart, missing);
            }
            else
            {
                chartType.GetField("_beatmapCharacteristicName")!.SetValue(chart, characteristic);
                var diff = chartType.GetField("_difficulty")!;
                diff.SetValue(chart, Enum.Parse(diff.FieldType, difficulty));
                var data = chartType.GetField("additionalDifficultyData")!;
                var requirements = RuntimeHelpers.GetUninitializedObject(data.FieldType);
                data.FieldType.GetField("_requirements")!.SetValue(requirements, missing ? new[] { "Specific Mod" } : Array.Empty<string>());
                data.SetValue(chart, requirements);
            }
            return chart;
        }

        var resolve = scope.Core.GetType("MultiplayerCore.Objects.EntitlementContext", true)!
            .GetMethod("Resolve", BindingFlags.NonPublic | BindingFlags.Static)!;
        var selected = Key("Standard", "Expert");
        var loading = Key("OneSaber", "Hard");
        Assert.Null(resolve.Invoke(null, ["B", loading, selected]));
        Assert.Equal(selected, resolve.Invoke(null, ["A", null, selected]));
        Assert.Equal(loading, resolve.Invoke(null, ["A", loading, selected]));

        var charts = Array.CreateInstance(chartType, 3);
        charts.SetValue(Chart("Standard", "Hard", false), 0);
        charts.SetValue(Chart("Standard", "Expert", true), 1);
        charts.SetValue(Chart("OneSaber", "Hard", true), 2);
        bool CanPlay(object? key, params string[] capabilities) =>
            (bool)check.Invoke(null, [charts, key, capabilities])!;
        Assert.True(CanPlay(null));
        Assert.True(CanPlay(Key("Standard", "Hard")));
        Assert.False(CanPlay(Key("Standard", "Expert")));
        Assert.False(CanPlay(Key("OneSaber", "Hard")));
        Assert.False(CanPlay(Key("OneSaber", "Expert")));
        Assert.True(CanPlay(Key("OneSaber", "Hard"), remote ? "Noodle Extensions" : "Specific Mod"));
        charts.SetValue(Chart("Standard", "Hard", true), 0);
        Assert.False(CanPlay(null));
        charts.SetValue(Chart(remote ? "_90Degree" : "90Degree", "Hard", false), 0);
        Assert.True(CanPlay(Key("Degree90", "Hard")));
        Assert.False(CanPlay(Key("Standard", "Hard")));
    }
}
