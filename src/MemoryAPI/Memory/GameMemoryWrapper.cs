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
using System.Linq;
using System.Threading;
using FFXI.Memory;
using MemoryAPI.Chat;
using MemoryAPI.Navigation;
using MemoryAPI.Resources;
using MemoryAPI.Windower;

namespace MemoryAPI.Memory
{
    /// <summary>
    /// <see cref="IMemoryAPI"/> on top of FFXI.Memory for one attached game client.
    /// </summary>
    public sealed class GameMemoryWrapper : MemoryWrapper
    {
        private const int PartyMemberCount = 18;

        private readonly EliteAPI _eliteApi;
        private readonly ChatFeed _chatFeed;
        private readonly GameInput _input;

        public enum ViewMode
        {
            ThirdPerson = 0,
            FirstPerson
        }

        public GameMemoryWrapper(int pid)
        {
            var eliteApi = _eliteApi = new EliteAPI(pid);
            var entities = new EntityCache(eliteApi.Entity.GetStaticEntity);
            var input = _input = new GameInput(eliteApi.ThirdParty);
            input.Warning += OnWarning;

            Navigator = new NavigationTools(eliteApi, entities, input);
            NPC = new NpcTools(entities);
            PartyMember = new Dictionary<byte, IPartyMemberTools>();
            Player = new PlayerTools(eliteApi);
            Target = new TargetTools(eliteApi);
            Timer = new TimerTools(eliteApi);
            Windower = new WindowerTools(input);
            Chat = _chatFeed = new ChatFeed(input);
            _chatFeed.StatusChanged += OnChatStatusChanged;
            Resource = new ResourcesTools(eliteApi);

            for (byte i = 0; i < PartyMemberCount; i++)
            {
                PartyMember.Add(i, new PartyMemberTools(eliteApi, entities, i));
            }
        }

        public override void Connect()
        {
            StartupWarning = _chatFeed.Start();
        }

        public override void Dispose()
        {
            Navigator.Reset();
            _chatFeed.Dispose();
            _input.Dispose();
            _eliteApi.Dispose();
        }

        public class NavigationTools : INavigatorTools
        {
            private const double TooCloseDistance = 1.5;
            private static readonly TimeSpan DefaultTimeLimit = TimeSpan.FromSeconds(5);

            private readonly EliteAPI _api;
            private readonly EntityCache _entities;
            private readonly GameInput _input;

            public double DistanceTolerance { get; set; } = 3;

            public NavigationTools(EliteAPI api, EntityCache entities, GameInput input)
            {
                _api = api;
                _entities = entities;
                _input = input;
            }

            public void FaceHeading(Position position)
            {
                var player = _api.Entity.GetLocalPlayer();
                var heading = Helpers.HeadingTo(player.X, player.Z, position);
                SetHeading(heading);
            }

            private void SetHeading(float heading)
            {
                // Without control over the heading the character would run off in any direction.
                if (!_api.Entity.SetEntityHPosition(_api.Entity.LocalPlayerIndex, heading))
                    throw new GameStateUnavailableException("The character cannot be turned right now.");
            }

            private double DistanceTo(Position position)
            {
                var player = _api.Entity.GetLocalPlayer();

                return Math.Sqrt(
                    Math.Pow(position.X - player.X, 2) +
                    Math.Pow(position.Y - player.Y, 2) +
                    Math.Pow(position.Z - player.Z, 2));
            }

            public void GotoWaypoint(Position position, bool useObjectAvoidance, bool keepRunning, TimeSpan? timeLimit = null)
            {
                if (!(DistanceTo(position) > DistanceTolerance)) return;
                MoveForwardTowardsPosition(() => position, useObjectAvoidance, timeLimit ?? DefaultTimeLimit);
                if (!keepRunning) Reset();
            }

