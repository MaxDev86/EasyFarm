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
using System.Threading;
using EasyFarm.Classes;
using EasyFarm.States;
using EasyFarm.Tests.TestTypes;
using EasyFarm.Tests.TestTypes.Mocks;
using EasyFarm.UserSettings;
using MemoryAPI;
using Xunit;

namespace EasyFarm.Tests.States
{
    public class SetTargetStateTests : AbstractTestBase
    {
        private const int Next = 5;

        [Fact]
        public void UsesAreCountedAgainForTheNextMonster()
        {
            MockEliteAPI.NPC.AddOrUpdateEntity(Next, new MockNPC
            {
                Name = "Mandragora",
                NPCType = NpcType.Mob,
                IsActive = true,
                IsRendered = true,
                HealthPercent = 100
            });
            var action = FindAbility();
            action.Usages = 1;
            MockConfig.BattleLists["Start"].Actions.Add(action);
            var memory = CreateStateMemory();
            memory.UnitFilters = new OnlyNextIsAlive();
            memory.Target = FindUnit();
            var sut = new SetTargetState(memory);

            // A new target is looked for once a second.
            sut.Check();
            Assert.Equal(1, action.Usages);
            Thread.Sleep(TimeSpan.FromSeconds(Constants.UnitArrayCheckRate + 0.1));
            sut.Check();
            Assert.Equal(Next, memory.Target.Id);
            Assert.Equal(0, action.Usages);

            // Not in the middle of the fight.
            action.Usages = 1;
            Thread.Sleep(TimeSpan.FromSeconds(Constants.UnitArrayCheckRate + 0.1));
            sut.Check();
            Assert.Equal(1, action.Usages);
        }

        private class OnlyNextIsAlive : IUnitFilters
        {
            public bool MobFilter(IMemoryAPI fface, IUnit mob, IConfig config)
            {
                return mob?.Id == Next;
            }
        }
    }
}
