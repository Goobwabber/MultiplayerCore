using System.Collections;
using Xunit;

namespace MultiplayerCore.Tests;

public sealed class BeatSaverRequirementsTests
{
    [Fact]
    public void MP091_RemoteRequirementsUseTheRequestedVersionAndSerializedChart()
    {
        using var scope = new GameAssemblyScope();
        var levelType = scope.Core.GetType("MultiplayerCore.Beatmaps.BeatSaverBeatmapLevel", true)!;
        var mapType = levelType.GetConstructors().Single().GetParameters()[1].ParameterType;
        var versionType = mapType.GetProperty("Versions")!.PropertyType.GenericTypeArguments.Single();
        var chartType = versionType.GetProperty("Difficulties")!.PropertyType.GenericTypeArguments.Single();

        static void SetCollection(object target, string name, Type type, params object[] entries)
        {
            var property = target.GetType().GetProperty(name)!;
            var array = Array.CreateInstance(type, entries.Length);
            for (int i = 0; i < entries.Length; i++) array.SetValue(entries[i], i);
            property.SetValue(target, Activator.CreateInstance(property.PropertyType, [array]));
        }

        object Chart(string characteristic, string difficulty, bool noodle, bool mapping)
        {
            var chart = Activator.CreateInstance(chartType, nonPublic: true)!;
            foreach (var (name, value) in new[] { ("Characteristic", characteristic), ("Difficulty", difficulty) })
            {
                var prop = chartType.GetProperty(name)!;
                prop.SetValue(chart, Enum.Parse(prop.PropertyType, value));
            }
            chartType.GetProperty("NoodleExtensions")!.SetValue(chart, noodle);
            chartType.GetProperty("MappingExtensions")!.SetValue(chart, mapping);
            chartType.GetProperty("Chroma")!.SetValue(chart, true);
            return chart;
        }

        var version = Activator.CreateInstance(versionType, nonPublic: true)!;
        versionType.GetProperty("Hash")!.SetValue(version, "ab");
        SetCollection(version, "Difficulties", chartType,
            Chart("Standard", "Hard", false, false),
            Chart("Standard", "Expert", true, false),
            Chart("_90Degree", "Expert", false, true),
            Chart("_360Degree", "Expert", true, true));
        var map = Activator.CreateInstance(mapType, nonPublic: true)!;
        var otherVersion = Activator.CreateInstance(versionType, nonPublic: true)!;
        versionType.GetProperty("Hash")!.SetValue(otherVersion, "cd");
        SetCollection(otherVersion, "Difficulties", chartType, Chart("Standard", "Expert", false, false));
        SetCollection(map, "Versions", versionType, otherVersion, version);
        IDictionary Read(string hash) => (IDictionary)levelType.GetProperty("Requirements")!
            .GetValue(Activator.CreateInstance(levelType, hash, map))!;
        var requirements = Read("AB");
        string[] Get(string characteristic, string difficulty)
        {
            var charts = Assert.IsAssignableFrom<IDictionary>(requirements[characteristic]);
            var key = charts.Keys.Cast<object>().Single(d => d.ToString() == difficulty);
            return Assert.IsType<string[]>(charts[key]);
        }

        Assert.Empty(Get("Standard", "Hard"));
        Assert.Equal(["Noodle Extensions"], Get("Standard", "Expert"));
        Assert.Equal(["Mapping Extensions"], Get("90Degree", "Expert"));
        Assert.Equal(["Noodle Extensions", "Mapping Extensions"], Get("360Degree", "Expert"));
        Assert.Empty(Read("DIFFERENT"));
    }
}