            public bool GotoNPC(int id, bool useObjectAvoidance, TimeSpan? timeLimit = null)
            {
                var end = DateTime.Now + timeLimit;
                var entity = new TrackedEntity(_entities, id);
                MoveForwardTowardsPosition(entity.FindPosition, useObjectAvoidance, timeLimit ?? DefaultTimeLimit);

                var position = entity.FindPosition();
                if (position != null)
                {
                    KeepOneYalmBack(entity, position, end ?? DateTime.Now + DefaultTimeLimit);
                    position = entity.FindPosition();
                    if (position != null) FaceHeading(position);
                }

                Reset();
                return position != null;
            }

            /// <param name="targetPosition">Asked again and again while moving. Null: there is nothing to walk to any more.</param>
            /// <param name="useObjectAvoidance"></param>
            /// <param name="timeLimit"></param>
            private void MoveForwardTowardsPosition(
                Func<Position> targetPosition,
                bool useObjectAvoidance,
                TimeSpan timeLimit)
            {
                DateTime duration = DateTime.Now + timeLimit;

                while (DateTime.Now < duration)
                {
                    var position = targetPosition();
                    if (position == null || !(DistanceTo(position) > DistanceTolerance)) return;

                    EnsureFirstPersonView();
                    FaceHeading(position);
                    _input.KeyDown(Keys.NUMPAD8);
                    if (useObjectAvoidance) AvoidObstacles();
                    Thread.Sleep(100);
                }
            }

            /// <param name="entity">Backing away ends when it is gone.</param>
            /// <param name="position">
            /// Where the entity was at first. Its current position would not do: a monster that comes after the
            /// character stays close, which would then back away until the time is up.
            /// </param>
            /// <param name="end">When to give up.</param>
            private void KeepOneYalmBack(TrackedEntity entity, Position position, DateTime end)
            {
                if (DistanceTo(position) > TooCloseDistance || DateTime.Now >= end) return;

                _input.KeyDown(Keys.NUMPAD2);

                while (entity.FindPosition() != null && DistanceTo(position) <= TooCloseDistance &&
                       DateTime.Now < end)
                {
                    EnsureFirstPersonView();
                    FaceHeading(position);
                    Thread.Sleep(30);
                }

                _input.KeyUp(Keys.NUMPAD2);
            }

            /// <summary>
            /// Switches to first person, where "forward" follows the character's heading instead
            /// of the camera.
            /// </summary>
            private void EnsureFirstPersonView()
            {
                if ((ViewMode)_api.Player.ViewMode == ViewMode.FirstPerson) return;

                _api.Player.ViewMode = (int)ViewMode.FirstPerson;
                if ((ViewMode)_api.Player.ViewMode != ViewMode.FirstPerson)
                    throw new GameStateUnavailableException("The view cannot be switched to first person right now.");
            }

            /// <summary>
            /// Attempts to get a stuck player moving again.
            /// </summary>
            private void AvoidObstacles()
            {
                if (IsStuck())
                {
                    if (IsEngaged()) Disengage();
                    WiggleCharacter(attempts: 3);
                }
            }

            /// <summary>
            /// Determines if the player has become stuck.
            /// </summary>
            /// <returns></returns>
            /// <remarks>
            /// Author: dlsmd
            /// http://www.elitemmonetwork.com/forums/viewtopic.php?p=4627#p4627
            /// </remarks>
            private bool IsStuck()
            {
                var firstX = _api.Player.X;
                var firstZ = _api.Player.Z;
                Thread.Sleep(TimeSpan.FromSeconds(0.5));
                var dchange = Math.Pow(firstX - _api.Player.X, 2) + Math.Pow(firstZ - _api.Player.Z, 2);
                return Math.Abs(dchange) < 1;
            }

            /// <summary>
            /// If the player is in fighting stance.
            /// </summary>
            /// <returns></returns>
            private bool IsEngaged()
            {
                return _api.Player.Status == (ulong)Status.Fighting;
            }

            /// <summary>
            /// Stop fighting the current target.
            /// </summary>
            private void Disengage()
            {
                _input.SendString("/attack off");
                Thread.Sleep(30);
            }

