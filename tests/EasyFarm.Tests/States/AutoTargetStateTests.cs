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
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using EasyFarm.Classes;
using EasyFarm.States;
using EasyFarm.Tests.TestTypes;
using EasyFarm.Tests.TestTypes.Mocks;
using EasyFarm.ViewModels;
using FFXI.Memory;
using MemoryAPI.Chat;
using MemoryAPI.Windower;
using Xunit;

namespace EasyFarm.Tests.States
{
    [Collection("Session")]
    public class AutoTargetStateTests : AbstractTestBase
    {
        private const int SystemMode = 121;
        private const int SayMode = 1;
        private readonly CommandLog _commands = new CommandLog();
        private readonly AutoTargetState _sut;

        public AutoTargetStateTests()
        {
            _sut = new AutoTargetState(new StateMemory(new MockEliteAPIAdapter(MockEliteAPI) { Windower = _commands }))
            {
                Enabled = true
            };
        }

        [Theory]
        [InlineData("Auto-target: ON.", SystemMode, 1)]
        [InlineData("Auto-target: ON", SystemMode, 1)]
        [InlineData("Auto-target: OFF.", SystemMode, 0)]
        [InlineData("Auto-target: ON.", SayMode, 0)]
        [InlineData("Something else.", SystemMode, 0)]
        public void OnlyAnActiveAutoTargetIsReported(string text, int mode, int expected)
        {
            var before = CountWarnings();
            Assert.False(_sut.Check());

            Write(text, mode);

            // The bot only runs states that are enabled.
            for (var pass = 0; pass < 3; pass++)
                if (_sut.Enabled) Assert.False(_sut.Check());

            Assert.Equal(expected, CountWarnings() - before);
            Assert.Equal(new[] { "/autotarget" }, _commands.Sent);
        }

        [Theory]
        [InlineData("Auto-target: ON.", false)]
        [InlineData("Auto-target: OFF.", false)]
        [InlineData("Something else.", true)]
        public void TheAnswerEndsTheCheck(string text, bool isWaiting)
        {
            _sut.Check();
            Write(text, SystemMode);
            _sut.Check();

            Assert.Equal(isWaiting, _sut.Enabled);
        }

        [Fact]
        public void AnAnswerFromBeforeDoesNotCount()
        {
            Write("Auto-target: ON.", SystemMode);
            var before = CountWarnings();

            _sut.Check();
            _sut.Check();

            Assert.Equal(before, CountWarnings());
            Assert.True(_sut.Enabled);
        }

        [Fact]
        public void WithoutAnAnswerItAsksOnceMoreAndGivesUp()
        {
            _sut.AnswerTimeout = TimeSpan.Zero;

            for (var i = 0; i < 5 && _sut.Enabled; i++) _sut.Check();

            Assert.False(_sut.Enabled);
            Assert.Equal(2, _commands.Sent.Count);
        }

        [Fact]
        public void EveryStartAsksAgain()
        {
            var machine = new FiniteStateMachine(MockEliteAPI.AsMemoryApi(), new IState[] { _sut });

            for (var start = 1; start <= 2; start++)
            {
                machine.Start();
                Assert.True(SpinWait.SpinUntil(() => _commands.Sent.Count == start, 5000));
                Assert.True(machine.Stop());
            }
        }

        [Fact]
        public void TheBotIncludesTheCheck()
        {
            var machine = new FiniteStateMachine(MockEliteAPI.AsMemoryApi());
            var states = (IEnumerable)typeof(FiniteStateMachine)
                .GetField("_states", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(machine);

            Assert.Single(states.OfType<AutoTargetState>());
        }

        private void Write(string text, int mode)
        {
            MockEliteAPI.Chat.ChatEntries.Enqueue(new ChatEntry { Text = text, Mode = mode, Timestamp = DateTime.Now });
        }

        private static int CountWarnings()
        {
            return new LogViewModel().LoggedItems.ToList().Count(x => x.ToString().Contains("Auto-target is on in the game"));
        }

        private class CommandLog : IWindowerTools
        {
            public List<string> Sent { get; } = new List<string>();

            public void SendString(string stringToSend)
            {
                Sent.Add(stringToSend);
            }

            public void SendKeyPress(Keys key)
            {
            }
        }
    }
}
