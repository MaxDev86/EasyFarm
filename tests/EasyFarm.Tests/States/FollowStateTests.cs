using System;
using System.Threading;
using EasyFarm.States;
using EasyFarm.Tests.TestTypes;
using EasyFarm.Tests.TestTypes.Mocks;
using MemoryAPI;
using MemoryAPI.Navigation;
using Xunit;

namespace EasyFarm.Tests.States
{
    public class FollowStateTests : AbstractTestBase
    {
        private const int PlayerSlot = 1100;

        private readonly StateMemory _memory;
        private readonly FollowState _sut;

        public FollowStateTests()
        {
            MockEliteAPI.Player.Position = new Position { X = 10, Y = 0, Z = 10 };
            MockEliteAPI.Player.HPPCurrent = 100;
            MockConfig.FollowedPlayer = "somebody ";
            MockConfig.FollowDistance = 5;
            _memory = CreateStateMemory();
            _sut = new FollowState(_memory) { MissingDelay = TimeSpan.Zero };
        }

        [Fact]
        public void APlayerWhoIsTooFarAwayIsFollowed()
        {
            // The game's own distance is not used: the navigator measures between the positions too.
            AddPlayer(x: 20);

            Assert.True(_sut.Check());
            _sut.Run();

            Assert.Equal(new object[] { PlayerSlot }, MockEliteAPI.Navigator.Destinations);
            Assert.Equal(5, MockEliteAPI.Navigator.DistanceTolerance);
            Assert.Equal("following:somebody", _memory.FollowReport);
        }

        [Fact]
        public void APlayerWhoIsCloseIsNotWalkedToButReported()
        {
            AddPlayer(x: 14);

            Assert.False(_sut.Check());
            Assert.Equal("following:somebody", _memory.FollowReport);
        }

        [Fact]
        public void NobodyIsFollowedDuringAFight()
        {
            AddPlayer(x: 20);
            _memory.IsFighting = true;

            Assert.False(_sut.Check());
        }

        [Fact]
        public void RestingComesFirstAndIsReported()
        {
            AddPlayer(x: 20);
            MockConfig.IsHealthEnabled = true;
            MockConfig.LowHealth = 50;
            MockEliteAPI.Player.HPPCurrent = 40;

            Assert.False(_sut.Check());
            Assert.Equal("resting:somebody", _memory.FollowReport);
        }

        [Fact]
        public void AMissingPlayerIsReportedOnlyAfterAWhile()
        {
            _sut.MissingDelay = TimeSpan.FromMinutes(1);
            Assert.False(_sut.Check());
            Assert.Null(_memory.FollowReport);

            _sut.MissingDelay = TimeSpan.Zero;
            Assert.False(_sut.Check());
            Assert.Equal("missing:somebody", _memory.FollowReport);

            AddPlayer(x: 20);
            Assert.True(_sut.Check());
            Assert.Equal("following:somebody", _memory.FollowReport);
        }

        [Fact]
        public void ClearingTheNameIsReportedAndStartsAfresh()
        {
            Assert.False(_sut.Check());
            Assert.Equal("missing:somebody", _memory.FollowReport);

            MockConfig.FollowedPlayer = "";
            Assert.False(_sut.Check());
            Assert.Equal("nobody:", _memory.FollowReport);

            // The delay counts from now on, not from when the player was missed before.
            Thread.Sleep(2000);
            _sut.MissingDelay = TimeSpan.FromSeconds(2);
            MockConfig.FollowedPlayer = "somebody";
            Assert.False(_sut.Check());
            Assert.Equal("nobody:", _memory.FollowReport);

            _sut.MissingDelay = TimeSpan.Zero;
            Assert.False(_sut.Check());
            Assert.Equal("missing:somebody", _memory.FollowReport);
        }

        [Theory]
        [InlineData("")]
        [InlineData("  ")]
        [InlineData(null)]
        public void NothingIsReportedWhenNobodyIsToBeFollowed(string name)
        {
            MockConfig.FollowedPlayer = name;

            Assert.False(_sut.Check());
            Assert.Null(_memory.FollowReport);
        }

        [Theory]
        [InlineData("", true)]
        [InlineData("Somebody", false)] // Also while waiting for a player who is not there.
        public void TheRouteIsNotWalkedWhileThereIsAPlayerToFollow(string name, bool expected)
        {
            MockConfig.FollowedPlayer = name;
            MockConfig.Route.Waypoints.Add(new Position { X = 1, Z = 1 });

            var memory = CreateStateMemory(targetValid: false);
            Assert.Equal(expected, new TravelState(memory).Check());
        }

        [Fact]
        public void StartingTheBotReportsAgain()
        {
            _memory.FollowReport = "following:somebody";

            new StartEngineState(_memory).Check();

            Assert.Null(_memory.FollowReport);
        }

        private void AddPlayer(float x)
        {
            MockEliteAPI.NPC.AddOrUpdateEntity(PlayerSlot, new MockNPC
            {
                Name = "Somebody", ServerID = 2, IsRendered = true, NPCType = NpcType.PC, PosX = x, PosZ = 10
            });
        }
    }
}
