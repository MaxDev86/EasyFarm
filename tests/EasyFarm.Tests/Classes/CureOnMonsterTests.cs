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
using System.Linq;
using System.Threading.Tasks;
using EasyFarm.Classes;
using EasyFarm.Parsing;
using EasyFarm.States;
using EasyFarm.Tests.TestTypes;
using EasyFarm.Tests.TestTypes.Mocks;
using EasyFarm.UserSettings;
using MemoryAPI;
using MemoryAPI.Chat;
using MemoryAPI.Windower;
using Xunit;
using Keys = FFXI.Memory.Keys;

namespace EasyFarm.Tests.Classes
{
    public class CureOnMonsterTests : AbstractTestBase
    {
        private const int NoEffect = 75;
        private const int Damage = 2;
        private readonly MockUnit _target = (MockUnit)FindUnit();
        private readonly Game _game;
        private readonly StateMemory _memory;

        public CureOnMonsterTests()
        {
            _game = new Game { TargetId = _target.Id };

            // Chainspell, so that no cast bar is needed.
            MockEliteAPI.Player.StatusEffects = new[] { StatusEffect.Chainspell };
            for (byte i = 1; i < 6; i++) MockEliteAPI.PartyMember[i] = new MockPartyMemberTools();
            _memory = new StateMemory(new MockEliteAPIAdapter(MockEliteAPI) { Windower = _game, Chat = _game.Chat })
            {
                Config = MockConfig,
                UnitFilters = new MockUnitFilters { Result = true },
                Target = _target
            };
        }

        [Theory]
        [InlineData("Cure", NoEffect, false)]
        [InlineData("Curaga II", NoEffect, false)]
        [InlineData("Full Cure", NoEffect, false)]
        [InlineData("Cure", Damage, true)]
        [InlineData("Slow", NoEffect, true)] // It may work later.
        [InlineData("Cure", null, true)] // No report, as from an older addon.
        public void ACureWithoutEffectIsNotUsedOnThatMonsterAgain(string name, int? message, bool isUsedAgain)
        {
            var action = AddAction("Battle", name, "<t>");
            _game.Message = message;

            Use(action);

            Assert.Equal(isUsedAgain, ActionFilters.TargetedFilter(_memory.EliteApi, action, _target));

            // Another one with the same name and the same number.
            Assert.True(ActionFilters.TargetedFilter(_memory.EliteApi, action, FindUnit()));

            new StartEngineState(_memory).Check();
            Assert.True(ActionFilters.TargetedFilter(_memory.EliteApi, action, _target));
        }

        [Fact]
        public void TheResultOfAnotherSpellDoesNotCount()
        {
            var action = AddAction("Battle", "Cure", "<t>");
            _game.Chat.LastSpellResult = new SpellResult(_target.Id, NoEffect);
            Use(action);
            Assert.True(ActionFilters.TargetedFilter(_memory.EliteApi, action, _target));

            _game.Message = NoEffect;
            _game.TargetId = _target.Id + 1;
            Use(action);
            Assert.True(ActionFilters.TargetedFilter(_memory.EliteApi, action, _target));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ALateResultIsOnlyWaitedForWhileTheAddonIsConnected(bool isConnected)
        {
            var action = AddAction("Battle", "Cure", "<t>");
            _game.Chat.IsConnected = isConnected;
            _game.Message = NoEffect;
            _game.Delay = TimeSpan.FromMilliseconds(400);

            Use(action);

            Assert.Equal(!isConnected, ActionFilters.TargetedFilter(_memory.EliteApi, action, _target));
            Assert.Equal(isConnected, _game.Chat.LastSpellResult != null);
        }

        [Fact]
        public void TheNextBattleActionIsUsedInstead()
        {
            AddAction("Battle", "Cure", "<t>");
            AddAction("Battle", "Dia", "<t>");
            _game.Message = NoEffect;
            var sut = new BattleState(_memory);

            sut.Run();
            sut.Run();

            Assert.Equal(new[] { "/magic Cure <t>", "/magic Dia <t>" }, _game.Sent.Where(x => x.StartsWith("/magic")));
        }

        [Fact]
        public void APullWithoutEffectIsNotWaitedFor()
        {
            AddAction("Pull", "Cure", "<t>");
            _game.Message = NoEffect;
            var fighting = new SetFightingState(_memory);
            Assert.False(fighting.Check());
            Assert.False(_memory.IsFighting);

            new PullState(_memory).Run();

            fighting.Check();
            Assert.True(_memory.IsFighting);
            Assert.True(new ApproachState(_memory).Check());
        }

        [Fact]
        public void ACureOnThePlayerIsNotAffected()
        {
            var action = AddAction("Battle", "Cure", "<me>");
            _game.Message = NoEffect;

            Use(action);

            Assert.True(ActionFilters.TargetedFilter(_memory.EliteApi, action, _target));
        }

        private void Use(BattleAbility action)
        {
            new Executor(_memory.EliteApi).UseTargetedActions(new List<BattleAbility> { action }, _target);
        }

        private BattleAbility AddAction(string list, string name, string target)
        {
            var action = FindAbility();
            action.AbilityType = AbilityType.Magic;
            action.Name = name;
            action.Command = $"/magic {name} {target}";
            action.Distance = 20;
            MockConfig.BattleLists[list].Actions.Add(action);
            return action;
        }

        private class Game : IWindowerTools
        {
            public MockChatTools Chat { get; } = new MockChatTools { IsConnected = true };

            public List<string> Sent { get; } = new List<string>();

            /// <summary>The result of every spell, or null when the addon reports none.</summary>
            public int? Message { get; set; }

            public int TargetId { get; set; }

            /// <summary>How long the addon takes to report the result.</summary>
            public TimeSpan Delay { get; set; }

            public void SendString(string stringToSend)
            {
                Sent.Add(stringToSend);
                if (!stringToSend.StartsWith("/magic") || Message == null) return;

                var result = new SpellResult(TargetId, Message.Value);
                if (Delay == TimeSpan.Zero) Chat.LastSpellResult = result;
                else Task.Delay(Delay).ContinueWith(_ => Chat.LastSpellResult = result);
            }

            public void SendKeyPress(Keys key)
            {
            }
        }
    }
}
