using EasyFarm.Classes;
using EasyFarm.Tests.TestTypes.Mocks;
using EasyFarm.UserSettings;
using MemoryAPI;
using MemoryAPI.Navigation;
using Xunit;

namespace EasyFarm.Tests.Classes
{
    public class UnitFilterTests
    {
        private MockUnit mob;
        private IMemoryAPI api;
        private MockEliteAPI mockApi;
        private IUnitFilters sut;
        private IConfig config;

        public UnitFilterTests()
        {
            mob = FindBasicMob();
            mockApi = new MockEliteAPI();
            api = mockApi.AsMemoryApi();
            sut = new UnitFilters();
            config = FindConfig();
        }

        private static MockConfig FindConfig()
        {
            return new MockConfig()
            {
                DetectionDistance = 10
            };
        }

        [Fact]
        public void Filter_BasicMob()
        {
            Assert.True(sut.MobFilter(api, mob, config));
        }

        [Fact]
        public void Filter_NullMemoryApi()
        {
            Assert.False(sut.MobFilter(null, mob, config));
        }

        [Fact]
        public void Filter_NullMob()
        {
            Assert.False(sut.MobFilter(api, null, config));
        }

        [Fact]
        public void Filter_IsActive()
        {
            mob.IsActive = false;
            Assert.False(sut.MobFilter(api, mob, config));
        }

        [Fact]
        public void Filter_IsDead()
        {
            mob.IsDead = true;
            Assert.False(sut.MobFilter(api, mob, config));
        }

        [Fact]
        public void Filter_IsRendered()
        {
            mob.IsRendered = false;
            Assert.False(sut.MobFilter(api, mob, config));
        }

        [Theory]
        [InlineData(NpcType.PC)]
        [InlineData(NpcType.InanimateObject)]
        [InlineData(NpcType.NPC)]
        [InlineData(NpcType.Self)]
        public void Filter_MobType(NpcType npcType)
        {
            mob.NpcType = npcType;
            Assert.False(sut.MobFilter(api, mob, config));
        }

        [Fact]
        public void Filter_IsPet()
        {
            mob.IsPet = true;
            Assert.False(sut.MobFilter(api, mob, config));
        }

        [Fact]
        public void Filter_DetectionDistance()
        {
            config.DetectionDistance = 3;
            mob.Distance = 4;
            Assert.False(sut.MobFilter(api, mob, config));
        }

        [Theory]
        [InlineData(5, false, false, true)]
        [InlineData(15, false, false, false)]
        [InlineData(15, true, false, true)] // Fights the character already.
        [InlineData(15, false, true, false)] // Claimed, but idle.
        public void OnlyMonstersNearTheFollowedPlayerAreAttacked(float distance, bool hasAggroed, bool isMine, bool expected)
        {
            config.FollowedPlayer = "somebody";
            config.WanderDistance = 10;
            config.AggroFilter = true;
            // The route is not walked meanwhile, so being far away from it does not matter.
            config.Route.Waypoints.Add(new Position { X = 500, Z = 500 });
            mockApi.NPC.AddOrUpdateEntity(5, new MockNPC { Name = "Somebody", ServerID = 2, IsRendered = true, NPCType = NpcType.PC, PosX = 100 });
            mob.PosX = 100 + distance;
            mob.HasAggroed = hasAggroed;
            mob.MyClaim = isMine;

            Assert.Equal(expected, sut.MobFilter(api, mob, config));
        }

