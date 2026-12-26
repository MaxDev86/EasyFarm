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
using EasyFarm.Classes;
using EasyFarm.UserSettings;
using MemoryAPI;
using MemoryAPI.Chat;

namespace EasyFarm.States
{
    public class StateMemory
    {
        public StateMemory(IMemoryAPI eliteApi)
        {
            EliteApi = eliteApi;
            Executor = new Executor(eliteApi);
            UnitService = new UnitService(eliteApi);
            UnitFilters = new UnitFilters();
            Trail = new LeaderTrail(eliteApi);
            Config = new ProxyConfig();
        }

        public IConfig Config { get; set; }

        /// <summary>
        ///     The game session.
        /// </summary>
        public IMemoryAPI EliteApi { get; set; }

        /// <summary>
        ///     Whether the fight has started or not.
        /// </summary>
        public bool IsFighting { get; set; }

        /// <summary>
        ///     Who we are trying to kill currently
        /// </summary>
        public IUnit Target { get; set; }

        /// <summary>
        ///     Whether the end state still has to run for the current target.
        /// </summary>
        public bool IsEndPending { get; set; }

        /// <summary>
        ///     Whether the player or the party was seen fighting the current target. It may only have been chosen, and
        ///     then been claimed by someone else.
        /// </summary>
        public bool HasFought { get; set; }

        /// <summary>
        ///     The newest chat line that does not concern the current target: it was handled, or it arrived
        ///     before the target was chosen or the bot was started.
        /// </summary>
        public long HandledChatId { get; set; } = ChatEntry.LatestId;

        /// <summary>
        ///     What the Log tab last said about following; null when nothing was said since the bot was started.
        /// </summary>
        public string FollowReport { get; set; }

        /// <summary>
        ///     The path the followed player took.
        /// </summary>
        public LeaderTrail Trail { get; set; }

        public Executor Executor { get; set; }

        public IUnitService UnitService { get; set; }

        public IUnitFilters UnitFilters { get; set; }

        /// <summary>
        /// Trusts that were summoned but not seen in the party yet, and until when to expect them.
        /// </summary>
        public Dictionary<BattleAbility, DateTime> JoiningTrusts { get; } = new Dictionary<BattleAbility, DateTime>();
    }
}