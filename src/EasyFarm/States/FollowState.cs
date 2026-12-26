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

namespace EasyFarm.States
{
    /// <summary>
    ///     Walks after the player chosen in the Follow tab.
    /// </summary>
    public class FollowState : AgentState
    {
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

            // If no player is nearby, return. 
            if (player == null)
            {
                ReportMissing(name);
                return false;
            }

            _missingPlayer = null;
            var distance = DistanceTo(player);
            Report("following", name, $"Following {name}, who is {distance:0} yalms away");

            // If we're already close, no action needed. 
            return distance > Config.FollowDistance;
        }

        public override void Run()
        {
            // Get the player specified in user settings. 
            var player = UnitService.GetUnitToFollow(Config.FollowedPlayer);

            // The player may have left since the check.
            if (player == null) return;

            // Follow the player. 
            EliteApi.Navigator.DistanceTolerance = Config.FollowDistance;
            EliteApi.Navigator.GotoNPC(player.Id, Config.IsObjectAvoidanceEnabled);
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

        private void ReportMissing(string name)
        {
            if (_missingPlayer != name)
            {
                _missingPlayer = name;
                _missingSince = DateTime.Now;
            }

            if (DateTime.Now - _missingSince < MissingDelay) return;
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