            /// <summary>
            /// Wiggles the character left and right to become unstuck when stuck on an object.
            /// </summary>
            /// <returns></returns>
            /// <remarks>
            /// Author: dlsmd
            /// http://www.elitemmonetwork.com/forums/viewtopic.php?p=4627#p4627
            /// </remarks>
            private void WiggleCharacter(int attempts)
            {
                int count = 0;
                float dir = -45;
                while (IsStuck() && attempts-- > 0)
                {
                    SetHeading(_api.Player.H + (float)(Math.PI / 180 * dir));
                    _input.KeyDown(Keys.NUMPAD8);
                    Thread.Sleep(TimeSpan.FromSeconds(2));
                    _input.KeyUp(Keys.NUMPAD8);
                    count++;
                    if (count == 4)
                    {
                        dir = (Math.Abs(dir - -45) < .001 ? 45 : -45);
                        count = 0;
                    }
                }
                _input.KeyUp(Keys.NUMPAD8);
            }

            public void Reset()
            {
                _input.ReleaseAll(Keys.NUMPAD8, Keys.NUMPAD2);
            }
        }

        public class NpcTools : INPCTools
        {
            private readonly EntityCache _entities;

            public NpcTools(EntityCache entities)
            {
                _entities = entities;
            }

            public int ServerID(int id) { return (int)_entities.Get(id).ServerID; }

            public void Refresh(int id) { _entities.Refresh(id); }

            public int ClaimedID(int id) { return (int)_entities.Get(id).ClaimID; }

            public double Distance(int id) { return _entities.Get(id).Distance; }

            public Position GetPosition(int id)
            {
                var entity = _entities.Get(id);
                return Helpers.ToPosition(entity.X, entity.Y, entity.Z, entity.H);
            }

            public short HPPCurrent(int id) { return _entities.Get(id).HealthPercent; }

            public bool IsActive(int id) { return true; }

            public bool IsClaimed(int id) { return _entities.Get(id).ClaimID != 0; }

            public int PetID(int id) => _entities.Get(id).PetIndex;

            /// <summary>
            /// Checks to see if the object is rendered.
            /// </summary>
            /// <param name="id"></param>
            /// <returns></returns>
            public bool IsRendered(int id)
            {
                return Helpers.IsRendered(_entities.Get(id));
            }

            public string Name(int id) { return _entities.Get(id).Name ?? string.Empty; }

            public NpcType NPCType(int id)
            {
                var entity = _entities.Get(id);
                return Helpers.GetNpcType(entity);
            }

            public float PosX(int id) { return _entities.Get(id).X; }

            public float PosY(int id) { return _entities.Get(id).Y; }

            public float PosZ(int id) { return _entities.Get(id).Z; }

            public Status Status(int id)
            {
                var status = (EntityStatus)_entities.Get(id).Status;
                return Helpers.ToStatus(status);
            }
        }

        public class PartyMemberTools : IPartyMemberTools
        {
            private readonly EliteAPI _api;
            private readonly EntityCache _entities;
            private readonly int _index;

            private EliteAPI.PartyMember Unit
            {
                get
                {
                    var member = _api.Party.GetPartyMember(_index);
                    return member;
                }
            }

            public PartyMemberTools(EliteAPI api, EntityCache entities, int index)
            {
                _api = api;
                _entities = entities;
                _index = index;
            }

            public bool UnitPresent => Convert.ToBoolean(Unit.Active);

            public int ServerID => (int)Unit.ID;

            public string Name => Unit.Name;

            public int HPCurrent => (int)Unit.CurrentHP;

            public int HPPCurrent => Unit.CurrentHPP;

            public int MPCurrent => (int)Unit.CurrentMP;

            public int MPPCurrent => Unit.CurrentMPP;

            public int TPCurrent => (int)Unit.CurrentTP;

            public Job Job => (Job)Unit.MainJob;

            public Job SubJob => (Job)Unit.SubJob;

