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
using System.Linq;
using EasyFarm.Classes;
using EasyFarm.Parsing;
using EasyFarm.States;
using EasyFarm.Tests.TestTypes;
using EasyFarm.Tests.TestTypes.Mocks;
using Keys = FFXI.Memory.Keys;
using MemoryAPI;
using MemoryAPI.Navigation;
using MemoryAPI.Windower;
using Xunit;

namespace EasyFarm.Tests.States
{
    public class StartStateTests : AbstractTestBase
    {
        private const int OtherMonster = 5;
        private readonly GameLog _game = new GameLog();
        private readonly MockUnit _target = (MockUnit)FindUnit();
        private readonly StateMemory _memory;

        public StartStateTests()
        {
            MockConfig.BattleLists["Start"].Actions.Clear();
            for (byte i = 1; i < 6; i++) MockEliteAPI.PartyMember[i] = new MockPartyMemberTools();
            _memory = new StateMemory(new MockEliteAPIAdapter(MockEliteAPI)
            {
                Target = _game,
                Windower = _game,
                Navigator = _game
            })
            {
                Config = MockConfig,
                UnitFilters = new MockUnitFilters { Result = true },
                Target = _target
            };
        }

        [Fact]
        public void AnOffensiveActionSelectsTheMonsterFirst()
        {
            AddAction("Provoke", "<t>");

            new StartState(_memory).Run();

            Assert.Equal(new[] { "select 200", "/ta <t>", "/jobability Provoke <t>" }, _game.Entries);
        }

        [Fact]
        public void AnOffensiveActionMovesIntoRangeFirst()
        {
            _target.Distance = 15;
            AddAction("Steal", "<t>").Distance = 3;

            new StartState(_memory).Run();

            Assert.Equal(new[] { "go to 200", "select 200", "/ta <t>", "/jobability Steal <t>" }, _game.Entries);
        }

        [Fact]
        public void BuffsGoFirstAndDoNotSelectTheMonster()
        {
            AddAction("Provoke", "<t>");
            AddAction("Berserk", "<me>");

            new StartState(_memory).Run();

            Assert.Equal("/jobability Berserk <me>", _game.Entries.First());
            Assert.Equal("/jobability Provoke <t>", _game.Entries.Last());
        }

        [Fact]
        public void OnlyBuffsAreUsedWhileTrustsAreMissing()
        {
            AddAction("Provoke", "<t>");
            AddAction("Berserk", "<me>");
            var trust = FindAbility();
            trust.AbilityType = AbilityType.Trust;
            MockConfig.BattleLists["Trusts"].Actions.Add(trust);
            MockConfig.TrustPartySize = 1;

            new StartState(_memory).Run();

            Assert.Equal(new[] { "/jobability Berserk <me>" }, _game.Entries);
        }

        [Fact]
        public void SomethingElseInTheTrustsIsIgnored()
        {
            AddAction("Provoke", "<t>");
            var action = FindAbility();
            action.AbilityType = AbilityType.Jobability;
            action.Name = "Berserk";
            action.Command = "/jobability Berserk <me>";
            MockConfig.BattleLists["Trusts"].Actions.Add(action);
            MockConfig.TrustPartySize = 1;

            Assert.False(new SummonTrustsState(_memory).Check());
            new SummonTrustsState(_memory).Run();
            Assert.Empty(_game.Entries);

            new StartState(_memory).Run();
            Assert.Equal(new[] { "select 200", "/ta <t>", "/jobability Provoke <t>" }, _game.Entries);
        }

        [Fact]
        public void ATrustInAnotherListIsIgnored()
        {
            // Already active when it is added, as in an existing profile.
            var trust = FindAbility();
            trust.AbilityType = AbilityType.Trust;
            trust.Name = "Trust";
            trust.Command = "/magic Trust <me>";
            foreach (var list in MockConfig.BattleLists.Where(x => x.Name != "Trusts")) list.Actions.Add(trust);
            Assert.True(ActionFilters.TargetedFilter(_memory.EliteApi, trust, _target));

            new StartState(_memory).Run();
            new BattleState(_memory).Run();
            Assert.False(new PullState(_memory).Check());
            new PullState(_memory).Run();
            Assert.False(new HealingState(_memory).Check());
            new HealingState(_memory).Run();
            _memory.IsEndPending = _memory.HasFought = true;
            new EndState(_memory).Run();
            MockEliteAPI.Player.Status = Status.Fighting;
            new WeaponskillState(_memory).Run();

            Assert.Empty(_game.Entries);
        }

        [Fact]
        public void AnActionLimitedToOneUseIsUsedOnce()
        {
            AddAction("Provoke", "<t>").UsageLimit = 1;
            var sut = new StartState(_memory);

            sut.Run();
            sut.Run();

            Assert.Single(_game.Entries, "/jobability Provoke <t>");
        }

        private BattleAbility AddAction(string name, string target)
        {
            var action = FindAbility();
            action.AbilityType = AbilityType.Jobability;
            action.Name = name;
            action.Command = $"/jobability {name} {target}";
            MockConfig.BattleLists["Start"].Actions.Add(action);
            return action;
        }

        /// <summary>Records, in order, what the bot does. Another monster is selected in the beginning.</summary>
        private class GameLog : ITargetTools, IWindowerTools, INavigatorTools
        {
            public List<string> Entries { get; } = new List<string>();

            public int ID { get; private set; } = OtherMonster;

            public double DistanceTolerance { get; set; }

            public bool SetNPCTarget(int index)
            {
                Entries.Add("select " + index);
                ID = index;
                return true;
            }

            public void SendString(string stringToSend)
            {
                Entries.Add(stringToSend);
            }

            public void SendKeyPress(Keys key)
            {
            }

            public void FaceHeading(Position position)
            {
            }

            public void GotoWaypoint(Position position, bool useObjectAvoidance, bool keepRunning, System.TimeSpan? timeLimit = null)
            {
            }

            public bool GotoNPC(int ID, bool useObjectAvoidance, System.TimeSpan? timeLimit = null)
            {
                Entries.Add("go to " + ID);
                return true;
            }

            public void Reset()
            {
            }
        }
    }
}
