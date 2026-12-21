using System.Reflection;
using System.Runtime.Loader;
using Xunit;

namespace MultiplayerCore.Tests;

// Exercise the shipped game's managed buffer without starting Unity or installing patches.
public sealed class LocalSyncIntervalsTests
{
    [Theory]
    [InlineData("NodePoseSyncStateManager", 100)]
    [InlineData("ScoreSyncStateManager", 500)]
    public void MP057_ChangesCadenceWithoutResettingState(string manager, int fullMs)
    {
        string game = Environment.GetEnvironmentVariable("BEATSABER_TEST_GAME")!;
        string managed = Path.Combine(game, "Beat Saber_Data", "Managed");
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
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            var mod = context.LoadFromAssemblyPath(Environment.GetEnvironmentVariable("MULTIPLAYERCORE_TEST_DLL")!);
            var type = mod.GetType("MultiplayerCore.NodePoseSyncState.LocalSyncIntervals", true)!;
            var intervals = Activator.CreateInstance(type)!;
            var networking = context.LoadFromAssemblyPath(Path.Combine(managed, "Networking.dll"));
            var sync = networking.GetType(manager, true)!.BaseType!;
            var local = sync.GetProperty("localState")!.PropertyType;
            var buffer = local.GetField("_stateBuffer", flags)!.FieldType;
            object NewBuffer() => Activator.CreateInstance(buffer, (long)fullMs, 20L, 32, null, null)!;
            var b = NewBuffer();
            var apply = type.GetMethod("Apply", flags)!.MakeGenericMethod(buffer);
            void Receive(bool owner, long delta, long full) =>
                type.GetMethod("Receive", flags)!.Invoke(intervals, [owner, delta, full]);
            long Rate(string name) => (long)buffer.GetField(name, flags)!.GetValue(b)!;
            void CheckRates(long delta, long full)
            {
                apply.Invoke(intervals, [b]);
                Assert.Equal(delta, Rate("_deltaUpdateFrequency"));
                Assert.Equal(full, Rate("_fullStateUpdateFrequency"));
            }

            var key = Enum.ToObject(buffer.GenericTypeArguments[1], 0);
            object State() => buffer.GetMethod("GetState", flags | BindingFlags.DeclaredOnly)!.Invoke(b, [key])!;
            void Tick(long time) => buffer.GetMethod("SetTime")!.Invoke(b, [time]);
            bool Sent(string method) => (bool)buffer.GetMethod(method)!.Invoke(b, new object?[3])!;
            Tick(1000);
            Assert.True(Sent("TryGetSerializedState"));
            object latest = State();
            if (latest is int) latest = 123;
            else
            {
                var position = latest.GetType().GetField("position")!;
                var vector = position.GetValue(latest)!;
                var x = vector.GetType().GetField("_x", flags)!;
                x.SetValue(vector, Convert.ChangeType(7, x.FieldType));
                position.SetValue(latest, vector);
            }
            buffer.GetMethod("SetState")!.Invoke(b, [key, latest]);

            Receive(false, 1000, 1000);
            Receive(true, 0, 1000);
            Receive(true, 1000, -1);
            CheckRates(20, fullMs);
            Receive(true, 1000, 1000);
            Receive(true, 1000, 1000);
            CheckRates(1000, 1000);
            Tick(1600);
            Assert.False(Sent("TryGetSerializedState"));
            Assert.False(Sent("TryGetSerializedStateDelta"));
            Assert.Equal(latest, State());

            Receive(true, 20, fullMs);
            CheckRates(20, fullMs);
            Assert.True(Sent("TryGetSerializedState"));
            Receive(true, 20, fullMs);
            CheckRates(20, fullMs);
            Assert.False(Sent("TryGetSerializedState"));

            Tick(1620);
            Assert.True(Sent("TryGetSerializedStateDelta"));
            Receive(true, 1000, 1000);
            CheckRates(1000, 1000);
            Tick(1800);
            Assert.False(Sent("TryGetSerializedStateDelta"));
            Assert.Equal(latest, State());

            // A new buffer inherits the latest request, except after disconnect.
            Receive(true, 1000, 1000);
            apply.Invoke(intervals, [null]);
            b = NewBuffer();
            CheckRates(1000, 1000);
            type.GetMethod("Clear", flags)!.Invoke(intervals, [null]);
            b = NewBuffer();
            CheckRates(20, fullMs);
        }
        finally { context.Resolving -= Resolve; }
    }
}
