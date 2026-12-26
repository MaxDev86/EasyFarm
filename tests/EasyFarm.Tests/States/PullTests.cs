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
using EasyFarm.Classes;
using EasyFarm.Parsing;
using EasyFarm.States;
using EasyFarm.Tests.TestTypes;
using EasyFarm.Tests.TestTypes.Mocks;
using MemoryAPI;
using Xunit;

namespace EasyFarm.Tests.States
{
    public class PullTests : AbstractTestBase
    {
        private readonly MockUnit _target = (MockUnit)FindUnit();
        private readonly StateMemory _memory;

        public PullTests()
        {
            MockConfig.BattleLists["Pull"].Actions.Clear();
            _target.Distance = 20;
            _memory = CreateStateMemory();
            _memory.Target = _target;
        }

        [Theory]
        [InlineData("<t>", false)]
        [InlineData("<me>", true)]
        public void OnlyAnActionOnTheMonsterKeepsTheBotAway(string target, bool isApproached)
        {
            AddAction(target);

            Assert.Equal(isApproached, new ApproachState(_memory).Check());
        }

        [Theory]
        [InlineData("Mandragora", false)]
        [InlineData("Bee", true)]
        public void APullForAnotherMonsterDoesNotKeepTheBotAway(string name, bool isApproached)
        {
            AddAction("<t>").TargetName = name;

            Assert.Equal(isApproached, new ApproachState(_memory).Check());
        }

        [Theory]
        [InlineData("<t>", false)]
        [InlineData("<me>", true)]
        public void TheFightOnlyWaitsForAnActionOnTheMonster(string target, bool isFighting)
        {
            AddAction(target);

            new SetFightingState(_memory).Check();

            Assert.Equal(isFighting, _memory.IsFighting);
        }

        [Theory]
        [InlineData("Mandragora", false)]
        [InlineData("Bee", true)]
        public void TheFightDoesNotWaitForAPullForAnotherMonster(string name, bool isFighting)
        {
            AddAction("<t>").TargetName = name;

            new SetFightingState(_memory).Check();

            Assert.Equal(isFighting, _memory.IsFighting);
        }

        [Theory]
        [InlineData(100, false)]
        [InlineData(50, true)]
        public void TheFightDoesNotWaitForAPullForOtherHealth(int upperHealth, bool isFighting)
        {
            AddAction("<t>").TargetUpperHealth = upperHealth;

            new SetFightingState(_memory).Check();

            Assert.Equal(isFighting, _memory.IsFighting);
        }

        [Fact]
        public void TheFightWaitsForAPullThatCannotBeUsedRightNow()
        {
            var action = AddAction("<t>");
            action.TargetName = "Mandragora";
            action.Recast = 60;
            action.LastCast = System.DateTime.Now.AddMinutes(1);
            AddAction("<t>").TargetName = "Bee";
            Assert.False(ActionFilters.TargetedFilter(MockEliteAPI.AsMemoryApi(), action, _target));

            new SetFightingState(_memory).Check();

            Assert.False(_memory.IsFighting);
        }

        [Fact]
        public void TheFightDoesNotWaitForARenamedPull()
        {
            AddAction("<t>").Name = "Renamed";

            new SetFightingState(_memory).Check();

            Assert.True(_memory.IsFighting);
        }

        [Theory]
        [InlineData("<t>", Status.Standing, true)]
        [InlineData("<me>", Status.Standing, true)]
        [InlineData("<t>", Status.Fighting, false)]
        [InlineData("<me>", Status.Fighting, false)]
        public void ActionsAreUsedUntilTheMonsterFights(string target, Status status, bool isUsed)
        {
            AddAction(target);
            _target.Status = status;

            new SetFightingState(_memory).Check();

            Assert.Equal(isUsed, new PullState(_memory).Check());
        }

        private BattleAbility AddAction(string target)
        {
            var action = FindAbility();
            action.AbilityType = AbilityType.Jobability;
            action.Name = "Test";
            action.Command = "/jobability Test " + target;
            MockConfig.BattleLists["Pull"].Actions.Add(action);
            return action;
        }
    }
}
