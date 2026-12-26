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
using System.Reflection;
using System.Threading;
using EasyFarm.Classes;
using EasyFarm.Parsing;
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
            AddMonster(Next);
            var action = FindAbility();
            action.Usages = 1;
            MockConfig.BattleLists["Start"].Actions.Add(action);
            var memory = CreateStateMemory();
            memory.UnitFilters = new OnlyOneIsAlive { Id = Next };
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

        [Fact]
        public void ACureWithoutEffectIsTriedAgainOnTheNextMonster()
        {
            AddMonster(Next);
            var cure = FindAbility();
            cure.Name = "Cure";
            cure.Command = "/magic Cure <t>";
            MockConfig.BattleLists["Battle"].Actions.Add(cure);
            var memory = CreateStateMemory();
            var alive = new OnlyOneIsAlive { Id = Next };
            memory.UnitFilters = alive;
            var sut = new SetTargetState(memory);
            Thread.Sleep(TimeSpan.FromSeconds(Constants.UnitArrayCheckRate + 0.1));
            sut.Check();
            var property = typeof(BattleAbility).GetProperty("NoEffectOn", BindingFlags.Instance | BindingFlags.NonPublic);
            property.SetValue(cure, memory.Target);
            Assert.False(ActionFilters.IsForTarget(cure, memory.Target));

            // Not in the middle of the fight.
            Thread.Sleep(TimeSpan.FromSeconds(Constants.UnitArrayCheckRate + 0.1));
            sut.Check();
            Assert.False(ActionFilters.IsForTarget(cure, memory.Target));

            // It dies, and another one takes its number and has the same name.
            alive.Id = 0;
            memory.IsEndPending = false;
            sut.Check();
            Assert.Null(memory.Target);
            alive.Id = Next;
            Thread.Sleep(TimeSpan.FromSeconds(Constants.UnitArrayCheckRate + 0.1));
            sut.Check();

            Assert.Equal(Next, memory.Target.Id);
            Assert.Null(property.GetValue(cure));
            Assert.True(ActionFilters.IsForTarget(cure, memory.Target));
        }

        [Fact]
        public void EndActionsAreUsedBeforeTheNextMonsterIsChosen()
        {
            const int first = 4;
            AddMonster(first);
            AddMonster(Next);
            var refresh = FindAbility();
            refresh.AbilityType = AbilityType.Jobability;
            refresh.Name = "Refresh";
            refresh.Command = "/jobability Refresh <me>";
            MockConfig.BattleLists["End"].Actions.Add(refresh);
            var alive = new OnlyOneIsAlive { Id = first };
            var memory = CreateStateMemory();
            memory.UnitFilters = alive;
            var sut = new SetTargetState(memory);
            var end = new EndState(memory);
            Thread.Sleep(TimeSpan.FromSeconds(Constants.UnitArrayCheckRate + 0.1));
            sut.Check();
            Assert.Equal(first, memory.Target.Id);
            Assert.False(end.Check());
            MockEliteAPI.Player.Status = Status.Fighting;
            MockEliteAPI.Target.SetNPCTarget(first);
            new SetFightingState(memory).Check();
            MockEliteAPI.Player.Status = Status.Standing;

            alive.Id = Next;
            Thread.Sleep(TimeSpan.FromSeconds(Constants.UnitArrayCheckRate + 0.1));
            sut.Check();

            Assert.Equal(first, memory.Target.Id);
            Assert.True(end.Check());
            end.Run();
            Assert.Equal("/jobability Refresh <me>", MockEliteAPI.Windower.LastCommand);
            sut.Check();
            Assert.Equal(Next, memory.Target.Id);
            Assert.False(memory.HasFought);
        }

        private void AddMonster(int id)
        {
            MockEliteAPI.NPC.AddOrUpdateEntity(id, new MockNPC
            {
                Name = "Mandragora",
                NPCType = NpcType.Mob,
                IsActive = true,
                IsRendered = true,
                HealthPercent = 100
            });
        }

        private class OnlyOneIsAlive : IUnitFilters
        {
            public int Id { get; set; }

            public bool MobFilter(IMemoryAPI fface, IUnit mob, IConfig config)
            {
                return mob?.Id == Id;
            }
        }
    }
}