            // Despite its name, TargetIndex is the member's own slot in the entity array.
            public NpcType NpcType => Helpers.GetNpcType(_entities.Get((int)Unit.TargetIndex));
        }

        public class PlayerTools : IPlayerTools
        {
            private const short EmptyBuffSlot = 255;

            private readonly EliteAPI _api;

            public PlayerTools(EliteAPI api)
            {
                _api = api;
            }

            private EliteAPI.PlayerInfo PlayerInfo =>
                _api.Player.GetPlayerInfo() ??
                throw new GameStateUnavailableException("The player's record is temporarily unreadable.");

            public float CastPercentEx => (_api.CastBar.Percent * 100);

            public int HPPCurrent => (int)_api.Player.HPP;

            public int ID => _api.Player.ServerId;

            public int MPCurrent => (int)_api.Player.MP;

            public int MPPCurrent => (int)_api.Player.MPP;

            public string Name => _api.Player.Name;

            public Position Position
            {
                get
                {
                    var x = _api.Player.X;
                    var y = _api.Player.Y;
                    var z = _api.Player.Z;
                    var h = _api.Player.H;

                    return Helpers.ToPosition(x, y, z, h);
                }
            }

            public float PosX => Position.X;

            public float PosY => Position.Y;

            public float PosZ => Position.Z;

            public Structures.PlayerStats Stats
            {
                get
                {
                    // Unreadable while zoning; ZoneState waits for as long as the stats are zero.
                    var stats = _api.Player.GetPlayerInfo()?.Stats;
                    if (stats == null) return new Structures.PlayerStats();

                    return new Structures.PlayerStats()
                    {
                        Agi = stats.Agility,
                        Chr = stats.Charisma,
                        Dex = stats.Dexterity,
                        Int = stats.Intelligence,
                        Mnd = stats.Mind,
                        Str = stats.Strength,
                        Vit = stats.Vitality
                    };
                }
            }

            public Status Status => Helpers.ToStatus((EntityStatus)_api.Player.Status);

            public StatusEffect[] StatusEffects
            {
                get
                {
                    return PlayerInfo.Buffs.Where(x => x != EmptyBuffSlot).Select(x => (StatusEffect)x).ToArray();
                }
            }

            public int TPCurrent => (int)_api.Player.TP;

            public Zone Zone => (Zone)_api.Player.ZoneId;

            public Job Job => (Job)PlayerInfo.MainJob;

            public Job SubJob => (Job)PlayerInfo.SubJob;
        }

        public class TargetTools : ITargetTools
        {
            private readonly EliteAPI _api;

            public TargetTools(EliteAPI api)
            {
                _api = api;
            }

            public int ID => (int)_api.Target.GetTargetInfo().TargetIndex;

            public bool SetNPCTarget(int index)
            {
                return _api.Target.SetTarget(index);
            }
        }

        public class TimerTools : ITimerTools
        {
            private const int RecastSlots = 32;

            private readonly EliteAPI _api;

            public TimerTools(EliteAPI api)
            {
                _api = api;
            }

            /// <summary>Remaining seconds for an ability timer; zero when it is not running.</summary>
            public int GetAbilityRecast(int index)
            {
                // Timer 0 (two-hour abilities) always occupies slot 0. Any other slot
                // reporting id 0 is simply empty.
                if (index == 0) return _api.Recast.GetAbilityRecast(0);

                for (var slot = 1; slot < RecastSlots; slot++)
                {
                    if (_api.Recast.GetAbilityId(slot) == index) return _api.Recast.GetAbilityRecast(slot);
                }

                return 0;
            }

            public int GetSpellRecast(int index)
            {
                return _api.Recast.GetSpellRecast(index);
            }
        }

        public class WindowerTools : IWindowerTools
        {
            private readonly GameInput _input;

            public WindowerTools(GameInput input)
            {
                _input = input;
            }

            public void SendString(string stringToSend)
            {
                _input.SendString(stringToSend);
            }

            public void SendKeyPress(Keys key)
            {
                _input.KeyPress(key);
            }
        }
    }
}
