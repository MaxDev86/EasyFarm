using EasyFarm.Classes;
using EasyFarm.States;
using EasyFarm.Tests.TestTypes;
using EasyFarm.Tests.TestTypes.Mocks;
using MemoryAPI.Navigation;
using Xunit;

namespace EasyFarm.Tests.States
{
    public class MovementStateTests : AbstractTestBase
    {
        [Fact]
        public void ARouteClearedAfterTheCheckIsNotWalked()
        {
            MockEliteAPI.Player.Position = new Position();
            var sut = new TravelState(CreateStateMemory());

            sut.Run();
            Assert.Empty(MockEliteAPI.Navigator.Destinations);

            var waypoint = new Position { X = 1, Z = 1 };
            MockConfig.Route.Waypoints.Add(waypoint);
            sut.Run();
            Assert.Equal(new object[] { waypoint }, MockEliteAPI.Navigator.Destinations);
        }

        [Fact]
        public void APlayerWhoLeftAfterTheCheckIsNotFollowed()
        {
            MockConfig.FollowedPlayer = "Somebody";

            new FollowState(CreateStateMemory()).Run();

            Assert.Empty(MockEliteAPI.Navigator.Destinations);
        }

        [Theory]
        [InlineData(false, false, 1)]
        [InlineData(true, false, 0)]
        [InlineData(false, true, 0)]
        public void AMonsterThatDisappearedOnTheWayIsNotAttacked(bool isDead, bool isReplaced, int turns)
        {
            var target = (MockUnit)FindUnit();
            var memory = CreateStateMemory();
            memory.Target = target;
            MockConfig.IsApproachEnabled = true;
            MockEliteAPI.Target.SetNPCTarget(target.Id);
            MockEliteAPI.Navigator.OnGotoNPC = () => target.IsDead = isDead;
            MockEliteAPI.Navigator.IsUnitReplaced = isReplaced;

            new ApproachState(memory).Run();

            Assert.Equal(new object[] { target.Id }, MockEliteAPI.Navigator.Destinations);
            Assert.Equal(turns, MockEliteAPI.Navigator.TurnCount);
        }

        [Theory]
        [InlineData(true, false)]
        [InlineData(false, true)]
        public void AnActionIsNotUsedOnAMonsterThatDisappearedOnTheWay(bool isDead, bool isReplaced)
        {
            var target = (MockUnit)FindUnit();
            target.Distance = 40;
            var action = FindAbility();
            action.Distance = 20;
            MockEliteAPI.Navigator.OnGotoNPC = () => target.IsDead = isDead;
            MockEliteAPI.Navigator.IsUnitReplaced = isReplaced;

            new Executor(MockEliteAPI.AsMemoryApi()).UseTargetedActions(new[] { action }, target);

            Assert.Equal(0, MockEliteAPI.Navigator.TurnCount);
            Assert.Equal(0, action.Usages);
        }
    }
}
