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
using System.Reflection;
using Xunit;
using EasyFarm.Classes;
using EasyFarm.Parsing;
using EasyFarm.States;
using EasyFarm.Tests.TestTypes;
using EasyFarm.Tests.TestTypes.Mocks;
using MemoryAPI;
using MemoryAPI.Chat;

namespace EasyFarm.Tests.Classes
{
    public class ExecutorTests : AbstractTestBase
    {
        [Fact]
        public void ABuffThatDoesNotStartIsLeftForLater()
        {
            BattleAbility stuck = FindAbility();
            stuck.AbilityType = AbilityType.Magic;
            stuck.Name = "stuck";
            stuck.Command = "/magic stuck <me>";
            BattleAbility ability = FindAbility();
            ability.AbilityType = AbilityType.Jobability;
            ability.Name = "test";
            ability.Command = "/jobability test <me>";
            var memory = new MockEliteAPIAdapter(MockEliteAPI) { Player = new CastingPlayer(new[] { 100f }) };

            new Executor(memory).UseBuffingActions(new List<BattleAbility> { stuck, ability });

            Assert.Equal(0, stuck.Usages);
            Assert.False(ActionFilters.BuffingFilter(memory, stuck));
            Assert.Equal("/jobability test <me>", MockEliteAPI.Windower.LastCommand);

            ShiftRetry(stuck, TimeSpan.FromSeconds(-5));
            Assert.True(ActionFilters.BuffingFilter(memory, stuck));
        }

        [Fact]
        public void StartingTheBotEndsTheDelay()
        {
            BattleAbility stuck = FindAbility();
            stuck.AbilityType = AbilityType.Magic;
            MockConfig.BattleLists["Battle"].Actions.Add(stuck);
            var memory = new MockEliteAPIAdapter(MockEliteAPI) { Player = new CastingPlayer(new[] { 100f }) };
            new Executor(memory).UseTargetedActions(new List<BattleAbility> { stuck }, FindUnit(), true);
            Assert.False(ActionFilters.BuffingFilter(memory, stuck));

            new StartEngineState(CreateStateMemory()).Check();

            Assert.True(ActionFilters.BuffingFilter(memory, stuck));
        }

        /// <summary>The property is internal so that it is not saved in the profile.</summary>
        private static void ShiftRetry(BattleAbility action, TimeSpan time)
        {
            var property = typeof(BattleAbility).GetProperty("RetryAt", BindingFlags.Instance | BindingFlags.NonPublic);
            property.SetValue(action, (DateTime)property.GetValue(action) + time);
        }

        [Fact]
        public void AnInterruptedBuffIsTriedAFewTimesAndThenLeftForLater()
        {
            BattleAbility battleAbility = FindAbility();
            battleAbility.AbilityType = AbilityType.Magic;
            var player = new CastingPlayer(new[] { 100f, 5f, 100f, 100f, 5f, 100f, 100f, 5f, 100f, 100f, 5f, 100f });
            var memory = new MockEliteAPIAdapter(MockEliteAPI) { Player = player };

            new Executor(memory).UseBuffingActions(new List<BattleAbility> { battleAbility });

            Assert.Equal(0, battleAbility.Usages);
            Assert.Equal(3, player.Remaining);
            Assert.False(ActionFilters.BuffingFilter(memory, battleAbility));

            // The next pass does not start over.
            new Executor(memory).UseBuffingActions(new List<BattleAbility> { battleAbility });
            Assert.Equal(3, player.Remaining);

            ShiftRetry(battleAbility, TimeSpan.FromSeconds(-5));
            Assert.True(ActionFilters.BuffingFilter(memory, battleAbility));
        }

        [Fact]
        public void AnInterruptedHealingSpellDoesNotBlockTheOneBelow()
        {
            BattleAbility interrupted = FindAbility();
            interrupted.AbilityType = AbilityType.Magic;
            BattleAbility below = FindAbility();
            below.AbilityType = AbilityType.Jobability;
            MockConfig.BattleLists["Healing"].Actions.Clear();
            MockConfig.BattleLists["Healing"].Actions.Add(interrupted);
            MockConfig.BattleLists["Healing"].Actions.Add(below);
            var player = new CastingPlayer(new[] { 100f, 5f, 100f, 100f, 5f, 100f, 100f, 5f, 100f, 100f });
            var state = new HealingState(new StateMemory(new MockEliteAPIAdapter(MockEliteAPI) { Player = player }) { Config = MockConfig });

            state.Run();
            Assert.Equal(0, below.Usages);

            state.Run();
            Assert.Equal(1, below.Usages);
        }

        [Fact]
        public void ACastSpellEndsTheDelay()
        {
            BattleAbility action = FindAbility();
            action.AbilityType = AbilityType.Magic;
            var actions = new List<BattleAbility> { action };
            var stuck = new MockEliteAPIAdapter(MockEliteAPI) { Player = new CastingPlayer(new[] { 100f }) };
            new Executor(stuck).UseTargetedActions(actions, FindUnit(), true);
            Assert.False(ActionFilters.BuffingFilter(stuck, action));

            var working = new MockEliteAPIAdapter(MockEliteAPI) { Player = new CastingPlayer(new[] { 100f, 5f }) };
            new Executor(working).UseTargetedActions(actions, FindUnit(), true);

            Assert.True(ActionFilters.BuffingFilter(working, action));
        }

        [Fact]
        public void AJobAbilityUsedAsABuffCountsAsUsed()
        {
            BattleAbility battleAbility = FindAbility();
            battleAbility.AbilityType = AbilityType.Jobability;
            battleAbility.Recast = 60;

            new Executor(MockEliteAPI.AsMemoryApi()).UseBuffingActions(new List<BattleAbility> { battleAbility });

            Assert.Equal(1, battleAbility.Usages);
            Assert.True(battleAbility.LastCast > DateTime.Now);
        }

        [Theory]
        [InlineData(new[] { 100f }, true, false)] // Not started.
        [InlineData(new[] { 100f }, false, true)] // Not started when pulling: tried again at once.
        [InlineData(new[] { 100f, 5f, 100f }, true, true)] // Interrupted.
        public void OnlyATargetedSpellThatDoesNotStartIsDelayed(float[] castBar, bool isRetryDelayed, bool isUsableAgain)
        {
            BattleAbility battleAbility = FindAbility();
            battleAbility.AbilityType = AbilityType.Magic;
            var memory = new MockEliteAPIAdapter(MockEliteAPI) { Player = new CastingPlayer(castBar) };

            new Executor(memory).UseTargetedActions(new List<BattleAbility> { battleAbility }, FindUnit(), isRetryDelayed);

            Assert.Equal(isUsableAgain, ActionFilters.BuffingFilter(memory, battleAbility));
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

            public int Remaining => _castBar.Count;

            float IPlayerTools.CastPercentEx => _castBar.Count > 1 ? _castBar.Dequeue() : _castBar.Peek();
        }
    }
}
