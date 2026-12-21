using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using Mono.Cecil;
using Xunit;

namespace MultiplayerCore.Tests;

public sealed class SkippedIntroTests
{
    public class Player : DispatchProxy
    {
        public bool Local;
        public int Lookups;

        protected override object Invoke(MethodInfo? method, object?[]? args)
        {
            switch (method!.Name)
            {
                case "get_isMe": return Local;
                case "get_userId": Lookups++; return "departed";
                default: throw new NotSupportedException(method.Name);
            }
        }
    }

    [Theory]
    [InlineData(0, -1)]
    [InlineData(4, -1)]
    [InlineData(5, 0)]
    [InlineData(5, 4)]
    [InlineData(5, -1)]
    [InlineData(6, 0)]
    [InlineData(6, 3)]
    [InlineData(6, 5)]
    [InlineData(11, 8)]
    [InlineData(30, -1)]
    public void MP095_SkippedIntroCoversEachRemoteExactlyOnce(int count, int local)
    {
        using var scope = new GameAssemblyScope();
        var type = scope.Game("Main").GetType("MultiplayerPlayersManager", true)!;
        var manager = RuntimeHelpers.GetUninitializedObject(type);
        const BindingFlags fields = BindingFlags.NonPublic | BindingFlags.Instance;
        var roster = type.GetField("_allActiveAtGameStartPlayers", fields)!;
        var playerType = roster.FieldType.GetGenericArguments()[0];
        var players = Array.CreateInstance(playerType, count);
        for (int i = 0; i < count; ++i)
        {
            var player = (Player)DispatchProxy.Create(playerType, typeof(Player));
            player.Local = i == local;
            players.SetValue(player, i);
        }
        roster.SetValue(manager, players);
        // No live Unity objects. A departed player has no facade, so record every attempted
        // lookup and verify that an absent controller does not prevent checking later players.
        var map = type.GetField("_connectedPlayerControllersMap", fields)!;
        map.SetValue(manager, Activator.CreateInstance(map.FieldType));

        var patch = scope.Core.GetType("MultiplayerCore.Patches.IntroAnimationPatches", true)!;
        const BindingFlags methods = BindingFlags.NonPublic | BindingFlags.Static;
        var bound = ((IEnumerable)patch.GetMethod("GetActivePlayersAttacher", methods)!
            .Invoke(null, [manager])!).Cast<Player>().ToList();
        patch.GetMethod("FinishSkippedIntro", methods)?.Invoke(null, [manager]);

        var remotes = players.Cast<Player>().Where(p => !p.Local).ToList();
        Assert.Equal(remotes.Take(4), bound.Where(p => !p.Local));
        Assert.All(players.Cast<Player>(), p =>
            Assert.Equal(p.Local || bound.Contains(p) ? 0 : 1, p.Lookups));
    }

    [Fact]
    public void MP095_OnlySeekAndEvaluateTheRemoteIntroOnSkip()
    {
        using var assembly = AssemblyDefinition.ReadAssembly(Environment.GetEnvironmentVariable("MULTIPLAYERCORE_TEST_DLL")!);
        var type = assembly.MainModule.GetType("MultiplayerCore.Patches.IntroAnimationPatches");
        var finish = Assert.Single(type.Methods, m => m.Name == "FinishSkippedIntro");
        Assert.Contains(finish.CustomAttributes, a => a.AttributeType.Name == "HarmonyPostfix");
        Assert.Contains(finish.CustomAttributes, a => a.AttributeType.Name == "HarmonyPatch" &&
            a.ConstructorArguments.Any(arg => arg.Value as string == "TransitionToAfterIntroAnimationState"));
        var members = finish.Body.Instructions.Select(i => i.Operand).OfType<MemberReference>().ToList();
        Assert.Contains(members, m => m.DeclaringType?.Name == "MultiplayerConnectedPlayerIntroAnimator"
            && m.Name == "_introPlayableDirector");
        Assert.Equal(["get_duration", "set_time", "Evaluate"],
            members.Where(m => m.DeclaringType?.Name == "PlayableDirector").Select(m => m.Name));
    }
}
