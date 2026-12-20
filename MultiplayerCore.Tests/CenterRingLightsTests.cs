using System.Reflection;
using Xunit;

namespace MultiplayerCore.Tests;

public sealed class CenterRingLightsTests
{
    [Theory]
    [InlineData(5, 1, 9, null)]
    [InlineData(6, 1, 9, null)]
    [InlineData(9, 1, 9, null)]
    [InlineData(10, 1, 9, 9)]
    [InlineData(11, 1, 9, 9)]
    [InlineData(30, 1, 9, 9)]
    [InlineData(100, 1, 9, 9)]
    [InlineData(5, 2, 10, null)]
    [InlineData(6, 2, 10, 5)]
    [InlineData(30, 2, 9, 4)]
    [InlineData(10, 1, 1, 1)]
    [InlineData(10, 0, 0, null)]
    [InlineData(10, 1, 0, 0)]
    [InlineData(10, 2, 1, 0)]
    public void MP092_OverflowUsesDistinctRegisteredLightsAtNonLocalTrackAngles(
        int spots, int rows, int lights, int? expectedCount)
    {
        using var scope = new GameAssemblyScope();
        var patch = scope.Core.GetType("MultiplayerCore.Patchers.CenterRingLightsPatcher", true)!;
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
        var guard = patch.GetMethod("OverflowRingCount", flags)!;
        var place = patch.GetMethod("RingPlacement", flags)!;
        var result = (int?)guard.Invoke(null, [spots, rows, lights]);
        Assert.Equal(expectedCount, result);
        if (result is not int count || count == 0) return;

        var used = new HashSet<int>();
        var previous = 0;
        for (int i = 0; i < count; i++)
        {
            var (firstLine, angle) = ((int, float))place.Invoke(null, [i, count, spots, rows])!;
            Assert.True(float.IsFinite(angle));
            var spot = (int)MathF.Round(angle * spots / 360f);
            Assert.InRange(spot, previous + 1, spots - 1);
            Assert.Equal(360f / spots * spot, angle, 4);
            Assert.InRange(MathF.Abs(spot - 0.5f - (i + 0.5f) * (spots - 1) / count), 0f, 0.5001f);
            if (count == spots - 1) Assert.Equal((spot % count) * rows, firstLine);
            previous = spot;
            for (int row = 0; row < rows; row++)
            {
                Assert.InRange(firstLine + row, 0, lights - 1);
                Assert.True(used.Add(firstLine + row));
            }
        }
        Assert.Contains(0, used);
        Assert.Equal(count * rows, used.Count);
    }
}
