using System;
using System.Collections.Generic;
using System.Linq;
using EasyFarm.Classes;
using EasyFarm.States;
using EasyFarm.Tests.TestTypes;
using EasyFarm.Tests.TestTypes.Mocks;
using FFXI.Memory;
using MemoryAPI;
using MemoryAPI.Windower;
using Xunit;
using AbilityType = EasyFarm.Parsing.AbilityType;
using StatusEffect = MemoryAPI.StatusEffect;

namespace EasyFarm.Tests.States
{
    [Collection("Session")]
    public class SummonTrustsStateTests : AbstractTestBase
    {
        private readonly FakeWindower _windower;
        private readonly StateMemory _memory;
        private readonly SummonTrustsState _sut;

        public SummonTrustsStateTests()
        {
            for (byte i = 1; i < 6; i++) MockEliteAPI.PartyMember[i] = new MockPartyMemberTools();
            MockEliteAPI.Player.Status = Status.Standing;
            MockEliteAPI.Player.StatusEffects = new[] { StatusEffect.Chainspell }; // Casts take no time.

            var trusts = MockConfig.BattleLists["Trusts"].Actions;
            trusts.Clear();
            foreach (var name in new[] { "Kupipi", "Ajido", "Trion", "Nanaa" })
                trusts.Add(new BattleAbility
                {
                    Name = name,
                    AbilityType = AbilityType.Trust,
                    Command = $"/magic \"{name}\" <me>",
                    IsEnabled = true
                });

            _windower = new FakeWindower(MockEliteAPI);
            _memory = new StateMemory(new MockEliteAPIAdapter(MockEliteAPI) { Windower = _windower })
            {
                Config = MockConfig,
                UnitFilters = new MockUnitFilters()
            };
            _sut = new SummonTrustsState(_memory);
        }

        [Theory]
        [InlineData(0, true, 0)]
        [InlineData(2, true, 2)]
        [InlineData(2, false, 2)] // They need a moment to join.
        [InlineData(4, true, 4)]
        [InlineData(5, true, 4)]
        public void NoMoreTrustsAreSummonedThanAllowed(int limit, bool joinAtOnce, int expected)
        {
            MockConfig.TrustPartySize = limit;
            _windower.DoTrustsJoin = joinAtOnce;

            _sut.Run();

            Assert.Equal(expected, _windower.Sent.Count);
        }

        [Fact]
        public void TrustsAlreadyInThePartyCount()
        {
            MockConfig.TrustPartySize = 2;
            _windower.Join("Shantotto");

            _sut.Run();

            Assert.Single(_windower.Sent);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void NoMoreTrustsAreSummonedThanThePartyHasRoomFor(bool joinAtOnce)
        {
            MockConfig.TrustPartySize = 5;
            _windower.DoTrustsJoin = joinAtOnce;
            for (byte i = 1; i < 5; i++)
            {
                MockEliteAPI.PartyMember[i].UnitPresent = true;
                MockEliteAPI.PartyMember[i].NpcType = NpcType.PC;
                MockEliteAPI.PartyMember[i].Name = "Player" + i;
            }

            _sut.Run();

            Assert.Single(_windower.Sent);
        }

        [Fact]
        public void TrustsStillJoiningCountInLaterPasses()
        {
            MockConfig.TrustPartySize = 2;
            _windower.DoTrustsJoin = false;
            Assert.True(_sut.Check());
            _sut.Run();

            // Other states ask with an instance of their own.
            Assert.False(new SummonTrustsState(_memory).Check());
            _sut.Run();
            Assert.Equal(2, _windower.Sent.Count);

            // They never came.
            foreach (var trust in _memory.JoiningTrusts.Keys.ToList()) _memory.JoiningTrusts[trust] = DateTime.Now;
            Assert.True(_sut.Check());
        }

        [Fact]
        public void ATrustThatJoinedIsNoLongerExpected()
        {
            MockConfig.TrustPartySize = 2;
            _windower.DoTrustsJoin = false;
            _sut.Run();
            _windower.Join("Kupipi");
            _windower.Join("Ajido");
            Assert.False(_sut.Check());

            // One leaves again, which must make room at once.
            MockEliteAPI.PartyMember[1].UnitPresent = false;

            Assert.True(_sut.Check());
        }

        [Fact]
        public void ATrustThatCannotBeUsedLeavesItsPlaceToTheNext()
        {
            MockConfig.TrustPartySize = 1;
            MockConfig.BattleLists["Trusts"].Actions[0].MpCost = 1000;

            _sut.Run();

            Assert.Contains("Ajido", Assert.Single(_windower.Sent));
        }

        [Fact]
        public void ATrustThatNeedsReplacingIsDismissedWhenThePartyIsFull()
        {
            MockConfig.TrustPartySize = 1;
            var trust = MockConfig.BattleLists["Trusts"].Actions[0];
            trust.ResummonOnLowHP = true;
            trust.ResummonHPLow = 0;
            trust.ResummonHPHigh = 50;
            _windower.Join(trust.Name);

            _sut.Run();

            Assert.Equal("/refa Kupipi", Assert.Single(_windower.Sent));
        }

        private class FakeWindower : IWindowerTools
        {
            private readonly MockEliteAPI _api;

            public FakeWindower(MockEliteAPI api)
            {
                _api = api;
            }

            public bool DoTrustsJoin { get; set; } = true;

            public List<string> Sent { get; } = new List<string>();

            public void SendString(string text)
            {
                Sent.Add(text);
                if (DoTrustsJoin && text.StartsWith("/magic")) Join(text.Split('"')[1]);
            }

            public void Join(string name)
            {
                var member = _api.PartyMember.First(x => x.Key > 0 && !x.Value.UnitPresent).Value;
                member.UnitPresent = true;
                member.NpcType = NpcType.NPC;
                member.Name = name;
            }

            public void SendKeyPress(Keys key)
            {
            }
        }
    }
}
