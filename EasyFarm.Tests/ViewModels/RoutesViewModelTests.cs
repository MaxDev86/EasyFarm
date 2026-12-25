using System;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows.Threading;
using EasyFarm.Classes;
using EasyFarm.States;
using EasyFarm.Tests.TestTypes.Mocks;
using EasyFarm.UserSettings;
using EasyFarm.ViewModels;
using MemoryAPI;
using MemoryAPI.Navigation;
using Xunit;

namespace EasyFarm.Tests.ViewModels
{
    [Collection("Session")]
    public class RoutesViewModelTests
    {
        [Fact]
        public void RecordedPositionsAreAddedToTheRoute()
        {
            RunOnUiThread(() =>
            {
                var sut = new TestRoutes();
                var player = new WalkingPlayer();
                sut.Attach(new DisposableMemory(player));
                sut.RecordCommand.Execute(null);

                player.WaitForReads(3);
                Pump();

                Assert.NotEmpty(sut.Route);
            });
        }

        [Fact]
        public void PositionsWaitingForTheUiThreadAreNotAddedToTheNextRoute()
        {
            RunOnUiThread(() =>
            {
                var sut = new TestRoutes();
                var player = new WalkingPlayer();
                sut.Attach(new DisposableMemory(player));
                sut.RecordCommand.Execute(null);

                // The UI thread is busy here, so the first positions are still waiting for it.
                player.WaitForReads(3);
                TestRoutes.CloseSession();
                sut.Attach(new DisposableMemory(new WalkingPlayer()));
                sut.RecordCommand.Execute(null);
                TestRoutes.Recorder.Interval = 60000;
                Pump();

                Assert.Empty(sut.Route);
            });
        }

        [Fact]
        public void TheGameIsNotDetachedWhileAPositionIsBeingRead()
        {
            RunOnUiThread(() =>
            {
                var sut = new TestRoutes();
                var player = new WalkingPlayer();
                var memory = new DisposableMemory(player);
                sut.Attach(memory);
                player.Continue.Reset();
                sut.RecordCommand.Execute(null);
                player.WaitForReads(1);

                TestRoutes.Recorder.StopTimeout = TimeSpan.FromMilliseconds(100);
                var isClosed = TestRoutes.CloseSession();
                var wasDisposed = memory.IsDisposed;
                player.Continue.Set();

                Assert.False(isClosed);
                Assert.False(wasDisposed);
                Assert.Equal("Record", sut.RecordHeader);
                Assert.True(SpinWait.SpinUntil(TestRoutes.CloseSession, 5000));
                Assert.True(memory.IsDisposed);
            });
        }

        [Theory]
        [InlineData("clear")]
        [InlineData("load route")]
        [InlineData("load settings")]
        public void AReadFromBeforeTheRouteWasReplacedIsDroppedAfterRecordingAgain(string how)
        {
            RunOnUiThread(() =>
            {
                var sut = new TestRoutes();
                var player = new WalkingPlayer();
                sut.Attach(new DisposableMemory(player));
                TestRoutes.Recorder.StopTimeout = TimeSpan.FromMilliseconds(100);
                player.Continue.Reset();
                sut.RecordCommand.Execute(null);
                player.WaitForReads(1);

                // The first read outlasts the stop and ends during the second recording.
                ReplaceRoute(sut, how);
                sut.RecordCommand.Execute(null);
                Assert.True(TestRoutes.Recorder.IsRecording);
                player.Continue.Set();

                Assert.True(SpinWait.SpinUntil(() =>
                {
                    Pump();
                    return sut.Route.Count >= 2;
                }, 5000));
                Assert.DoesNotContain(sut.Route, x => x.X == 1);
            });
        }

