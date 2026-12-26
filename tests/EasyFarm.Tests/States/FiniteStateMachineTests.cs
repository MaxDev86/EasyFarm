using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using EasyFarm.Infrastructure;
using EasyFarm.States;
using EasyFarm.Tests.TestTypes;
using EasyFarm.Tests.TestTypes.Mocks;
using EasyFarm.UserSettings;
using MemoryAPI;
using MemoryAPI.Navigation;
using Xunit;

namespace EasyFarm.Tests.States
{
    [Collection("Session")]
    public class FiniteStateMachineTests : AbstractTestBase
    {
        [Fact]
        public void KeepsRunningWhileTheGameIsUnreadable()
        {
            var passes = Run(pass => { if (pass <= 50) throw new GameStateUnavailableException("zoning"); }, until: 60);
            Assert.True(passes >= 60);
        }

        [Theory]
        [InlineData(typeof(InvalidOperationException))] // Such as from a list edited during a pass.
        [InlineData(typeof(ArgumentOutOfRangeException))]
        [InlineData(typeof(NullReferenceException))]
        public void SurvivesASingleFailure(Type type)
        {
            var passes = Run(pass => { if (pass % 2 == 0) throw (Exception)Activator.CreateInstance(type); }, until: 60);
            Assert.True(passes >= 60);
        }

        [Fact]
        public void StatesWithTheSamePriorityKeepTheirOrder()
        {
            // List.Sort only happens to do so for up to 16 items.
            var order = new List<int>();
            var states = new List<IState>();
            for (var i = 0; i < 40; i++)
            {
                var index = i;
                states.Add(new FakeState(pass => { if (pass <= 3) order.Add(index); }) { Priority = i % 4 });
            }

            var last = (FakeState)states[36];
            var sut = new FiniteStateMachine(MockEliteAPI.AsMemoryApi(), states);
            sut.Start();
            Assert.True(SpinWait.SpinUntil(() => last.Passes > 3, 5000));
            Assert.True(sut.Stop());

            var expected = Enumerable.Range(0, 40).OrderByDescending(x => x % 4).ToList();
            Assert.Equal(expected.Concat(expected).Concat(expected), order);
        }

        [Fact]
        public void GivesUpWhenEveryPassFails()
        {
            var passes = Run(pass => throw new InvalidOperationException("broken"), until: 60);
            Assert.Equal(10, passes);
        }

        [Fact]
        public void StateCanStopTheMachineItRunsOn()
        {
            FiniteStateMachine sut = null;
            var state = new FakeState(pass => sut.Stop());
            sut = new FiniteStateMachine(MockEliteAPI.AsMemoryApi(), new[] { state });

            sut.Start();

            Assert.True(SpinWait.SpinUntil(() => state.Passes == 1, 5000));
            Thread.Sleep(100);
            Assert.Equal(1, state.Passes);
        }

        [Fact]
        public void StopInterruptsABlockedStateAndReleasesTheKeys()
        {
            var entered = new ManualResetEventSlim();
            var interrupted = new ManualResetEventSlim();
            var state = new FakeState(pass =>
            {
                MockEliteAPI.Navigator.IsRunning = true;
                entered.Set();
                try
                {
                    Thread.Sleep(Timeout.Infinite);
                }
                finally
                {
                    interrupted.Set();
                }
            });
            var sut = new FiniteStateMachine(MockEliteAPI.AsMemoryApi(), new[] { state });

            sut.Start();
            Assert.True(entered.Wait(5000));
            Assert.True(sut.Stop());

            // Both must already have happened when Stop returns.
            Assert.True(interrupted.IsSet);
            Assert.False(MockEliteAPI.Navigator.IsRunning);
        }

        [Fact]
        public void StopWaitsForAStateThatSwallowsTheFirstInterrupt()
        {
            var entered = new ManualResetEventSlim();
            var state = new FakeState(pass =>
            {
                MockEliteAPI.Navigator.IsRunning = true;
                entered.Set();
                try
                {
                    Thread.Sleep(Timeout.Infinite);
                }
                catch (ThreadInterruptedException)
                {
                    Thread.Sleep(Timeout.Infinite);
                }
            });
            var sut = new FiniteStateMachine(MockEliteAPI.AsMemoryApi(), new[] { state });

            sut.Start();
            Assert.True(entered.Wait(5000));

            Assert.True(sut.Stop());
            Assert.False(MockEliteAPI.Navigator.IsRunning);
        }

        [Fact]
        public void RestartWaitsForARunThatStoppedItself()
        {
            FiniteStateMachine sut = null;
            var active = 0;
            var overlapped = false;
            var hasStoppedItself = new ManualResetEventSlim();
            var restarted = new ManualResetEventSlim();
            var state = new FakeState(pass =>
            {
                if (Interlocked.Increment(ref active) > 1) overlapped = true;
                if (pass == 1)
                {
                    Assert.False(sut.Stop());
                    hasStoppedItself.Set();
                    Thread.Sleep(200);
                }
                else
                {
                    MockEliteAPI.Navigator.IsRunning = true;
                    restarted.Set();
                }

                Interlocked.Decrement(ref active);
            });
            sut = new FiniteStateMachine(MockEliteAPI.AsMemoryApi(), new[] { state });

            sut.Start();
            Assert.True(hasStoppedItself.Wait(5000));
            Assert.True(sut.Start());

            // The old run's cleanup must not release the keys of the new one.
            Assert.True(restarted.Wait(5000));
            Thread.Sleep(300);
            Assert.True(MockEliteAPI.Navigator.IsRunning);
            Assert.False(overlapped);
            Assert.True(sut.Stop());
        }

