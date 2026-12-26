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
using System.Collections.Generic;
using EasyFarm.Classes;
using EasyFarm.Parsing;
using EasyFarm.States;
using EasyFarm.Tests.TestTypes;
using EasyFarm.Tests.TestTypes.Mocks;
using EasyFarm.UserSettings;
using MemoryAPI;
using MemoryAPI.Windower;
using Xunit;
using Keys = FFXI.Memory.Keys;

namespace EasyFarm.Tests.States
{
    public class EndStateTests : AbstractTestBase
    {
        /// <summary>The number of the target in these tests.</summary>
        private const int Monster = 200;
        private const int OtherMonster = 5;
        private readonly CommandLog _commands = new CommandLog();
        private readonly MockUnitFilters _filters = new MockUnitFilters { Result = false };
        private readonly MockUnit _target = (MockUnit)FindUnit();
        private readonly StateMemory _memory;
        private readonly EndState _sut;

        public EndStateTests()
        {
            var action = FindAbility();
            action.AbilityType = AbilityType.Jobability;
            action.Name = "Berserk";
            action.Command = "/jobability Berserk <me>";
            MockConfig.BattleLists["End"].Actions.Clear();
            MockConfig.BattleLists["End"].Actions.Add(action);
            _target.Status = Status.Standing;
            _target.IsDead = false;
            MockEliteAPI.Player.Status = Status.Standing;
            _memory = new StateMemory(new MockEliteAPIAdapter(MockEliteAPI) { Windower = _commands })
            {
                Config = MockConfig,
                UnitFilters = _filters
            };
            _sut = new EndState(_memory);
        }

        [Fact]
        public void NothingIsUsedWhileNoMonsterWasFoundYet()
        {
            RunTwice();

            Assert.Empty(_commands.Sent);
        }

        [Theory]
        [InlineData(true, Status.Standing, Status.Standing, OtherMonster, 1)] // Claimed by the party.
        [InlineData(false, Status.Standing, Status.Fighting, Monster, 1)] // Engaged, but not claimed yet.
        [InlineData(false, Status.Fighting, Status.Standing, Monster, 0)] // Fighting another player.
        [InlineData(false, Status.Fighting, Status.Fighting, OtherMonster, 0)] // Engaged with another monster.
        public void ActionsAreUsedOnceAfterAFightOfThePlayerOrTheParty(
            bool isClaimed, Status monster, Status player, int selected, int uses)
        {
            ChooseTarget();
            _target.PartyClaim = isClaimed;
            _target.Status = monster;
            MockEliteAPI.Player.Status = player;
            MockEliteAPI.Target.SetNPCTarget(selected);
            Fight();
            MockEliteAPI.Player.Status = Status.Standing;

            RunTwice();

            Assert.Equal(uses, _commands.Sent.Count);
        }

        [Theory]
        [InlineData("/jobability Provoke <t>", 1, 1)]
        [InlineData("/jobability Provoke <t>", 0, 0)]
        [InlineData("/jobability Berserk <me>", 1, 0)]
        public void AfterAnUnnoticedFightActionsAreUsedOnlyWhenTheMonsterWasAttacked(string command, int usages, int uses)
        {
            var pull = FindAbility();
            pull.Command = command;
            MockConfig.BattleLists["Pull"].Actions.Add(pull);
            ChooseTarget();
            pull.Usages = usages;
            _target.IsDead = true;

            RunTwice();

            Assert.Equal(uses, _commands.Sent.Count);
        }

        [Fact]
        public void NothingIsUsedWhenTheMonsterWasNotFought()
        {
            ChooseTarget();
            Fight();

            RunTwice();

            Assert.Empty(_commands.Sent);
            Assert.False(_memory.IsEndPending);
        }

        [Theory]
        [InlineData(false, 0)]
        [InlineData(true, 1)]
        public void AfterAPauseActionsAreOnlyUsedWhenTheFightGoesOn(bool isMonsterLeft, int uses)
        {
            ChooseTarget();
            _target.PartyClaim = true;
            Fight();

            _filters.Result = isMonsterLeft;
            new StartEngineState(_memory).Check();
            _filters.Result = false;
            _target.IsDead = true;
            RunTwice();

            Assert.Equal(uses, _commands.Sent.Count);
        }

        /// <summary>As the state that looks for monsters does.</summary>
        private void ChooseTarget()
        {
            _memory.Target = _target;
            _memory.IsEndPending = true;
        }

        private void Fight()
        {
            _filters.Result = true;
            new SetFightingState(_memory).Check();
            _filters.Result = false;
        }

        private void RunTwice()
        {
            for (var pass = 0; pass < 2; pass++)
            {
                Assert.True(_sut.Check());
                _sut.Run();
            }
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
