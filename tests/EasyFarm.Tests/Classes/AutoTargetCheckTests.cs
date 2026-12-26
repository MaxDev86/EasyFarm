// ///////////////////////////////////////////////////////////////////
// This file is a part of EasyFarm for Final Fantasy XI
// Copyright (C) 2013-2017 Mykezero
// 
// EasyFarm is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
// 
// EasyFarm is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.
// 
// You should have received a copy of the GNU General Public License
// If not, see <http://www.gnu.org/licenses/>.
// ///////////////////////////////////////////////////////////////////
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using EasyFarm.Classes;
using EasyFarm.Infrastructure;
using EasyFarm.Parsing;
using EasyFarm.States;
using EasyFarm.Tests.TestTypes.Mocks;
using EasyFarm.UserSettings;
using EasyFarm.ViewModels;
using FFXI.Memory;
using MemoryAPI;
using MemoryAPI.Chat;
using MemoryAPI.Resources;
using MemoryAPI.Windower;
using Xunit;

namespace EasyFarm.Tests.Classes
{
    [Collection("Session")]
    public class AutoTargetCheckTests : IDisposable
    {
        private const string Ask = "/autotarget";
        private const string Off = "/autotarget off";
        private const int SystemMode = 121;
        private const int SayMode = 1;

        /// <summary>Long enough for a check that should not run to show itself.</summary>
        private const int QuietMilliseconds = 200;

        private readonly Game _game = new Game();
        private readonly MockEliteAPIAdapter _memory;
        private readonly AutoTargetCheck _sut;
        private readonly int _warningsBefore = CountWarnings();

        public AutoTargetCheckTests()
        {
            Config.Instance = Config.CreateDefault();
            _memory = new MockEliteAPIAdapter(_game.Mock)
            {
                Windower = _game,
                Resource = new EmptyResources(),

                // Without a character name no profile is read or written.
                Player = new MockPlayerTools { Name = null }
            };
            _sut = new AutoTargetCheck(_memory)
            {
                AnswerTimeout = TimeSpan.FromMilliseconds(200),
                SettleTime = TimeSpan.FromMilliseconds(200),
                RetryInterval = TimeSpan.FromMilliseconds(20)
            };
        }

        public void Dispose()
        {
            _sut.Dispose();
            Config.Instance = Config.CreateDefault();
        }

        [Theory]
        [InlineData("Auto-target: ON.", SystemMode, 1)]
        [InlineData("Auto-target: ON", SystemMode, 1)]
        [InlineData("Auto-target: OFF.", SystemMode, 0)]
        [InlineData("Auto-target: ON.", SayMode, 0)]
        [InlineData("Something else.", SystemMode, 0)]
        [InlineData(null, SystemMode, 0)]
        public void SelectingACharacterWarnsOnlyWhenItIsOn(string answer, int mode, int warnings)
        {
            _game.Answer = _ => answer;
            _game.Mode = mode;

            Connect();

            AssertSent(Ask);
            Assert.Equal(warnings, Warnings);
        }

        [Fact]
        public void AnAnswerFromBeforeDoesNotCount()
        {
            _game.Write("Auto-target: ON.");
            _game.Answer = _ => null;

            Connect();

            AssertSent(Ask);
            Assert.Equal(0, Warnings);
        }

        [Fact]
        public void ItIsTurnedOffWhenTheUserWantsThat()
        {
            Config.Instance.TurnOffAutoTarget = true;

            Connect();

            AssertSent(Off, Ask);
            Assert.False(_game.IsOn);
            Assert.Equal(0, Warnings);
        }

