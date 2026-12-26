using EasyFarm.Classes;
using EasyFarm.States;
using EasyFarm.Tests.TestTypes;
using EasyFarm.Tests.TestTypes.Mocks;
using MemoryAPI.Navigation;
using MemoryAPI.Windower;
using Xunit;
using AbilityType = EasyFarm.Parsing.AbilityType;
using Keys = FFXI.Memory.Keys;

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

        [Theory]
        [InlineData(AbilityType.Jobability)] // The second action is not used any more.
        [InlineData(AbilityType.Magic)] // A spell that does not start is not tried again either.
        public void NothingIsUsedOnAMonsterThatTookTheTargetsPlaceWithinRange(AbilityType type)
        {
            var target = (MockUnit)FindUnit();
            target.ServerId = 1;
            var actions = new[] { FindAbility(), FindAbility() };
            foreach (var action in actions)
            {
                action.AbilityType = type;
                action.Distance = 20;
            }

            var windower = new ReplacingWindower(target);
            var memory = new MockEliteAPIAdapter(MockEliteAPI) { Windower = windower };

            new Executor(memory).UseTargetedActions(actions, target);

            Assert.Equal(1, windower.CommandCount);
            Assert.Empty(MockEliteAPI.Navigator.Destinations);
        }

        /// <summary>Another monster takes the target's place as soon as something is used on it.</summary>
        private class ReplacingWindower : IWindowerTools
        {
            private readonly MockUnit _target;

            public ReplacingWindower(MockUnit target)
            {
                _target = target;
            }

            public int CommandCount { get; private set; }

            public void SendString(string text)
            {
                if (!text.StartsWith("/valid")) return;
                CommandCount++;
                _target.ServerId = 2;
            }

            public void SendKeyPress(Keys key)
            {
            }
        }
    }
}