        /// <summary>Searching all units again for every monster would be slow.</summary>
        [Fact]
        public void TheFollowedPlayerIsNotSearchedForAgainForEveryMonster()
        {
            var time = 1000L;
            sut = new UnitFilters(() => time);
            config.FollowedPlayer = "Somebody";
            config.WanderDistance = 10;
            Assert.False(sut.MobFilter(api, mob, config));

            // Neither the missing player nor the one found later is searched for again right away.
            var player = new MockNPC { Name = "Somebody", ServerID = 2, IsRendered = true, NPCType = NpcType.PC };
            mockApi.NPC.AddOrUpdateEntity(5, player);
            Assert.False(sut.MobFilter(api, mob, config));
            time += 300;
            Assert.True(sut.MobFilter(api, mob, config));

            // A new search would find this one first.
            var other = new MockNPC { Name = "Somebody", ServerID = 3, IsRendered = true, NPCType = NpcType.PC, PosX = 50 };
            mockApi.NPC.AddOrUpdateEntity(4, other);
            Assert.True(sut.MobFilter(api, mob, config));
            time += 300;
            Assert.False(sut.MobFilter(api, mob, config));
            other.PosX = 0; // The position is always the current one.
            Assert.True(sut.MobFilter(api, mob, config));

            // Another name is searched for at once.
            config.FollowedPlayer = "Nobody";
            Assert.False(sut.MobFilter(api, mob, config));
        }

        [Fact]
        public void MonstersNearAPlayerWhoJustLeftAreNotAttacked()
        {
            sut = new UnitFilters(() => 1000);
            config.FollowedPlayer = " somebody";
            config.WanderDistance = 10;
            var player = new MockNPC { Name = "Somebody", ServerID = 2, IsRendered = true, NPCType = NpcType.PC };
            mockApi.NPC.AddOrUpdateEntity(5, player);
            Assert.True(sut.MobFilter(api, mob, config));

            player.IsRendered = false;
            Assert.False(sut.MobFilter(api, mob, config));
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, true)]
        public void WhileThePlayerToFollowIsGoneOnlyAttackersAreFought(bool hasAggroed, bool expected)
        {
            config.FollowedPlayer = "Somebody";
            config.WanderDistance = 10;
            config.AggroFilter = true;
            mob.HasAggroed = hasAggroed;

            Assert.Equal(expected, sut.MobFilter(api, mob, config));
        }

        [Fact]
        public void Filter_WanderDistance()
        {
            config.WanderDistance = 1;
            mob.Position = new Position() { X = 1, Z = 1 };
            config.Route.Waypoints.Add(new Position(){ X = 3, Z = 3 });
            Assert.False(sut.MobFilter(api, mob, config));
        }

        [Fact]
        public void Filter_HeightThreshold()
        {
            mob.YDifference = 10;
            config.HeightThreshold = 5;
            Assert.False(sut.MobFilter(api, mob, config));
        }

        [Fact]
        public void Filter_IgnoredMobs()
        {
            mob.Name = "Ignored";
            config.IgnoredMobs.Add("Ignored");
            Assert.False(sut.MobFilter(api, mob, config));
        }

        [Fact]
        public void InvalidPatternsDoNotFail()
        {
            mob.Name = "Mandragora";
            config.UnclaimedFilter = true;
            config.IgnoredMobs.Add("Goblin (");
            Assert.True(sut.MobFilter(api, mob, config));

            config.TargetedMobs.Add("Bee [");
            Assert.False(sut.MobFilter(api, mob, config));
        }

        [Fact]
        public void Filter_AggroFilter()
        {
            MakeMobInvalid();
            mob.HasAggroed = false;
            config.AggroFilter = true;
            Assert.False(sut.MobFilter(api, mob, config));
        }

        [Fact]
        public void Filter_TargetedMobs()
        {

        }

        [Fact]
        public void Filter_PartyFilter()
        {

        }

        [Fact]
        public void Filter_UnclaimedFilter()
        {

        }

        [Fact]
        public void Filter_ClaimedFilter()
        {

        }

        [Fact]
        public void Filter_ClaimID_OurClaim()
        {
            mob.ClaimedId = 5000;
            mockApi.PartyMember[0].ServerID = 10000;
            Assert.False(sut.MobFilter(api, mob, config));
        }


        private void MakeMobInvalid()
        {
            config.TargetedMobs.Add("Targeted");
            mob.Name = "Mandragora";
        }

        private static MockUnit FindBasicMob()
        {
            var mob = new MockUnit()
            {
                IsActive = true,
                ClaimedId = 0,
                IsRendered = true,
                NpcType = NpcType.Mob,
                IsPet = false,
            };
            return mob;
        }

        private static IMemoryAPI FindMemoryApi()
        {
            return new MockEliteAPI().AsMemoryApi();
        }
    }
}
