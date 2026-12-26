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
using MemoryAPI.Windower;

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

        [Theory]
        [InlineData(AbilityType.Magic)]
        [InlineData(AbilityType.Jobability)]
        public void NothingIsUsedOnADeadMonster(AbilityType type)
        {
            var game = new TargetGame();
            var unit = (MockUnit)FindUnit();
            unit.IsDead = true;

            Assert.True(UseOn(game, unit, type, "<t>"));

            Assert.Empty(game.Commands);
        }

        [Theory]
        [InlineData(AbilityType.Magic)]
        [InlineData(AbilityType.Jobability)]
        public void NothingIsUsedOnAMonsterThatCannotBeSelected(AbilityType type)
        {
            var game = new TargetGame { IsSelectable = false };

            Assert.True(UseOn(game, (MockUnit)FindUnit(), type, "<t>"));

            Assert.Empty(game.Commands);
        }

        [Fact]
        public void ABuffDoesNotNeedTheMonsterToBeSelected()
        {
            var game = new TargetGame { IsSelectable = false };

            UseOn(game, (MockUnit)FindUnit(), AbilityType.Jobability, "<me>");

            Assert.Equal(new[] { "/test test <me>" }, game.Commands);
        }

        [Fact]
        public void ASpellIsNotTriedAgainOnceTheMonsterDied()
        {
            var unit = (MockUnit)FindUnit();
            var game = new TargetGame();
            game.CommandSent = () =>
            {
                unit.IsDead = true;
                game.ID = 0;
            };

            // Not delayed, so it can be used on the next monster at once.
            Assert.True(UseOn(game, unit, AbilityType.Magic, "<t>"));

            Assert.Single(game.Commands);
        }

        [Fact]
        public void TheMonsterIsSelectedAgainBeforeTheNextTry()
        {
            var game = new TargetGame();
            game.CommandSent = () => game.ID = 0;

            UseOn(game, (MockUnit)FindUnit(), AbilityType.Magic, "<t>");

            Assert.True(game.Commands.Count > 1);
            Assert.Equal(0, game.SentWithoutTarget);
        }

        /// <returns>Whether the action can be used again right away.</returns>
        private bool UseOn(TargetGame game, MockUnit unit, AbilityType type, string target)
        {
            var action = FindAbility();
            action.Name = "test";
            action.AbilityType = type;
            action.Command = "/test test " + target;
            var memory = new MockEliteAPIAdapter(MockEliteAPI)
            {
                Player = new CastingPlayer(new[] { 100f }), // Never starts.
                Target = game,
                Windower = game
            };

            new Executor(memory).UseTargetedActions(new List<BattleAbility> { action }, unit, true);

            return action.Usages == 0 && ActionFilters.BuffingFilter(memory, action);
        }

        private class TargetGame : ITargetTools, IWindowerTools
        {
            public bool IsSelectable { get; set; } = true;
            public Action CommandSent { get; set; }
            public List<string> Commands { get; } = new List<string>();
            public int SentWithoutTarget { get; private set; }
            public int ID { get; set; }

            public bool SetNPCTarget(int index)
            {
                if (IsSelectable) ID = index;
                return IsSelectable;
            }

            public void SendString(string stringToSend)
            {
                if (stringToSend == "/ta <t>") return;
                if (ID == 0) SentWithoutTarget++;
                Commands.Add(stringToSend);
                CommandSent?.Invoke();
            }

            public void SendKeyPress(FFXI.Memory.Keys key)
            {
            }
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