        [Fact]
        public void PositionsWaitingForTheUiThreadAreNotAddedAfterClearingAndRecordingAgain()
        {
            RunOnUiThread(() =>
            {
                var sut = new TestRoutes();
                var player = new WalkingPlayer();
                sut.Attach(new DisposableMemory(player));
                sut.RecordCommand.Execute(null);
                player.WaitForReads(3);

                sut.ClearCommand.Execute(null);
                TestRoutes.Recorder.Interval = 60000;
                sut.RecordCommand.Execute(null);
                Pump();

                Assert.True(TestRoutes.Recorder.IsRecording);
                Assert.Empty(sut.Route);
            });
        }

        [Theory]
        [InlineData("clear")]
        [InlineData("load route")]
        [InlineData("load settings")]
        public void RecordingEndsWhenTheRouteIsReplaced(string how)
        {
            RunOnUiThread(() =>
            {
                var sut = new TestRoutes();
                var player = new WalkingPlayer();
                sut.Attach(new DisposableMemory(player));
                sut.RecordCommand.Execute(null);
                player.WaitForReads(3);

                ReplaceRoute(sut, how);

                // Neither the positions still waiting nor any later ones may reach the route.
                Thread.Sleep(100);
                Pump();

                Assert.Empty(sut.Route);
                Assert.False(TestRoutes.Recorder.IsRecording);
                Assert.Equal("Record", sut.RecordHeader);

                // Recording again adds each position once.
                sut.RecordCommand.Execute(null);
                Assert.True(SpinWait.SpinUntil(() =>
                {
                    Pump();
                    return sut.Route.Count >= 3;
                }, 5000));
                Assert.Equal(sut.Route.Count, sut.Route.Select(x => x.X).Distinct().Count());
            });
        }

        private static void ReplaceRoute(TestRoutes sut, string how)
        {
            switch (how)
            {
                case "clear":
                    sut.ClearCommand.Execute(null);
                    break;
                case "load route":
                    sut.LoadRoute(new Route());
                    break;
                default:
                    Config.Instance.Route = new Route();
                    AppServices.SendConfigLoaded();
                    break;
            }
        }

        private static void Pump()
        {
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        }

        private static void RunOnUiThread(Action test)
        {
            ExceptionDispatchInfo failure = null;
            var thread = new Thread(() =>
            {
                var zone = Config.Instance.Route.Zone;
                try
                {
                    Config.Instance.Route.Waypoints.Clear();
                    test();
                }
                catch (Exception ex)
                {
                    failure = ExceptionDispatchInfo.Capture(ex);
                }
                finally
                {
                    TestRoutes.CloseSession();
                    Config.Instance.Route.Waypoints.Clear();
                    Config.Instance.Route.Zone = zone;
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();

            Assert.True(thread.Join(30000), "The UI thread is deadlocked.");
            failure?.Throw();
        }

        private class TestRoutes : RoutesViewModel
        {
            public TestRoutes()
            {
                var dispatcher = Dispatcher.CurrentDispatcher;
                DispatcherFactory = () => dispatcher;
            }

            public static PathRecorder Recorder => PathRecorder;

            public void LoadRoute(Route route) => UseRoute(route);

            public void Attach(IMemoryAPI memory)
            {
                FFACE = memory;
                PathRecorder = new PathRecorder(memory) { Interval = 10 };
            }
        }

        private class DisposableMemory : MockEliteAPIAdapter, IDisposable
        {
            public DisposableMemory(IPlayerTools player) : base(MockEliteAPI.Create())
            {
                Player = player;
            }

            public bool IsDisposed { get; private set; }

            public void Dispose()
            {
                IsDisposed = true;
            }
        }

        private class WalkingPlayer : MockPlayerTools, IPlayerTools
        {
            private int _reads;

            public ManualResetEventSlim Continue { get; } = new ManualResetEventSlim(true);

            Position IPlayerTools.Position
            {
                get
                {
                    var read = Interlocked.Increment(ref _reads);
                    Continue.Wait();
                    return new Position { X = read };
                }
            }

            public void WaitForReads(int count)
            {
                Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref _reads) >= count, 5000));
            }
        }
    }
}