        [Fact]
        public void ItIsTurnedOffWithoutWaitingForAnAnswer()
        {
            // As with a client in another language.
            Config.Instance.TurnOffAutoTarget = true;
            _sut.AnswerTimeout = TimeSpan.FromSeconds(10);
            _game.Answer = _ => null;

            Connect();

            AssertSent(Off, Ask);
            Assert.False(_game.IsOn);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TurningItOffDoesNotWaitForTheAnswerToAnEarlierQuestion(bool isOptionChecked)
        {
            _sut.AnswerTimeout = TimeSpan.FromSeconds(10);
            _game.Answer = _ => null;
            Connect();
            AssertSent(Ask);

            Config.Instance.TurnOffAutoTarget = isOptionChecked;
            if (isOptionChecked) _sut.Request();
            else _sut.TurnOff();

            AssertSent(Ask, Off);
            Assert.False(_game.IsOn);
        }

        [Theory]
        [InlineData("Auto-target: ON.", "Auto-target: OFF.")]
        [InlineData("Auto-target: OFF.", "Auto-target: ON.")]
        public void AnAnswerToAnEarlierQuestionDoesNotWarnAfterItWasTurnedOff(string first, string second)
        {
            _game.Answer = _ =>
            {
                _game.Write(first);
                return second;
            };
            _sut.OnChatStatusChanged(ChatStatus.Connected);
            _sut.TurnOff();

            _sut.Begin();

            AssertSent(Off);
            Assert.Equal(0, Warnings);
        }

        [Fact]
        public void TheGameIsNotAskedRightAfterItWasTurnedOff()
        {
            _game.IsSlowToChange = true;
            _sut.OnChatStatusChanged(ChatStatus.Connected);
            _sut.TurnOff();
            _sut.Begin();
            SpinWait.SpinUntil(() => _game.Sent.Count == 1, 5000);

            // As when Start is clicked next.
            _sut.Request();

            AssertSent(Off, Ask);
            Assert.Equal(0, Warnings);
        }

        [Fact]
        public void TheUserIsWarnedWhenItStaysOn()
        {
            Config.Instance.TurnOffAutoTarget = true;
            _game.Answer = _ => "Auto-target: ON.";

            Connect();

            AssertSent(Off, Ask, Off);
            Assert.Equal(1, Warnings);
        }

        [Theory]
        [InlineData(ChatStatus.NotConnected)]
        [InlineData(ChatStatus.Outdated)]
        public void ItIsTurnedOffOnceWithoutWaitingForTheChat(ChatStatus status)
        {
            Config.Instance.TurnOffAutoTarget = true;
            _sut.Begin();
            _sut.OnChatStatusChanged(ChatStatus.Connecting);
            AssertSent(Off);

            _sut.OnChatStatusChanged(status);
            AssertSent(Off);

            // The chat was only late.
            _sut.OnChatStatusChanged(ChatStatus.Connected);
            AssertSent(Off, Ask);
        }

        [Fact]
        public void ItIsTurnedOffAgainWhenTheGameWasNotReady()
        {
            Config.Instance.TurnOffAutoTarget = true;
            _sut.Begin();
            AssertSent(Off);
            _game.IsOn = true;

            _sut.OnChatStatusChanged(ChatStatus.Connected);

            AssertSent(Off, Ask, Off);
            Assert.False(_game.IsOn);
            Assert.Equal(0, Warnings);
        }

        [Fact]
        public void ARequestDuringAFailingAttemptWithoutTheChatIsNotLost()
        {
            Config.Instance.TurnOffAutoTarget = true;
            _game.Refusals = 5; // As many as one run accepts.
            _sut.OnChatStatusChanged(ChatStatus.NotConnected);
            _sut.Begin();

            _sut.TurnOff();

            AssertSent(Off);
            Assert.False(_game.IsOn);
        }

        [Fact]
        public void WithoutTheChatNothingIsSentUnlessTheUserWantsItOff()
        {
            _sut.Begin();
            _sut.OnChatStatusChanged(ChatStatus.NotConnected);

            AssertSent();
        }

        [Fact]
        public void TheFirstCheckWaitsForTheSettings()
        {
            _sut.OnChatStatusChanged(ChatStatus.Connected);
            AssertSent();

            // As when they are loaded.
            Config.Instance.TurnOffAutoTarget = true;
            _sut.Begin();
            AssertSent(Off);
        }

        [Fact]
        public void ALostConnectionDoesNotWarnAgain()
        {
            Connect();
            AssertSent(Ask);

            _sut.OnChatStatusChanged(ChatStatus.Reconnecting);
            _sut.OnChatStatusChanged(ChatStatus.Connected);

            AssertSent(Ask);
            Assert.Equal(1, Warnings);
        }

        [Fact]
        public void ARequestWhileReconnectingIsNotLost()
        {
            Connect();
            AssertSent(Ask);
            _sut.OnChatStatusChanged(ChatStatus.Reconnecting);

            _sut.Request();
            AssertSent(Ask);

            _sut.OnChatStatusChanged(ChatStatus.Connected);
            AssertSent(Ask, Ask);
        }

        [Fact]
        public void NothingIsSentToACharacterThatIsNoLongerSelected()
        {
            _sut.AnswerTimeout = TimeSpan.FromSeconds(10);
            _game.Answer = _ => null;
            Connect();
            AssertSent(Ask);

            _sut.Dispose();
            _game.Write("Auto-target: ON.");
            _sut.Request();

            AssertSent(Ask);
            Assert.Equal(0, Warnings);
        }

        [Fact]
        public void ACheckIsTriedAgainWhenTheGameIsBusy()
        {
            _game.Refusals = 2;

            Connect();

            AssertSent(Ask);
            Assert.Equal(1, Warnings);
        }

        [Theory]
        [InlineData(ChatStatus.Connected)]
        [InlineData(ChatStatus.NotConnected)]
        [InlineData(ChatStatus.Connecting)]
        [InlineData(ChatStatus.Reconnecting)]
        public void ARequestToTurnItOffIsNotLostWhenTheGameIsBusy(ChatStatus status)
        {
            _game.Refusals = 2;
            _sut.OnChatStatusChanged(status);
            _sut.TurnOff();

            _sut.Begin();

            AssertSent(Off);
            Assert.False(_game.IsOn);
        }

        [Fact]
        public void AGameThatTakesNoCommandsDoesNotStopLaterChecks()
        {
            _game.Refusals = int.MaxValue;
            Connect();
            AssertSent();

            _game.Refusals = 0;
            _sut.Request();

            AssertSent(Ask);
            Assert.Equal(1, Warnings);
        }

        [Theory]
        [InlineData(ChatStatus.Connected)]
        [InlineData(ChatStatus.NotConnected)]
        public void TheWarningIsShownUntilItIsTurnedOffOrDismissed(ChatStatus statusLater)
        {
            RunWithProgram(master =>
            {
                Assert.Empty(master.WarningText);
                AppServices.SendChatStatus(ChatStatus.Connected);
                AssertSent(Ask);
                Assert.Equal(AutoTargetCheck.Warning, master.WarningText);

                master.DismissWarningCommand.Execute(null);
                Assert.Empty(master.WarningText);

                master.Start();
                AssertSent(Ask, Ask);
                Assert.Equal(AutoTargetCheck.Warning, master.WarningText);

                AppServices.SendChatStatus(statusLater);
                master.TurnOffAutoTargetCommand.Execute(null);
                AssertSent(Ask, Ask, Off);
                Assert.Empty(master.WarningText);
                Assert.False(Config.Instance.TurnOffAutoTarget);
            });
        }

        [Fact]
        public void TheWarningEndsWithTheSession()
        {
            RunWithProgram(master =>
            {
                AppServices.SendChatStatus(ChatStatus.Connected);
                AssertSent(Ask);
                Assert.NotEmpty(master.WarningText);

                Assert.True(ViewModelBase.CloseSession());
                Assert.Empty(master.WarningText);
            });
        }

        [Fact]
        public void TheProgramChecksOnSelectionOnStartAndWhenTheOptionIsChecked()
        {
            RunWithProgram(master =>
            {
                AppServices.SendChatStatus(ChatStatus.Connecting);
                AssertSent();

                AppServices.SendChatStatus(ChatStatus.Connected);
                AssertSent(Ask);
                Assert.Equal(1, Warnings);
                Assert.StartsWith("Auto-target is on", master.StatusBarText);

                master.Start();
                AssertSent(Ask, Ask);
                Assert.Equal(2, Warnings);

                new SettingsViewModel().TurnOffAutoTarget = true;
                AssertSent(Ask, Ask, Off);
                Assert.False(_game.IsOn);

                Assert.True(ViewModelBase.CloseSession());
                AppServices.SendChatStatus(ChatStatus.Connected);
                AssertSent(Ask, Ask, Off);
            });
        }

        private void RunWithProgram(Action<MasterViewModel> test)
        {
            var master = new MasterViewModel(null);

            try
            {
                Assert.True(ViewModelBase.SetSession(_memory));
                Session.Engine = new GameEngine(_memory, new FiniteStateMachine(_memory, new IState[0]));
                test(master);
            }
            finally
            {
                SpinWait.SpinUntil(ViewModelBase.CloseSession, 5000);
                AppServices.EventAggregator.UnregisterAll(master);
                ViewModelBase.AbilityService = new AbilityService(null);
            }
        }

        private int Warnings => CountWarnings() - _warningsBefore;

        private void Connect()
        {
            _sut.Begin();
            _sut.OnChatStatusChanged(ChatStatus.Connecting);
            _sut.OnChatStatusChanged(ChatStatus.Connected);
        }

        /// <summary>Waits for the commands, and then whether more follow.</summary>
        private void AssertSent(params string[] expected)
        {
            SpinWait.SpinUntil(() => _game.Sent.Count >= expected.Length, 5000);
            Thread.Sleep(QuietMilliseconds + (int)Math.Min(_sut.AnswerTimeout.TotalMilliseconds, 500));
            Assert.Equal(expected, _game.Sent);
        }

        private static int CountWarnings()
        {
            return new LogViewModel().LoggedItems.ToList().Count(x => x.ToString().Contains("Auto-target is on in the game"));
        }

        private class Session : ViewModelBase
        {
            public static GameEngine Engine
            {
                set
                {
                    // Otherwise the replaced one would go on recording.
                    GameEngine?.Close();
                    GameEngine = value;
                }
            }
        }

        private class EmptyResources : IResourcesTools
        {
            public EliteAPI.ISpell GetSpell(int index) => null;

            public EliteAPI.IAbility GetAbility(int index) => null;

            public EliteAPI.IItem GetItem(int index) => null;
        }

        private class Game : IWindowerTools
        {
            public Game()
            {
                Answer = isOn => isOn ? "Auto-target: ON." : "Auto-target: OFF.";
            }

            public MockEliteAPI Mock { get; } = new MockEliteAPI();

            public ConcurrentQueue<string> Sent { get; } = new ConcurrentQueue<string>();

            public bool IsOn { get; set; } = true;

            /// <summary>Whether it answers for a moment that it is on after it was turned off, as the real game does.</summary>
            public bool IsSlowToChange { get; set; }

            private Stopwatch _sinceOff;

            /// <summary>How many of the next commands are not taken.</summary>
            public int Refusals { get; set; }

            public int Mode { get; set; } = SystemMode;

            public Func<bool, string> Answer { get; set; }

            public void Write(string text)
            {
                Mock.Chat.ChatEntries.Enqueue(new ChatEntry { Text = text, Mode = Mode, Timestamp = DateTime.Now });
            }

            public void SendString(string stringToSend)
            {
                if (Refusals > 0)
                {
                    Refusals--;
                    throw new GameStateUnavailableException("Test");
                }

                Sent.Enqueue(stringToSend);
                if (stringToSend == Off)
                {
                    IsOn = false;
                    _sinceOff = Stopwatch.StartNew();
                }

                if (stringToSend != Off && stringToSend != Ask) return;
                var isChanging = IsSlowToChange && stringToSend == Ask && _sinceOff?.ElapsedMilliseconds < 100;
                var answer = Answer(IsOn || isChanging);
                if (answer != null) Write(answer);
            }

            public void SendKeyPress(Keys key)
            {
            }
        }
    }
}
