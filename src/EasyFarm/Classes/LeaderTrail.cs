using System;
using System.Collections.Generic;
using System.Linq;
using EasyFarm.UserSettings;
using MemoryAPI;
using MemoryAPI.Navigation;

namespace EasyFarm.Classes
{
    /// <summary>
    /// The path the followed player took, which the character walks behind them. It leads around corners and
    /// obstacles where the straight line to the player does not.
    /// </summary>
    /// <remarks>
    /// Recorded on one thread, also during fights and casts, and walked on another.
    /// </remarks>
    public class LeaderTrail
    {
        /// <summary>The distance between two points, and how close to one the character has to get.</summary>
        public const double Spacing = 1;

        /// <summary>Nobody runs this far between two readings; the player was teleported.</summary>
        private const double JumpDistance = 10;

        /// <summary>Further than this from the next point, the character has left the trail.</summary>
        private const double OffTrailDistance = 3;

        /// <summary>Points on another floor are not reached by walking under or over them.</summary>
        private const double FloorHeight = 3;

        /// <summary>The character runs on this far, more or less, while the other states have their turn.</summary>
        private const double StraightDistance = 4;

        private const double StraightDeviation = 0.75;
        private const int MaximumPoints = 2000;
        private const long SearchInterval = 1000;

        private readonly IMemoryAPI _fface;
        private readonly Func<string> _findName;
        private readonly Func<long> _clock;
        private readonly object _lock = new object();
        private readonly List<Position> _points = new List<Position>();

        private IUnit _leader;
        private string _name;
        private Zone _zone;
        private long _searchedAt = long.MinValue / 2;

        /// <param name="fface"></param>
        /// <param name="findName">The player to follow; by default the one in the settings.</param>
        /// <param name="clock">The current time in milliseconds.</param>
        public LeaderTrail(IMemoryAPI fface, Func<string> findName = null, Func<long> clock = null)
        {
            _fface = fface;
            _findName = findName ?? (() => Config.Instance.FollowedPlayer);
            _clock = clock ?? (() => Environment.TickCount64);
        }

        /// <summary>The number of points that are still to be walked.</summary>
        public int Count
        {
            get { lock (_lock) return _points.Count; }
        }

        /// <summary>
        /// Adds where the player is now. Points stay when the player is out of sight, so that the character still
        /// walks to where they were last seen.
        /// </summary>
        public void Record()
        {
            var name = _findName()?.Trim();
            var zone = _fface.Player.Zone;
            if (name != _name || zone != _zone)
            {
                _name = name;
                _zone = zone;
                _leader = null;
                _searchedAt = long.MinValue / 2;
                Clear();
            }

            var leader = FindLeader(name);
            if (leader == null) return;

            var position = leader.Position;
            // Not placed on the map yet.
            if (position.X == 0 && position.Y == 0 && position.Z == 0) return;

            Add(position);
        }

        /// <summary>Forgets the path, for example because the character is with the player.</summary>
        public void Clear()
        {
            lock (_lock) _points.Clear();
        }

        /// <summary>Gives up on the next points, which the character does not get to.</summary>
        public void Skip(int count)
        {
            lock (_lock) _points.RemoveRange(0, Math.Min(count, _points.Count));
        }

        /// <summary>
        /// The point to walk to next, or null when the character is at the end. Points that were reached are dropped,
        /// and so are detours that lead back to where the character already is.
        /// </summary>
        public Position GetNextPosition(Position player)
        {
            lock (_lock)
            {
                var reached = _points.FindLastIndex(x => IsReached(player, x));
                _points.RemoveRange(0, reached + 1);

                // The next one counts whatever its height is, because walking brings the character no closer.
                while (_points.Count > 0 && Distance(player, _points[0]) <= Spacing) _points.RemoveAt(0);
                if (_points.Count == 0) return null;

                // A fight may have led the character away. Join the trail at the closest point.
                if (Distance(player, _points[0]) > OffTrailDistance)
                {
                    var closest = _points.IndexOf(_points.OrderBy(x => Distance3D(player, x)).First());
                    _points.RemoveRange(0, closest);
                }

                return _points[0];
            }
        }

        /// <summary>
        /// Whether the character can run on for a moment without being steered, and still stays on the trail.
        /// </summary>
        public bool IsStraightAhead(Position player)
        {
            lock (_lock)
            {
                if (_points.Count == 0) return false;

                var next = _points[0];
                var length = Distance(player, next);
                if (length == 0) return false;

                foreach (var point in _points)
                {
                    double x = point.X - player.X;
                    double z = point.Z - player.Z;
                    var along = (x * (next.X - player.X) + z * (next.Z - player.Z)) / length;
                    var beside = Math.Abs(x * (next.Z - player.Z) - z * (next.X - player.X)) / length;
                    if (along < 0 || beside > StraightDeviation) return false;
                    if (along >= StraightDistance) return true;
                }

                // The trail ends before that.
                return false;
            }
        }

        private void Add(Position position)
        {
            lock (_lock)
            {
                if (_points.Count > 0)
                {
                    var distance = Distance3D(position, _points[_points.Count - 1]);
                    if (distance < Spacing) return;
                    if (distance > JumpDistance) _points.Clear();
                }

                _points.Add(position);
                if (_points.Count > MaximumPoints) _points.RemoveAt(0);
            }
        }

        private IUnit FindLeader(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;

            var units = new UnitService(_fface);
            if (_leader != null)
            {
                // Snapshots are too old to tell where somebody who runs is.
                _fface.NPC.Refresh(_leader.Id);
                if (units.IsUnitToFollow(_leader, name)) return _leader;
                _leader = null;
            }

            // Going through all units takes a while, so not on every reading.
            var now = _clock();
            if (now - _searchedAt < SearchInterval) return null;

            _searchedAt = now;
            return _leader = units.GetUnitToFollow(name);
        }

        private static bool IsReached(Position player, Position point)
        {
            return Distance(player, point) <= Spacing && Math.Abs(player.Y - point.Y) < FloorHeight;
        }

        private static double Distance(Position one, Position other)
        {
            return Math.Sqrt(Math.Pow(one.X - other.X, 2) + Math.Pow(one.Z - other.Z, 2));
        }

        private static double Distance3D(Position one, Position other)
        {
            return Math.Sqrt(Math.Pow(Distance(one, other), 2) + Math.Pow(one.Y - other.Y, 2));
        }
    }
}
