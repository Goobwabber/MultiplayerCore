using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Xunit;

namespace MultiplayerCore.Tests;

public sealed class FreshSessionStateTests
{
    [Theory]
    [InlineData("Player", "finished_level", "BeforePartyConnection")]
    [InlineData("Spectator", "is_active", "BeforeDirectConnection")]
    public void MP078_ReusedManagerDropsOnlyThePreviousRoundFlags(string role, string previous, string prefix)
    {
        var game = Environment.GetEnvironmentVariable("BEATSABER_TEST_GAME")!;
        var managed = Path.Combine(game, "Beat Saber_Data", "Managed");
        var context = AssemblyLoadContext.Default;
        Assembly? Resolve(AssemblyLoadContext ctx, AssemblyName name)
        {
            foreach (string folder in new[] { managed, Path.Combine(game, "Libs"), Path.Combine(game, "Plugins") })
            {
                string path = Path.Combine(folder, name.Name + ".dll");
                if (File.Exists(path)) return ctx.LoadFromAssemblyPath(path);
            }
            return null;
        }
        context.Resolving += Resolve;
        try
        {
            // Exercise the game's actual initializer and state setter without opening a connection.
            const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
            var assembly = context.LoadFromAssemblyPath(Path.Combine(managed, "BeatSaber.Multiplayer.Core.dll"));
            var manager = assembly.GetType("BeatSaberMultiplayerSessionManager", true)!;
            var session = RuntimeHelpers.GetUninitializedObject(manager);
            var states = new HashSet<string> { "in_menu", "was_active_at_level_start", previous };
            manager.BaseType!.GetField("_localPlayerState", fields)!.SetValue(session, states);
            var initializer = assembly.GetType("MultiplayerSessionInitializer", true)!;
            var kind = Enum.Parse(assembly.GetType("MultiplayerSessionType", true)!, role);
            var initial = Activator.CreateInstance(initializer, session, kind)!;
            initializer.GetMethod("InitializeLocalPlayerSessionState")!.Invoke(initial, null);

            // Rejoining through the same manager skips the initializer entirely.
            var connectionField = manager.BaseType.GetField("_connectedPlayerManager", fields)!;
            var connection = RuntimeHelpers.GetUninitializedObject(connectionField.FieldType);
            connectionField.SetValue(session, connection);
            var copied = new HashSet<string>(states);
            connectionField.FieldType.BaseType!.GetField("_localPlayerState", fields)!.SetValue(connection, copied);
            states.Remove("wants_to_play_next_level");
            copied.Remove("wants_to_play_next_level");
            manager.BaseType.GetMethod("StartSession")!.Invoke(session, [connection, initial]);
            Assert.Contains(previous, states);
            Assert.DoesNotContain("wants_to_play_next_level", states);

            var core = context.LoadFromAssemblyPath(Environment.GetEnvironmentVariable("MULTIPLAYERCORE_TEST_DLL")!);
            var patch = core.GetType("MultiplayerCore.Patches.FreshSessionStatePatch", true)!;
            patch.GetMethod(prefix, BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [session]);

            Assert.DoesNotContain("finished_level", states);
            Assert.DoesNotContain("was_active_at_level_start", states);
            Assert.DoesNotContain("is_active", states);
            Assert.Contains("in_menu", states);
            Assert.DoesNotContain("wants_to_play_next_level", states);
            Assert.True(copied.SetEquals(states));
            Assert.Equal(role == "Player", states.Contains("player"));
            Assert.Equal(role == "Spectator", states.Contains("spectating"));
        }
        finally { context.Resolving -= Resolve; }
    }
}
