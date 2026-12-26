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
using EasyFarm.Classes;
using EasyFarm.UserSettings;
using EasyFarm.ViewModels;
using MemoryAPI;
using MemoryAPI.Navigation;

namespace EasyFarm.States
{
    /// <summary>
    ///     Walks after the player chosen in the Follow tab, on the path they took.
    /// </summary>
    public class FollowState : AgentState
    {
        /// <summary>How many points of the trail are given up when the character got stuck.</summary>
        private const int SkippedPoints = 3;

        private bool _isStuck;
        private string _missingPlayer;
        private DateTime _missingSince;

        public FollowState(StateMemory memory) : base(memory)
        {
        }

        /// <summary>
        ///     How long the player has to be gone before the Log tab says so. Shorter gaps are normal, and the name
        ///     may still be being typed.
        /// </summary>
        public TimeSpan MissingDelay { get; set; } = TimeSpan.FromSeconds(3);

        /// <summary>
        ///     How long to walk before the other states have their turn, for example to react to a monster.
        /// </summary>
        public TimeSpan WalkTime { get; set; } = TimeSpan.FromSeconds(2);

        public override void Enter()
        {
            // Stand up from resting. 
            if (EliteApi.Player.Status == Status.Healing) Player.Stand(EliteApi);

            // Disengage an invalid target. 
            if (EliteApi.Player.Status == Status.Fighting) Player.Disengage(EliteApi);
        }

        public override bool Check()
        {
            // Avoid following empty units. 
            if (string.IsNullOrWhiteSpace(Config.FollowedPlayer))
            {
                // Start afresh, even if the same name is entered again.
                _missingPlayer = null;
                if (Memory.FollowReport != null) Report("nobody", string.Empty, "No longer following anyone");
                return false;
            }

            // Do not follow during fighting. 
            if (IsFighting) return false;

            var name = Config.FollowedPlayer.Trim();

            // Do not follow when resting. 
            if (new RestState(Memory).Check())
            {
                Report("resting", name, $"Resting before following {name}");
                return false;
            }

            // Get the player specified in user settings. 
            var player = UnitService.GetUnitToFollow(name);

            // If no player is nearby, walk to where they were last seen. 
            if (player == null)
            {
                var isTrailLeft = Memory.Trail.GetNextPosition(EliteApi.Player.Position) != null;
                ReportMissing(name, isTrailLeft);
                return isTrailLeft;
            }

            _missingPlayer = null;
            var distance = DistanceTo(player);
            Report("following", name, $"Following {name}, who is {distance:0} yalms away");

            // If we're already close, no action needed. 
            if (distance > Config.FollowDistance) return true;

            // Do not repeat a walk around the character.
            if (Memory.Trail.IsDetour(Config.FollowDistance)) Memory.Trail.Clear();
            return false;
        }

        public override void Run()
        {
            var start = EliteApi.Player.Position;
            var end = DateTime.Now + WalkTime;
            do
            {
                var player = UnitService.GetUnitToFollow(Config.FollowedPlayer);
                if (player != null && DistanceTo(player) <= Config.FollowDistance)
                {
                    EliteApi.Navigator.Reset();
                    return;
                }

                var position = EliteApi.Player.Position;
                var next = Memory.Trail.GetNextPosition(position);
                if (next == null)
                {
                    WalkStraightTo(player, end);
                    return;
                }

                // Points are reached regardless of small differences in height. Avoiding obstacles takes long
                // looks for whether the character moves, which would make it run past the points.
                EliteApi.Navigator.DistanceTolerance = LeaderTrail.Spacing;
                EliteApi.Navigator.GotoWaypoint(
                    new Position { X = next.X, Y = position.Y, Z = next.Z },
                    _isStuck && Config.IsObjectAvoidanceEnabled,
                    keepRunning: true,
                    timeLimit: end - DateTime.Now);
            } while (DateTime.Now < end);

            var current = EliteApi.Player.Position;
            _isStuck = Math.Abs(current.X - start.X) + Math.Abs(current.Z - start.Z) < 1;
            if (_isStuck) Memory.Trail.Skip(SkippedPoints);

            // Running on would lead off the trail at a corner, and past its end.
            if (_isStuck || !Memory.Trail.IsStraightAhead(current)) EliteApi.Navigator.Reset();
        }

        public override void Exit()
        {
            EliteApi.Navigator.Reset();
        }

        /// <param name="player">Null when they are out of sight, and nothing is left to walk.</param>
        /// <param name="end">When to stop walking, even if they were not reached.</param>
        private void WalkStraightTo(IUnit player, DateTime end)
        {
            if (player == null)
            {
                EliteApi.Navigator.Reset();
                return;
            }

            EliteApi.Navigator.DistanceTolerance = Config.FollowDistance;
            EliteApi.Navigator.GotoNPC(player.Id, Config.IsObjectAvoidanceEnabled, end - DateTime.Now);
        }

        /// <summary>
        ///     Measured the way the navigator does, so that both agree on whether there is anything to walk.
        /// </summary>
        private double DistanceTo(IUnit unit)
        {
            var position = EliteApi.Player.Position;

            return Math.Sqrt(
                Math.Pow(unit.PosX - position.X, 2) +
                Math.Pow(unit.PosY - position.Y, 2) +
                Math.Pow(unit.PosZ - position.Z, 2));
        }

        private void ReportMissing(string name, bool isTrailLeft)
        {
            if (_missingPlayer != name)
            {
                _missingPlayer = name;
                _missingSince = DateTime.Now;
            }

            if (isTrailLeft && Memory.Trail.IsRunningOn)
            {
                Report("running on", name, $"{name} disappeared while running; running on after them");
                return;
            }

            if (DateTime.Now - _missingSince < MissingDelay) return;
            if (isTrailLeft)
            {
                Report("last seen", name, $"{name} is out of sight; walking to where they were last seen");
                return;
            }

            Report("missing", name, $"Cannot follow {name}: no such player nearby. Waiting for them.");
        }

        /// <summary>
        ///     Tells in the Log tab what is being done about following, but only when that changes.
        /// </summary>
        private void Report(string activity, string name, string message)
        {
            var report = activity + ":" + name;
            if (Memory.FollowReport == report) return;

            Memory.FollowReport = report;
            LogViewModel.Write(message);
        }
    }
}