        [Fact]
        public void NothingIsRestartedOrDetachedWhileAThreadIsStuck()
        {
            var entered = new ManualResetEventSlim();
            var isStuck = true;
            var state = new FakeState(pass =>
            {
                entered.Set();
                while (Volatile.Read(ref isStuck)) Thread.SpinWait(1000);
            });
            var memory = new DisposableMemory(MockEliteAPI);
            var sut = new FiniteStateMachine(memory, new[] { state }) { StopTimeout = TimeSpan.FromMilliseconds(600) };

            try
            {
                sut.Start();
                Assert.True(entered.Wait(5000));
                Assert.False(sut.Start());
                Assert.Equal(1, state.Passes);

                Assert.False(Session.Close(memory, new GameEngine(memory, sut)));
                Assert.False(memory.IsDisposed);
            }
            finally
            {
                Volatile.Write(ref isStuck, false);
            }

            Assert.True(SpinWait.SpinUntil(sut.Stop, 5000));
            Assert.True(Session.Close(memory, new GameEngine(memory, sut)));
            Assert.True(memory.IsDisposed);
        }

        [Theory]
        [InlineData("", 100, false)]
        [InlineData("  ", 100, false)]
        [InlineData("", 1, true)]
        [InlineData("Somebody", 100, true)]
        public void ARouteOutOfReachPreventsTheStartOnlyWhenItIsWalked(string followedPlayer, float x, bool expected)
        {
            var previous = Config.Instance;
            MockEliteAPI.Player.Position = new Position();
            var memory = MockEliteAPI.AsMemoryApi();
            var sut = new GameEngine(memory, new FiniteStateMachine(memory, new[] { new RecordingState() }));
            try
            {
                Config.Instance = Config.CreateDefault();
                Config.Instance.FollowedPlayer = followedPlayer;
                Config.Instance.Route.Waypoints.Add(new Position { X = x });

                Assert.Equal(expected, sut.Start());
                Assert.Equal(expected, sut.IsWorking);
            }
            finally
            {
                Assert.True(sut.Close());
                Config.Instance = previous;
            }
        }

        [Theory]
        [InlineData(true, "Enter Enter")]
        [InlineData(false, "Enter Exit")] // Such as standing up when there is no more need to rest.
        public void AStateThatWasActiveWhenStoppedIsEnteredAgainOrExited(bool isStillRunnable, string expected)
        {
            var state = new RecordingState { IsRunnable = true };
            var sut = new FiniteStateMachine(MockEliteAPI.AsMemoryApi(), new[] { state });

            RunPasses(sut, state);
            state.IsRunnable = isStillRunnable;
            RunPasses(sut, state);

            Assert.Equal(expected, string.Join(" ", state.Transitions));
        }

        private static void RunPasses(FiniteStateMachine sut, RecordingState state)
        {
            var target = state.Checks + 3;
            Assert.True(sut.Start());
            Assert.True(SpinWait.SpinUntil(() => state.Checks >= target, 5000));
            Assert.True(sut.Stop());
        }

        private class RecordingState : BaseState
        {
            private int _checks;

            public RecordingState()
            {
                Enabled = true;
            }

            public bool IsRunnable { get; set; }

            public int Checks => Volatile.Read(ref _checks);

            public List<string> Transitions { get; } = new List<string>();

            public override bool Check()
            {
                Interlocked.Increment(ref _checks);
                return IsRunnable;
            }

            public override void Enter() => Transitions.Add("Enter");

            public override void Exit() => Transitions.Add("Exit");
        }

        private class DisposableMemory : MockEliteAPIAdapter, IDisposable
        {
            public DisposableMemory(MockEliteAPI mock) : base(mock)
            {
            }

            public bool IsDisposed { get; private set; }

            public void Dispose()
            {
                IsDisposed = true;
            }
        }

        private class Session : ViewModelBase
        {
            public static bool Close(IMemoryAPI memory, GameEngine engine)
            {
                FFACE = memory;
                GameEngine = engine;
                return CloseSession();
            }
        }

        private int Run(Action<int> onPass, int until)
        {
            var state = new FakeState(onPass);
            var sut = new FiniteStateMachine(MockEliteAPI.AsMemoryApi(), new[] { state });
            sut.Start();
            SpinWait.SpinUntil(() => state.Passes >= until, 1000);
            sut.Stop();
            return state.Passes;
        }

        private class FakeState : BaseState
        {
            private readonly Action<int> _onPass;
            private int _passes;

            public FakeState(Action<int> onPass)
            {
                _onPass = onPass;
                Enabled = true;
            }

            public int Passes => Volatile.Read(ref _passes);

            public override bool Check()
            {
                _onPass(Interlocked.Increment(ref _passes));
                return false;
            }
        }
    }
}
