using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using EasyFarm.Classes;
using EasyFarm.States;
using EasyFarm.Tests.TestTypes;
using EasyFarm.Tests.TestTypes.Mocks;
using EasyFarm.UserSettings;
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
        public void StartingTheBotReportsAgainAndKeepsThePath()
        {
            UseTrail();
            LeadTo(20, 10);
            _memory.FollowReport = "following:somebody";

            new StartEngineState(_memory).Check();

            Assert.Null(_memory.FollowReport);
            Assert.Equal(1, _memory.Trail.Count);
        }

        /// <summary>The leader runs around a corner. The straight line to them would lead through it.</summary>
        [Fact]
        public void TheCharacterTakesTheSamePathAsThePlayer()
        {
            UseTrail();
            for (var x = 11; x <= 30; x++) LeadTo(x, 10);
            for (var z = 11; z <= 30; z++) LeadTo(30, z);
            var walked = Walk(speed: 0.5f);

            for (var pass = 0; pass < 200 && _sut.Check(); pass++) _sut.Run();

            Assert.False(_sut.Check());
            _sut.Exit(); // As the state machine does; the last turn may have ended while running.
            Assert.False(MockEliteAPI.Navigator.IsRunning);
            Assert.All(walked, x => Assert.True(x.Z < 11.5 || x.X > 28.5, $"{x.X} {x.Z}"));
            Assert.InRange(walked[walked.Count - 1].Z, 24, 26); // The follow distance is kept.
            Assert.DoesNotContain(PlayerSlot, MockEliteAPI.Navigator.Destinations);
        }

        [Fact]
        public void TheCharacterWalksToWhereThePlayerWasLastSeen()
        {
            UseTrail();
            for (var x = 11; x <= 20; x++) LeadTo(x, 10);
            var walked = Walk(speed: 0.5f);
            MockEliteAPI.NPC.Entities[PlayerSlot].IsRendered = false;

            Assert.True(_sut.Check());
            Assert.Equal("last seen:somebody", _memory.FollowReport);
            for (var pass = 0; pass < 100 && _sut.Check(); pass++) _sut.Run();

            Assert.False(_sut.Check());
            Assert.Equal("missing:somebody", _memory.FollowReport);
            Assert.InRange(walked[walked.Count - 1].X, 19, 20);
            Assert.False(MockEliteAPI.Navigator.IsRunning);
        }

        [Fact]
        public void TheCharacterRunsOnWhereThePlayerRanAcrossAZoneLine()
        {
            UseTrail();
            for (var x = 11; x <= 20; x++) LeadTo(x, 10);
            MockEliteAPI.NPC.Entities[PlayerSlot].IsRendered = false;
            _memory.Trail.Record();
            Walk(speed: 0.5f);
            var walk = MockEliteAPI.Navigator.OnGotoWaypoint;
            MockEliteAPI.Navigator.OnGotoWaypoint = position =>
            {
                walk(position);
                if (MockEliteAPI.Player.Position.X > 25) MockEliteAPI.Player.Zone = (Zone)2;
            };

            for (var pass = 0; pass < 100 && _sut.Check(); pass++)
            {
                _sut.Run();
            }

            // It stops as soon as it is in the other zone.
            Assert.False(_sut.Check());
            Assert.Equal((Zone)2, MockEliteAPI.Player.Zone);
            Assert.InRange(MockEliteAPI.Player.Position.X, 25, 26);
            Assert.False(MockEliteAPI.Navigator.IsRunning);
        }

        [Fact]
        public void RunningOnIsReported()
        {
            UseTrail();
            LeadTo(8, 10);
            LeadTo(10, 10);
            MockEliteAPI.NPC.Entities[PlayerSlot].IsRendered = false;
            _memory.Trail.Record();

            Assert.True(_sut.Check());
            Assert.Equal("running on:somebody", _memory.FollowReport);
        }

        [Fact]
        public void ACharacterWhoIsStuckAvoidsObstaclesAndSkipsAhead()
        {
            UseTrail();
            for (var x = 12; x <= 30; x++) LeadTo(x, 10);
            _sut.WalkTime = TimeSpan.Zero;
            MockConfig.IsObjectAvoidanceEnabled = true;

            _sut.Run();
            Assert.False(MockEliteAPI.Navigator.IsAvoidingObstacles);
            var count = _memory.Trail.Count;
            _sut.Run();

            Assert.True(MockEliteAPI.Navigator.IsAvoidingObstacles);
            Assert.False(MockEliteAPI.Navigator.IsRunning);
            Assert.Equal(count - 3, _memory.Trail.Count);
            Assert.Equal(new[] { 12f, 15f }, MockEliteAPI.Navigator.Destinations.Cast<Position>().Select(x => x.X));
        }

        /// <summary>A point that is not reached must not hold up the other states.</summary>
        [Fact]
        public void EachWalkGetsOnlyTheTimeThatIsLeft()
        {
            UseTrail();
            LeadTo(40, 10);
            _sut.WalkTime = TimeSpan.FromMilliseconds(200);
            MockEliteAPI.Navigator.OnGotoWaypoint = _ => Thread.Sleep(80);

            _sut.Run();

            var limits = MockEliteAPI.Navigator.TimeLimits;
            Assert.True(limits.Count > 1);
            Assert.All(limits, x => Assert.True(x <= _sut.WalkTime));
            Assert.Equal(limits.OrderByDescending(x => x), limits);
            Assert.True(limits[1] < TimeSpan.FromMilliseconds(130));
        }

        [Fact]
        public void WalkingStraightToThePlayerGetsOnlyTheTimeThatIsLeft()
        {
            UseTrail();
            LeadTo(40, 10);
            _sut.WalkTime = TimeSpan.FromMilliseconds(500);
            MockEliteAPI.Navigator.OnGotoWaypoint = _ =>
            {
                Thread.Sleep(80);
                _memory.Trail.Clear();
            };

            _sut.Run();

            Assert.Equal(PlayerSlot, MockEliteAPI.Navigator.Destinations.Last());
            Assert.Equal(2, MockEliteAPI.Navigator.TimeLimits.Count);
            Assert.True(MockEliteAPI.Navigator.TimeLimits[1] < TimeSpan.FromMilliseconds(430));
        }

        [Fact]
        public void TheKeysAreReleasedWhenFollowingEnds()
        {
            MockEliteAPI.Navigator.IsRunning = true;

            _sut.Exit();

            Assert.False(MockEliteAPI.Navigator.IsRunning);
        }

        [Fact]
        public void AWalkAroundTheCharacterIsNotRepeated()
        {
            UseTrail();
            for (var x = 8; x <= 12; x++)
            {
                for (var z = 0; z <= 4; z++) LeadTo(x, x % 2 == 0 ? 8 + z : 12 - z);
            }

            Assert.False(_sut.Check());
            Assert.Equal(0, _memory.Trail.Count);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TheEngineRecordsTheTrailThatIsWalked(bool isMachineGiven)
        {
            var memory = MockEliteAPI.AsMemoryApi();
            var engine = isMachineGiven
                ? new GameEngine(memory, new FiniteStateMachine(memory))
                : new GameEngine(memory);

            var recorded = Get(Get(engine, "_playerMonitor"), "_trail");
            var states = (List<IState>)Get(Get(engine, "_stateMachine"), "_states");

            Assert.NotNull(recorded);
            Assert.Same(recorded, states.OfType<FollowState>().Single().Memory.Trail);
        }

        [Fact]
        public void ThePathIsRecordedBeforeTheStartAndDuringAPause()
        {
            var previous = Config.Instance;
            var memory = MockEliteAPI.AsMemoryApi();
            var machine = new FiniteStateMachine(memory);
            var engine = new GameEngine(memory, machine);
            try
            {
                Config.Instance = Config.CreateDefault();
                Config.Instance.FollowedPlayer = "Somebody";

                // Nobody walks the path, so that all of it can be counted.
                ((List<IState>)Get(machine, "_states")).RemoveAll(x => !(x is StartEngineState));
                AddPlayer(20);

                engine.Watch();
                Assert.True(SpinWait.SpinUntil(() => machine.Trail.Count == 1, 5000));

                Assert.True(engine.Start());
                AddPlayer(22);
                Assert.True(SpinWait.SpinUntil(() => machine.Trail.Count == 2, 5000));

                Assert.True(engine.Stop());
                Assert.True(engine.HasStopped);
                AddPlayer(24);
                Assert.True(SpinWait.SpinUntil(() => machine.Trail.Count == 3, 5000));

                Assert.True(engine.Close());
                AddPlayer(26);
                Thread.Sleep(300);
                Assert.Equal(3, machine.Trail.Count);
            }
            finally
            {
                engine.Close();
                Config.Instance = previous;
            }
        }

        private static object Get(object owner, string field)
        {
            return owner.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(owner);
        }

        private void UseTrail()
        {
            _memory.Trail = new LeaderTrail(MockEliteAPI.AsMemoryApi(), () => MockConfig.FollowedPlayer);
        }

        private void LeadTo(float x, float z)
        {
            AddPlayer(x, z);
            _memory.Trail.Record();
        }

        /// <summary>Lets the character move towards what it walks to, a step at a time.</summary>
        /// <returns>Everywhere it went.</returns>
        private List<Position> Walk(float speed)
        {
            var walked = new List<Position>();
            _sut.WalkTime = TimeSpan.FromMilliseconds(5);
            MockEliteAPI.Navigator.OnGotoWaypoint = target =>
            {
                var position = MockEliteAPI.Player.Position;
                var x = target.X - position.X;
                var z = target.Z - position.Z;
                var step = Math.Min(1, speed / Math.Sqrt(x * x + z * z));
                position = new Position { X = (float)(position.X + x * step), Z = (float)(position.Z + z * step) };
                MockEliteAPI.Player.Position = position;
                walked.Add(position);
            };
            return walked;
        }

        private void AddPlayer(float x, float z = 10)
        {
            MockEliteAPI.NPC.AddOrUpdateEntity(PlayerSlot, new MockNPC
            {
                Name = "Somebody", ServerID = 2, IsRendered = true, NPCType = NpcType.PC, PosX = x, PosZ = z,
                Position = new Position { X = x, Z = z }
            });
        }
    }
}
