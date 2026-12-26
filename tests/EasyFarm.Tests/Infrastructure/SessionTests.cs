using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Threading;
using EasyFarm.Classes;
using EasyFarm.Infrastructure;
using EasyFarm.Parsing;
using EasyFarm.States;
using EasyFarm.Tests.TestTypes.Mocks;
using EasyFarm.UserSettings;
using EasyFarm.ViewModels;
using FFXI.Memory;
using MemoryAPI.Chat;
using MemoryAPI.Resources;
using MemoryAPI;
using MemoryAPI.Navigation;
using Xunit;

namespace EasyFarm.Tests.Infrastructure
{
    /// <summary>
    /// Runs apart from the other tests, whose pause events would reach the session as well.
    /// </summary>
    [CollectionDefinition("Session", DisableParallelization = true)]
    public class SessionCollection
    {
    }

    [Collection("Session")]
    public class SessionTests
    {
        [Fact]
        public void ReplacementConnectsAfterTheOldSessionIsClosed()
        {
            var calls = new List<string>();

            try
            {
                // Both are attached before the old one is closed, as when reselecting a client.
                var first = new RecordingMemory("first", calls);
                var second = new RecordingMemory("second", calls);
                Assert.True(ViewModelBase.SetSession(first));
                Assert.True(ViewModelBase.SetSession(second));

                Assert.Equal(new[] { "first connects", "first closes", "second connects" }, calls);
            }
            finally
            {
                ViewModelBase.CloseSession();
                ViewModelBase.AbilityService = new AbilityService(null);
            }
        }

        [Fact]
        public void SessionIsNotReplacedWhileItsThreadIsRunning()
        {
            var calls = new List<string>();
            var state = new StuckState();

            try
            {
                var player = new CountingPlayer();
                var first = new RecordingMemory("first", calls) { Player = player };
                var second = new RecordingMemory("second", calls);
                Assert.True(ViewModelBase.SetSession(first));
                var machine = new FiniteStateMachine(first, new[] { state }) { StopTimeout = TimeSpan.FromMilliseconds(600) };
                var engine = new GameEngine(first, machine);
                Session.Engine = engine;
                Assert.True(engine.Start());
                Assert.True(state.Entered.Wait(5000));

                // The old engine stays, and with it the guard against a second run.
                Assert.False(ViewModelBase.SetSession(second));
                Assert.Same(first, ViewModelBase.FFACE);
                Assert.Same(engine, Session.Engine);
                Assert.False(Session.Engine.Start());
                Assert.Equal(new[] { "first connects" }, calls);

                // The session is still in use, so the followed player's path is still recorded.
                var readings = player.Readings;
                Assert.True(SpinWait.SpinUntil(() => player.Readings > readings + 2, 5000));

                state.Release();
                Assert.True(ViewModelBase.SetSession(second));
                readings = player.Readings;
                Thread.Sleep(300);
                Assert.Equal(readings, player.Readings);
                Assert.Same(second, ViewModelBase.FFACE);
                Assert.NotSame(engine, Session.Engine);
                Assert.Equal(new[] { "first connects", "first closes", "second connects" }, calls);
            }
            finally
            {
                state.Release();
                SpinWait.SpinUntil(ViewModelBase.CloseSession, 5000);
                ViewModelBase.AbilityService = new AbilityService(null);
            }
        }

