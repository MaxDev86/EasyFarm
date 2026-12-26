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
using MemoryAPI;
using System;
using System.Collections.Generic;
using System.Linq;
using EasyFarm.UserSettings;
using MemoryAPI.Memory;
using MemoryAPI.Navigation;

namespace EasyFarm.Classes
{
    public interface IUnitFilters
    {
        /// <summary>
        /// Returns true if a mob is attackable by the player based on the various settings in the
        /// Config class.
        /// </summary>
        /// <param name="fface"></param>
        /// <param name="mob"></param>
        /// <param name="config"></param>
        /// <returns></returns>
        bool MobFilter(IMemoryAPI fface, IUnit mob, IConfig config);
    }

    /// <summary>
    /// Helper functions for filtering units.
    /// </summary>
    public class UnitFilters : IUnitFilters
    {
        private readonly Func<long> _clock;
        private IMemoryAPI _followedIn;
        private string _followedName;
        private IUnit _followedPlayer;
        private long _followedUntil;

        public UnitFilters() : this(() => Environment.TickCount64)
        {
        }

        /// <param name="clock">The current time in milliseconds.</param>
        public UnitFilters(Func<long> clock)
        {
            _clock = clock;
        }

        #region MOBFilter

        /// <summary>
        /// Returns true if a mob is attackable by the player based on the various settings in the
        /// Config class.
        /// </summary>
        /// <param name="fface"></param>
        /// <param name="mob"></param>
        /// <param name="config"></param>
        /// <returns></returns>
        public bool MobFilter(IMemoryAPI fface, IUnit mob, IConfig config)
        {
            // Function to use to filter surrounding mobs by. General Mob Filtering Criteria
            if (fface == null) return false;
            if (mob == null) return false;

            // Mob not active
            if (!mob.IsActive) return false;

            // INFO: fixes trying to attack dead mob problem. Mob is dead
            if (mob.IsDead) return false;

            // Mob not rendered on screen.
            if (!mob.IsRendered) return false;

            // Type is not mob
            if (!mob.NpcType.Equals(NpcType.Mob)) return false;

            // Mob is out of range
            if (!(mob.Distance < config.DetectionDistance)) return false;

            if (mob.IsPet) return false;

            // While following somebody, their surroundings count instead of the route's.
            if (!string.IsNullOrWhiteSpace(config.FollowedPlayer))
            {
                if (!IsNearFollowedPlayer(fface, mob, config)) return false;
            }
            // If any unit is within the wander distance then the
            else if (config.Route.Waypoints.Any())
            {
                if (!(config.Route.Waypoints.Any(waypoint => Distance(mob, waypoint) <= config.WanderDistance))) return false;
            }

            // Mob too high out of reach.
            if (mob.YDifference > config.HeightThreshold) return false;

            // User Specific Filtering

            // Performs a case insensitve match on the mob's name. If any part of the mob's name is
            // in the ignored list, we will not attack it.
            if (MatchAny(mob.Name, config.IgnoredMobs)) return false;

            // Kill aggro if aggro's checked regardless of target's list but follows the ignored list.
            if (mob.HasAggroed && config.AggroFilter) return true;

            // There is a target's list but the mob is not on it.
            if (!MatchAny(mob.Name, config.TargetedMobs) &&
                config.TargetedMobs.Any())
                return false;

            // Mob on our targets list or not on our ignore list.

            // Kill the creature if it has aggroed and aggro is checked.
            if (mob.HasAggroed && config.AggroFilter) return true;

            // Kill the creature if it is claimed by party and party is checked.
            if (mob.PartyClaim && config.PartyFilter) return true;

            // Kill the creature if it's not claimed and unclaimed is checked.
            if (!mob.IsClaimed && config.UnclaimedFilter) return true;

            // Kill the creature if it's claimed and we we don't have claim but
            // claim is checked.
            //FIX: Temporary fix until player.serverid is fixed.
            if (mob.IsClaimed && config.ClaimedFilter) return true;

            // Kill only mobs that we have claim on. 
            return mob.ClaimedId == fface.PartyMember[0].ServerID;
        }

        /// <summary>
        /// Whether fighting the monster keeps the character near the followed player. One that already fights the
        /// character always passes: it would come after the character anyway. A claim alone is not enough, because
        /// the monster may be idle.
        /// </summary>
        private bool IsNearFollowedPlayer(IMemoryAPI fface, IUnit mob, IConfig config)
        {
            if (mob.HasAggroed) return true;

            // Without the player there is nothing to stay near to; wait for them instead of wandering off.
            var player = FindFollowedPlayer(fface, config.FollowedPlayer);
            if (player == null) return false;

            return Distance(mob, new Position { X = player.PosX, Z = player.PosZ }) <= config.WanderDistance;
        }

        /// <summary>
        /// Searches all units only once for a whole round of monsters, also when the player is not there. The result
        /// is kept no longer than the entities themselves are. A player who left meanwhile is searched for again.
        /// </summary>
        private IUnit FindFollowedPlayer(IMemoryAPI fface, string name)
        {
            var now = _clock();
            var units = new UnitService(fface);
            var isKnown = now < _followedUntil && ReferenceEquals(fface, _followedIn) && name == _followedName;
            if (isKnown && (_followedPlayer == null || units.IsUnitToFollow(_followedPlayer, name))) return _followedPlayer;

            _followedPlayer = units.GetUnitToFollow(name);
            _followedIn = fface;
            _followedName = name;
            _followedUntil = now + EntityCache.LifetimeMilliseconds;
            return _followedPlayer;
        }

        /// <summary>
        /// Return the 2-D distance between the unit and a position. 
        /// </summary>
        /// <param name="mob"></param>
        /// <param name="waypoint"></param>
        /// <returns></returns>
        private double Distance(IUnit mob, Position waypoint)
        {
            return Math.Sqrt(Math.Pow(waypoint.X - mob.PosX, 2) + Math.Pow(waypoint.Z - mob.PosZ, 2));
        }

        /// <summary>
        /// Check multiple patterns for a match.
        /// </summary>
        /// <param name="input"></param>
        /// <param name="patterns"></param>
        /// <returns></returns>
        private bool MatchAny(string input, IList<string> patterns)
        {
            return patterns.Any(pattern => TextPattern.IsMatch(input, pattern));
        }

        #endregion MOBFilter
    }
}