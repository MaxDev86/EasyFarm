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
using System.Collections.Generic;
using Xunit;
using EasyFarm.Classes;
using EasyFarm.Parsing;
using EasyFarm.Tests.TestTypes;
using EasyFarm.Tests.TestTypes.Mocks;
using MemoryAPI;
using MemoryAPI.Chat;

namespace EasyFarm.Tests.Classes
{
    public class ExecutorTests : AbstractTestBase
    {
        /// <summary>
        /// Ignoring test since it will always hang right now. 
        /// 
        /// Ensure cast does not seem to proceed, and will loop indefintiely. 
        /// </summary>
        [Fact(Skip = "Loops until the cast succeeds, which the mock never reports.")]
        public void UseBuffingActionsWillUseAbilityNameToCastCommand()
        {
            // Fixture setup
            BattleAbility battleAbility = FindAbility();
            battleAbility.Name = "test";
            battleAbility.AbilityType = AbilityType.Magic;
            Executor sut = new Executor(MockEliteAPI.AsMemoryApi());
            // Exercise system
            sut.UseBuffingActions(new List<BattleAbility> { battleAbility });
            // Verify outcome
            Assert.Equal("/magic test <t>", MockEliteAPI.Windower.LastCommand);
            // Teardown
        }

        [Fact]
        public void UsedTargetedActionsWillUseAbilityNameToCastCommand()
        {
            // Fixture setup
            BattleAbility battleAbility = FindAbility();
            battleAbility.Name = "test";
            battleAbility.AbilityType = AbilityType.Magic;
            battleAbility.Command = "/magic test <t>";
            IUnit unit = FindUnit();
            Executor sut = new Executor(MockEliteAPI.AsMemoryApi());
            // Exercise system
            sut.UseTargetedActions(new List<BattleAbility> { battleAbility }, unit);
            // Verify outcome
            Assert.Equal("/magic test <t>", MockEliteAPI.Windower.LastCommand);
            // Teardown
        }

        [Theory]
        [InlineData(AbilityType.Magic, new[] { 100f, 5f }, true)] // The bar freezes: completed.
        [InlineData(AbilityType.Magic, new[] { 100f, 5f, 100f }, false)] // It jumps to the end: interrupted.
        [InlineData(AbilityType.Magic, new[] { 100f }, false)] // It never moves: not started.
        [InlineData(AbilityType.Jobability, new[] { 100f }, true)]
        public void TargetedActionsOnlyCountWhenTheyWereUsed(AbilityType type, float[] castBar, bool isUsed)
        {
            BattleAbility battleAbility = FindAbility();
            battleAbility.Name = "test";
            battleAbility.AbilityType = type;
            battleAbility.Recast = 60;
            var memory = new MockEliteAPIAdapter(MockEliteAPI) { Player = new CastingPlayer(castBar) };
            Executor sut = new Executor(memory);

            sut.UseTargetedActions(new List<BattleAbility> { battleAbility }, FindUnit());

            Assert.Equal(isUsed ? 1 : 0, battleAbility.Usages);
            Assert.Equal(isUsed, battleAbility.LastCast > DateTime.Now);
        }

        [Theory]
        [InlineData(0, false)]
        [InlineData(60, true)]
        public void AChatMessageTriggersOnceUnlessItHasADuration(int seconds, bool isUsableAgain)
        {
            BattleAbility action = FindAbility();
            action.AbilityType = AbilityType.Jobability;
            action.ChatEvent = "help";
            action.ChatEventPeriod = TimeSpan.FromSeconds(seconds);
            var memory = MockEliteAPI.AsMemoryApi();
            var sut = new Executor(memory);
            WriteChat("Help me!");
            WriteChat("Help me!");
            Assert.True(ActionFilters.BuffingFilter(memory, action));

            sut.UseTargetedActions(new List<BattleAbility> { action }, FindUnit());
            Assert.Equal(isUsableAgain, ActionFilters.BuffingFilter(memory, action));

            WriteChat("Help me!");
            Assert.True(ActionFilters.BuffingFilter(memory, action));
        }

        [Fact]
        public void AnActionThatWasNotUsedKeepsItsChatMessage()
        {
            BattleAbility action = FindAbility();
            action.AbilityType = AbilityType.Magic;
            action.ChatEvent = "help";
            var memory = new MockEliteAPIAdapter(MockEliteAPI) { Player = new CastingPlayer(new[] { 100f }) };
            WriteChat("Help me!");

            new Executor(memory).UseTargetedActions(new List<BattleAbility> { action }, FindUnit());

            Assert.True(ActionFilters.BuffingFilter(memory, action));
        }

        private void WriteChat(string text)
        {
            MockEliteAPI.Chat.ChatEntries.Enqueue(new ChatEntry { Text = text, Timestamp = DateTime.Now });
        }

        [Fact]
        public void UseBuffingActionsWithNullActionListThrows()
        {
            Executor sut = new Executor(MockEliteAPI.AsMemoryApi());
            Exception result = Record.Exception(() => sut.UseBuffingActions(null));
            Assert.IsType<ArgumentNullException>(result);
        }

        /// <summary>
        /// Reports the given cast bar readings in turn, then keeps repeating the last one.
        /// </summary>
        private class CastingPlayer : MockPlayerTools, IPlayerTools
        {
            private readonly Queue<float> _castBar;

            public CastingPlayer(IEnumerable<float> castBar)
            {
                _castBar = new Queue<float>(castBar);
            }

            float IPlayerTools.CastPercentEx => _castBar.Count > 1 ? _castBar.Dequeue() : _castBar.Peek();
        }
    }
}
