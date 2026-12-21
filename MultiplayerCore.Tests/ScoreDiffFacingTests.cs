using System.Reflection;
using Xunit;

namespace MultiplayerCore.Tests;

public sealed class ScoreDiffFacingTests
{
    private const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Static;
    private const string PatchType = "MultiplayerCore.Patchers.ScoreDiffFacingPatcher";

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void MP094_RemoteLabelsFaceTheCameraAcrossTheCircle(int players)
    {
        using var scope = new GameAssemblyScope();
        var yaw = scope.Core.GetType(PatchType, true)!.GetMethod("PanelYaw", Flags)!;
        var angle = scope.Game("Main").GetType("MultiplayerPlayerPlacement", true)!
            .GetMethod("GetOuterCirclePositionAngleForPlayer")!;

        // PC 1.47 layout radius and the remote score panel's forward offset.
        const float radius = 30f, panelOffset = 11.714f;
        for (int i = 1; i < players; i++)
        {
            float playerYaw = (float)angle.Invoke(null, [i, 0, 360f / players])! * MathF.PI / 180f;
            float x = (panelOffset - radius) * MathF.Sin(playerYaw);
            float z = radius + (panelOffset - radius) * MathF.Cos(playerYaw);
            foreach (var (cameraX, cameraZ) in new[] { (0f, 0f), (0f, 2f * radius), (2f, radius) })
            {
                float dx = x - cameraX, dz = z - cameraZ;
                float panelYaw = Assert.IsType<float>(yaw.Invoke(null, [dx, dz]));
                float textYaw = (panelYaw + 90f) * MathF.PI / 180f;
                float dot = (MathF.Sin(textYaw) * dx + MathF.Cos(textYaw) * dz) / MathF.Sqrt(dx * dx + dz * dz);
                Assert.Equal(1f, dot, 5);
            }
        }
    }

    [Fact]
    public void MP094_IgnoreLocalDuelHiddenOrMissingPlayersAndDegenerateDirections()
    {
        using var scope = new GameAssemblyScope();
        var patch = scope.Core.GetType(PatchType, true)!;
        var guard = patch.GetMethod("IsRemoteLabel", Flags)!;
        var yaw = patch.GetMethod("PanelYaw", Flags)!;
        bool Update(bool active, bool automatic, bool? isMe)
            => (bool)guard.Invoke(null, [active, automatic, isMe])!;
        Assert.True(Update(true, true, false));
        Assert.False(Update(false, true, false));
        Assert.False(Update(true, false, false));
        Assert.False(Update(true, true, true));
        Assert.False(Update(true, true, null));
        Assert.Null(yaw.Invoke(null, [0f, 0f]));
        Assert.Null(yaw.Invoke(null, [0f, 0.0001f]));
        Assert.Null(yaw.Invoke(null, [float.NaN, 1f]));
        Assert.Null(yaw.Invoke(null, [1f, float.PositiveInfinity]));
    }
}
