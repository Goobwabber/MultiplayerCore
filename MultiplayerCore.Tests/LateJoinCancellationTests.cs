using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Xunit;

namespace MultiplayerCore.Tests;

public sealed class LateJoinCancellationTests
{
    [Fact]
    public void MP075_CancelledLateJoinRestoresTheNextRoundWithoutChangingActiveLoads()
    {
        var game = Environment.GetEnvironmentVariable("BEATSABER_TEST_GAME")!;
        var managed = Path.Combine(game, "Beat Saber_Data", "Managed");
        var context = AssemblyLoadContext.Default;
        Assembly? Resolve(AssemblyLoadContext ctx, AssemblyName name)
        {
            foreach (string folder in new[] { managed, Path.Combine(game, "Libs"), Path.Combine(game, "Plugins") })
            {
                var path = Path.Combine(folder, name.Name + ".dll");
                if (File.Exists(path)) return ctx.LoadFromAssemblyPath(path);
            }
            return null;
        }
        context.Resolving += Resolve;
        try
        {
            const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            var main = context.LoadFromAssemblyPath(Path.Combine(managed, "Main.dll"));
            var controller = main.GetType("LobbyGameStateController", true)!;
            var modelField = controller.GetField("_lobbyGameStateModel", fields)!;
            var model = Activator.CreateInstance(modelField.FieldType)!;
            var gameState = model.GetType().GetProperty("gameState")!;
            var setState = model.GetType().GetMethod("SetGameState", new[] { gameState.PropertyType })!;
            var stateField = controller.GetField("_state", fields)!;
            object State(string name) => Enum.Parse(stateField.FieldType, name);

            // A Game response was cached before results. In 1.47 cancellation alone
            // leaves that response unchanged when no StartLevel was received.
            var gameController = RuntimeHelpers.GetUninitializedObject(controller);
            modelField.SetValue(gameController, model);
            stateField.SetValue(gameController, State("LobbySetup"));
            setState.Invoke(model, [Enum.Parse(gameState.PropertyType, "Game")]);
            var cancel = controller.GetMethod("HandleMenuRpcManagerCancelledLevelStart", fields)!;
            cancel.Invoke(gameController, ["owner"]);
            Assert.Equal("Game", gameState.GetValue(model)!.ToString());

            var core = context.LoadFromAssemblyPath(Environment.GetEnvironmentVariable("MULTIPLAYERCORE_TEST_DLL")!);
            var patch = core.GetType("MultiplayerCore.Patchers.LateJoinCancellationPatcher", true)!;
            var restore = patch.GetMethod("TryRestoreLobby", BindingFlags.NonPublic | BindingFlags.Static)!;
            bool Apply(string state = "LobbySetup", bool started = false, string? owner = "owner", string sender = "owner") =>
                (bool)restore.Invoke(null, [model, State(state), started, owner, sender])!;

            Assert.False(Apply(owner: null));
            Assert.False(Apply(sender: "guest"));
            Assert.False(Apply(started: true));
            Assert.False(Apply("LobbyCountdown"));
            Assert.False(Apply("GameStarting"));
            Assert.False(Apply("GameRunning"));
            Assert.False(Apply("None"));
            Assert.Equal("Game", gameState.GetValue(model)!.ToString());

            Assert.True(Apply());
            cancel.Invoke(gameController, ["owner"]);
            Assert.Equal("Lobby", gameState.GetValue(model)!.ToString());
            Assert.False(Apply());
        }
        finally { context.Resolving -= Resolve; }
    }
}