        [Fact]
        public void TheGameIsWatchedFromTheStartOfASessionToItsEnd()
        {
            var player = new CountingPlayer();
            try
            {
                Assert.True(ViewModelBase.SetSession(new RecordingMemory("game", new List<string>()) { Player = player }));
                Assert.False(Session.Engine.IsWorking);
                Assert.True(SpinWait.SpinUntil(() => player.Readings > 2, 5000));

                Assert.True(ViewModelBase.CloseSession());
                var readings = player.Readings;
                Thread.Sleep(300);
                Assert.Equal(readings, player.Readings);
            }
            finally
            {
                ViewModelBase.CloseSession();
                ViewModelBase.AbilityService = new AbilityService(null);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AnotherCharacterDoesNotInheritSettings(bool isProfileUnreadable)
        {
            RunWithTwoCharacters((first, second) =>
            {
                if (isProfileUnreadable) File.WriteAllText(second.ProfileName, "no settings");

                Assert.True(ViewModelBase.SetSession(first));
                Config.Instance.GlobalCooldown = 1234;
                Config.Instance.IgnoredMobs.Add("Mandragora");
                Config.Instance.BattleLists["Pull"].Actions[0].Name = "Provoke";
                var battles = new BattlesViewModel { SelectedList = Config.Instance.BattleLists["Pull"] };

                Assert.True(ViewModelBase.SetSession(second));
                Assert.Equal(Constants.GlobalSpellCooldown, Config.Instance.GlobalCooldown);
                Assert.Empty(Config.Instance.IgnoredMobs);
                Assert.Equal(7, Config.Instance.BattleLists.Count);
                Assert.NotEqual("Provoke", Config.Instance.BattleLists["Pull"].Actions[0].Name);
                Assert.Null(battles.SelectedList);

                // The first character's settings come back with it.
                Assert.True(ViewModelBase.SetSession(first));
                Assert.Equal(1234, Config.Instance.GlobalCooldown);
                Assert.Equal("Provoke", Config.Instance.BattleLists["Pull"].Actions[0].Name);
            });
        }

        [Fact]
        public void SettingsMadeBeforeACharacterIsKnownAreKept()
        {
            RunWithTwoCharacters((first, _) =>
            {
                Assert.True(ViewModelBase.SetSession(new RecordingMemory("unknown", new List<string>())));
                Config.Instance.GlobalCooldown = 1234;

                Assert.True(ViewModelBase.SetSession(first));
                Assert.Equal(1234, Config.Instance.GlobalCooldown);
            });
        }

        [Fact]
        public void AssignedBattleListsAreUsed()
        {
            var previous = Config.Instance;

            try
            {
                Config.Instance = Config.CreateDefault();
                var sut = new BattlesViewModel();
                var lists = new BattleLists { new BattleList("Pull") };

                Assert.PropertyChanged(sut, nameof(sut.BattleLists), () => sut.BattleLists = lists);

                Assert.Same(lists, Config.Instance.BattleLists);
                Assert.Same(lists, sut.BattleLists);
            }
            finally
            {
                Config.Instance = previous;
            }
        }

        [Fact]
        public void EveryTabShowsLoadedSettings()
        {
            var tabs = new ViewModelBase[]
            {
                new BattlesViewModel(), new FollowViewModel(), new IgnoredViewModel(), new RestingViewModel(),
                new RoutesViewModel(), new SettingsViewModel(), new TargetsViewModel()
            };
            var refreshed = new HashSet<object>();
            foreach (var tab in tabs) tab.PropertyChanged += (sender, _) => refreshed.Add(sender);

            AppServices.SendConfigLoaded();

            Assert.All(tabs, tab => Assert.Contains(tab, refreshed));
        }

        private static void RunWithTwoCharacters(Action<RecordingMemory, RecordingMemory> test)
        {
            var previous = Config.Instance;
            var first = CreateCharacter();
            var second = CreateCharacter();

            try
            {
                Config.Instance = Config.CreateDefault();
                test(first, second);
            }
            finally
            {
                ViewModelBase.CloseSession();
                ViewModelBase.AbilityService = new AbilityService(null);
                Config.Instance = previous;
                foreach (var memory in new[] { first, second })
                {
                    File.Delete(memory.ProfileName);
                    File.Delete(memory.ProfileName + ".bad");
                }
            }
        }

        private static RecordingMemory CreateCharacter()
        {
            return new RecordingMemory("game", new List<string>())
            {
                Player = new MockPlayerTools { Name = "Test" + Guid.NewGuid().ToString("N") }
            };
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)] // As when another character is selected.
        public void PausedIsOnlyShownOnceTheBotHasStopped(bool isClosing)
        {
            var state = new StuckState();

            RunWithMasterViewModel(state, master =>
            {
                Assert.True(state.Entered.Wait(5000));

                if (isClosing) Assert.False(ViewModelBase.CloseSession());
                else master.Start();

                Assert.Equal("P_ause", master.StartPauseHeader);
                Assert.StartsWith("Still stopping", master.StatusBarText);

                // Pressing the button again must not start the bot.
                master.Start();
                Assert.False(master.IsWorking);
                Assert.Equal("P_ause", master.StartPauseHeader);

                state.Release();
                Assert.True(SpinWait.SpinUntil(() => master.StartPauseHeader == "St_art", 5000));
                Assert.Equal("Program paused.", master.StatusBarText);

                master.Start();
                Assert.True(master.IsWorking);
                Assert.Equal("P_ause", master.StartPauseHeader);
            });
        }

        [Fact]
        public void PausedIsShownWhenTheBotStopsItself()
        {
            // As when the character dies.
            var state = new PausingState();

            RunWithMasterViewModel(state, master =>
            {
                state.CanPause.Set();

                Assert.True(SpinWait.SpinUntil(() => master.StartPauseHeader == "St_art", 5000));
                Assert.Equal("Program paused.", master.StatusBarText);
                Assert.False(master.IsWorking);
            });
        }

        [Fact]
        public void ChatConnectionIsShown()
        {
            var master = new MasterViewModel(null);
            Assert.Empty(master.ChatStatusText);

            AppServices.SendChatStatus(ChatStatus.NotConnected);
            Assert.Equal("Chat: not connected", master.ChatStatusText);

            AppServices.SendChatStatus(ChatStatus.Connected);
            Assert.Equal("Chat: connected", master.ChatStatusText);

            AppServices.SendChatStatus(ChatStatus.None);
            Assert.Empty(master.ChatStatusText);
        }

        private static void RunWithMasterViewModel(IState state, Action<MasterViewModel> test)
        {
            var master = new MasterViewModel(null);

            try
            {
                var memory = new RecordingMemory("game", new List<string>());
                Assert.True(ViewModelBase.SetSession(memory));
                var machine = new FiniteStateMachine(memory, new[] { state }) { StopTimeout = TimeSpan.FromMilliseconds(600) };
                Session.Engine = new GameEngine(memory, machine);
                master.Start();
                Assert.Equal("P_ause", master.StartPauseHeader);
                test(master);
            }
            finally
            {
                (state as StuckState)?.Release();
                SpinWait.SpinUntil(ViewModelBase.CloseSession, 5000);
                AppServices.EventAggregator.UnregisterAll(master);
                ViewModelBase.AbilityService = new AbilityService(null);
            }
        }

        [Fact]
        public void TheWindowStaysOpenUntilTheSessionIsClosed()
        {
            CloseWindowWhileStuck((memory, state, isClosed) =>
            {
                Assert.False(isClosed());
                Assert.False(memory.IsDisposed);
                Assert.False(File.Exists(memory.ProfileName));

                state.Release();
                Assert.True(PumpUntil(isClosed));
                Assert.True(memory.IsDisposed);
                Assert.True(File.Exists(memory.ProfileName));
                Assert.Null(ViewModelBase.FFACE);
            });
        }

        [Fact]
        public void TheKeysAreReleasedAndSettingsSavedWhenTheSessionCannotBeClosed()
        {
            CloseWindowWhileStuck((memory, state, isClosed) =>
            {
                Assert.True(PumpUntil(isClosed));
                Assert.False(File.Exists(memory.ProfileName));

                memory.Navigator = new MockNavigatorTools { IsRunning = true };
                SessionCloser.CloseNow();

                Assert.False(((MockNavigatorTools)memory.Navigator).IsRunning);
                Assert.True(File.Exists(memory.ProfileName));
                Assert.False(memory.IsDisposed);
            });
        }

        private static void CloseWindowWhileStuck(Action<RecordingMemory, StuckState, Func<bool>> test)
        {
            ExceptionDispatchInfo failure = null;
            var thread = new Thread(() =>
            {
                var state = new StuckState();
                var memory = new RecordingMemory("game", new List<string>());
                memory.Player = new MockPlayerTools { Name = "Test" + Guid.NewGuid().ToString("N") };
                try
                {
                    Assert.True(ViewModelBase.SetSession(memory));
                    var machine = new FiniteStateMachine(memory, new[] { state }) { StopTimeout = TimeSpan.FromMilliseconds(600) };
                    Session.Engine = new GameEngine(memory, machine);
                    Assert.True(Session.Engine.Start());
                    Assert.True(state.Entered.Wait(5000));

                    var window = new Window();
                    var isClosed = false;
                    window.Closed += (_, _) => isClosed = true;
                    _ = new SessionCloser(window) { RetryInterval = TimeSpan.FromMilliseconds(50) };
                    window.Close();
                    test(memory, state, () => isClosed);
                }
                catch (Exception ex)
                {
                    failure = ExceptionDispatchInfo.Capture(ex);
                }
                finally
                {
                    state.Release();
                    SpinWait.SpinUntil(ViewModelBase.CloseSession, 5000);
                    ViewModelBase.AbilityService = new AbilityService(null);
                    File.Delete(memory.ProfileName);
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();

            Assert.True(thread.Join(30000), "The UI thread is deadlocked.");
            failure?.Throw();
        }

        private static bool PumpUntil(Func<bool> condition)
        {
            return SpinWait.SpinUntil(() =>
            {
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                return condition();
            }, 10000);
        }

        private class Session : ViewModelBase
        {
            public static GameEngine Engine
            {
                get { return GameEngine; }
                set
                {
                    // Otherwise the replaced one would go on recording.
                    GameEngine?.Close();
                    GameEngine = value;
                }
            }
        }

        private class CountingPlayer : MockPlayerTools, IPlayerTools
        {
            private int _readings;

            public int Readings => Volatile.Read(ref _readings);

            Position IPlayerTools.Position
            {
                get
                {
                    Interlocked.Increment(ref _readings);
                    return new Position();
                }
            }
        }

        /// <summary>Ignores interrupts until it is released.</summary>
        private class StuckState : BaseState
        {
            private volatile bool _isReleased;

            public StuckState()
            {
                Enabled = true;
            }

            public ManualResetEventSlim Entered { get; } = new ManualResetEventSlim();

            public void Release()
            {
                _isReleased = true;
            }

            public override bool Check()
            {
                Entered.Set();
                while (!_isReleased) Thread.SpinWait(1000);
                return false;
            }
        }

        private class PausingState : BaseState
        {
            public PausingState()
            {
                Enabled = true;
            }

            public ManualResetEventSlim CanPause { get; } = new ManualResetEventSlim();

            public override bool Check()
            {
                CanPause.Wait();
                AppServices.SendPauseEvent();
                return false;
            }
        }

        private class RecordingMemory : MockEliteAPIAdapter, IDisposable
        {
            private readonly string _name;
            private readonly List<string> _calls;

            public RecordingMemory(string name, List<string> calls) : base(MockEliteAPI.Create())
            {
                // Without a character name no profile is read or written.
                Player = new MockPlayerTools { Name = null };
                Resource = new EmptyResources();
                _name = name;
                _calls = calls;
            }

            public override void Connect()
            {
                _calls.Add(_name + " connects");
            }

            public string ProfileName => Player.Name + ".eup";

            public bool IsDisposed { get; private set; }

            public void Dispose()
            {
                IsDisposed = true;
                _calls.Add(_name + " closes");
            }
        }

        private class EmptyResources : IResourcesTools
        {
            public EliteAPI.ISpell GetSpell(int index) => null;

            public EliteAPI.IAbility GetAbility(int index) => null;

            public EliteAPI.IItem GetItem(int index) => null;
        }
    }
}
