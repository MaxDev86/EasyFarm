using System;
using System.Collections.Generic;
using System.Linq;
using EasyFarm.States;
using MemoryAPI.Navigation;
using Xunit;

namespace EasyFarm.Tests.States
{
    public class RouteTests
    {
        /// <summary>
        /// A corridor whose ends are further apart than the distance at which the player counts as off the route.
        /// </summary>
        private static readonly Position[] Corridor =
        {
            At(100.736115f, -96.87828f),
            At(98.03979f, -102.669464f),
            At(99.904076f, -109.12909f),
            At(99.98286f, -116.18166f),
            At(99.983086f, -123.06942f),
            At(99.28046f, -123.40704f)
        };

        [Fact]
        public void CircularRouteReturnsToTheFirstWaypointFromADistantLastOne()
        {
            var sut = CreateRoute(false, Corridor);

            var visited = Walk(sut, Corridor[0], 13);

            Assert.Equal(new[] { 0, 1, 2, 3, 4, 5, 0, 1, 2, 3, 4, 5, 0 }, visited.Select(x => Array.IndexOf(Corridor, x)));
        }

        [Fact]
        public void StraightRouteWalksBackAndForth()
        {
            var sut = CreateRoute(true, Corridor);

            var visited = Walk(sut, Corridor[0], 13);

            Assert.Equal(new[] { 0, 1, 2, 3, 4, 5, 5, 4, 3, 2, 1, 0, 0 }, visited.Select(x => Array.IndexOf(Corridor, x)));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void WaypointsMayBeFarApart(bool isStraight)
        {
            var waypoints = new[] { At(0, 0), At(0, 40), At(40, 40) };
            var sut = CreateRoute(isStraight, waypoints);

            var visited = Walk(sut, waypoints[0], 3);

            Assert.Equal(waypoints, visited);
        }

        [Fact]
        public void ALongLegIsContinuedWhenItTakesMoreThanOneAttempt()
        {
            var waypoints = new[] { At(0, 0), At(0, 100), At(10, 100) };
            var sut = CreateRoute(false, waypoints);
            Walk(sut, waypoints[0], 1);

            Assert.Same(waypoints[1], sut.GetNextPosition(At(0, 0)));
            Assert.Same(waypoints[1], sut.GetNextPosition(At(0, 25)));
            Assert.Same(waypoints[1], sut.GetNextPosition(At(0, 50)));
            Assert.Same(waypoints[2], sut.GetNextPosition(At(0, 99)));
        }

        [Fact]
        public void AWaypointThatCannotBeReachedIsSkipped()
        {
            var waypoints = new[] { At(0, 0), At(0, 10), At(5, 10) };
            var sut = CreateRoute(false, waypoints);
            Walk(sut, waypoints[0], 1);

            Assert.Same(waypoints[1], sut.GetNextPosition(At(0, 0)));
            Assert.Same(waypoints[2], sut.GetNextPosition(At(0, 0)));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void APlayerFarFromTheRouteGoesToTheClosestWaypoint(bool isStraight)
        {
            var sut = CreateRoute(isStraight, Corridor);
            Walk(sut, Corridor[0], 2);

            Assert.Same(Corridor[4], sut.GetNextPosition(At(130, -123)));
        }

        [Fact]
        public void AnEmptyRouteHasNoNextPosition()
        {
            Assert.Null(new Route().GetNextPosition(At(0, 0)));

            var sut = CreateRoute(false, Corridor);
            Walk(sut, Corridor[0], 2);
            sut.Reset();
            Assert.Null(sut.GetNextPosition(At(0, 0)));
        }

        /// <summary>
        /// Reaches each waypoint in turn, as the player does when nothing gets in the way.
        /// </summary>
        private static List<Position> Walk(Route route, Position player, int count)
        {
            var visited = new List<Position>();
            for (var i = 0; i < count; i++)
            {
                player = route.GetNextPosition(player);
                visited.Add(player);
            }

            return visited;
        }

        private static Route CreateRoute(bool isStraight, params Position[] waypoints)
        {
            var route = new Route { StraightRoute = isStraight };
            foreach (var waypoint in waypoints) route.Waypoints.Add(waypoint);
            return route;
        }

        private static Position At(float x, float z) => new Position { X = x, Z = z };
    }
}
