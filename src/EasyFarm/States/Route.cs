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
using System.Collections.ObjectModel;
using System.Linq;
using MemoryAPI;
using MemoryAPI.Navigation;

namespace EasyFarm.States
{
    public class Route
    {
        /// <summary>
        ///     Further than this from the route, the player heads for the closest waypoint.
        /// </summary>
        private const double OffRouteDistance = 15;

        /// <summary>
        ///     Close enough to move on; wide enough that running past a waypoint does not turn the player around.
        /// </summary>
        private const double ReachedDistance = 5;

        private const double MinimumProgress = 1;

        private int _position;
        private Position _legStart;
        private Position _target;
        private double _targetDistance;

        public bool StraightRoute = true;
        public ObservableCollection<Position> Waypoints = new ObservableCollection<Position>();
        public Zone Zone { get; set; }

        public bool IsPathSet => Waypoints.Any();

        /// <summary>
        ///     Provides the waypoint to walk to: the current one while the player is still getting closer
        ///     to it, or else the one after it. None when the route is empty.
        /// </summary>
        public Position GetNextPosition(Position playerPosition)
        {
            // A copy, because the route can be cleared in the UI meanwhile.
            var positions = Waypoints.ToList();
            if (positions.Count == 0) return null;

            if (!IsApproachingTarget(playerPosition, positions))
            {
                _legStart = _target;
                _target = Advance(positions);
            }

            // Waypoints can be far apart, like the ends of a circular route, so the distance
            // to the target alone does not tell that the player has left the route.
            if (Distance(playerPosition, _target) > OffRouteDistance &&
                (_legStart == null || DistanceToLeg(playerPosition, _legStart, _target) > OffRouteDistance))
            {
                _target = positions.OrderBy(x => Distance(playerPosition, x)).First();
                _position = positions.IndexOf(_target) + 1;
                _legStart = null;
            }

            _targetDistance = Distance(playerPosition, _target);

            return _target;
        }

        /// <summary>
        ///     The navigator gives up on a waypoint after a few seconds, which is too short for long legs.
        ///     A player who got no closer is stuck, and moves on to the next waypoint instead.
        /// </summary>
        private bool IsApproachingTarget(Position playerPosition, List<Position> positions)
        {
            if (_target == null || !positions.Contains(_target)) return false;

            var distance = Distance(playerPosition, _target);
            return distance > ReachedDistance && distance < _targetDistance - MinimumProgress;
        }

        private Position Advance(List<Position> positions)
        {
            if (_position >= positions.Count)
            {
                if (StraightRoute)
                {
                    Waypoints = new ObservableCollection<Position>(Waypoints.Reverse());
                    positions.Reverse();
                }

                _position = 0;
            }

            return positions[_position++];
        }

        /// <summary>
        ///     The distance to the closest point on the line between two waypoints.
        /// </summary>
        private double DistanceToLeg(Position position, Position start, Position end)
        {
            double x = end.X - start.X;
            double z = end.Z - start.Z;
            var lengthSquared = x * x + z * z;
            if (lengthSquared == 0) return Distance(position, start);

            var along = ((position.X - start.X) * x + (position.Z - start.Z) * z) / lengthSquared;
            along = Math.Max(0, Math.Min(1, along));

            return Math.Sqrt(
                Math.Pow(position.X - (start.X + along * x), 2) +
                Math.Pow(position.Z - (start.Z + along * z), 2));
        }

        private double Distance(Position one, Position other)
        {
            return Math.Sqrt(Math.Pow(one.X - other.X, 2) + Math.Pow(one.Z - other.Z, 2));
        }

        public void Reset()
        {
            Waypoints.Clear();
            Zone = Zone.Unknown;
            _position = 0;
            _legStart = null;
            _target = null;
        }

        public bool IsWithinDistance(Position position, double distance)
        {
            return Waypoints.Any(x => Distance(position, x) <= distance);
        }

        public bool IsPathUnreachable(IMemoryAPI fface)
        {
            return Zone == fface.Player.Zone && IsWithinDistance(fface.Player.Position, 20);
        }
    }
}