using System.Linq;
using EasyFarm.Classes;
using EasyFarm.Tests.TestTypes.Mocks;
using MemoryAPI;
using Xunit;

namespace EasyFarm.Tests.Classes
{
    public class UnitServiceTests
    {
        /// <summary>
        /// The unit array used to be created once and kept reading the first character's client.
        /// </summary>
        [Fact]
        public void EachClientHasItsOwnUnits()
        {
            var first = new UnitService(CreateClientWithMob("Mandragora"));
            var second = new UnitService(CreateClientWithMob("Goblin"));

            Assert.Equal("Mandragora", Assert.Single(first.MobArray).Name);
            Assert.Equal("Goblin", Assert.Single(second.MobArray).Name);
        }

        [Fact]
        public void UnitsAreReusedForTheSameClient()
        {
            var client = CreateClientWithMob("Mandragora");
            Assert.Same(new UnitService(client).Units.First(), new UnitService(client).Units.First());
        }

        [Theory]
        [InlineData("Somebody", 7)]
        [InlineData(" somebody ", 7)]
        [InlineData("Some", null)]
        [InlineData("", null)]
        [InlineData(null, null)]
        [InlineData("Myself", null)]
        public void ThePlayerToFollowIsFoundByName(string name, int? expected)
        {
            var client = MockEliteAPI.Create();
            client.Player.ID = 1;
            client.NPC.AddOrUpdateEntity(3, CreatePlayer("Myself", 1));
            client.NPC.AddOrUpdateEntity(4, CreatePlayer("Somebody", 0)); // Has left.
            client.NPC.AddOrUpdateEntity(5, CreatePlayer("Somebody", 2, isRendered: false));
            client.NPC.AddOrUpdateEntity(6, new MockNPC { Name = "Somebody", ServerID = 3, IsRendered = true, NPCType = NpcType.NPC });
            client.NPC.AddOrUpdateEntity(7, CreatePlayer("Somebody", 2));

            Assert.Equal(expected, new UnitService(client.AsMemoryApi()).GetUnitToFollow(name)?.Id);
        }

        [Fact]
        public void APlayerWhoIsNoLongerShownIsNotFollowed()
        {
            var client = MockEliteAPI.Create();
            client.NPC.AddOrUpdateEntity(5, CreatePlayer("Somebody", 2, isRendered: false));

            Assert.Null(new UnitService(client.AsMemoryApi()).GetUnitToFollow("Somebody"));
        }

        [Theory]
        [InlineData(NpcType.NPC)]
        [InlineData(NpcType.Mob)]
        [InlineData(NpcType.InanimateObject)]
        public void OnlyPlayersAreFollowed(NpcType type)
        {
            var client = MockEliteAPI.Create();
            var unit = CreatePlayer("Somebody", 2);
            unit.NPCType = type;
            client.NPC.AddOrUpdateEntity(5, unit);

            Assert.Null(new UnitService(client.AsMemoryApi()).GetUnitToFollow("Somebody"));
        }

        private static MockNPC CreatePlayer(string name, int serverId, bool isRendered = true)
        {
            return new MockNPC { Name = name, ServerID = serverId, IsRendered = isRendered, NPCType = NpcType.PC };
        }

        private static IMemoryAPI CreateClientWithMob(string name)
        {
            var client = MockEliteAPI.Create();
            client.NPC.AddOrUpdateEntity(5, new MockNPC { Name = name, NPCType = NpcType.Mob });
            return client.AsMemoryApi();
        }
    }
}
