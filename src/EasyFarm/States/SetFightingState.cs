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

using System.Linq;
using EasyFarm.Classes;
using EasyFarm.UserSettings;
using MemoryAPI;

namespace EasyFarm.States
{
    public class SetFightingState : AgentState
    {
        public SetFightingState(StateMemory memory) : base(memory)
        {
        }

        public override bool Check()
        {
            if (UnitFilters.MobFilter(EliteApi, Target, Config))
            {
                // The status of the monster or the player alone may be about a fight with someone else.
                if (Target.PartyClaim ||
                    EliteApi.Player.Status == Status.Fighting && EliteApi.Target.ID == Target.Id) Memory.HasFought = true;

                // Wait for a pull on this monster, also while it is on recast. Buffs, pulls for other monsters 
                // and outdated commands never pull it. 
                if (!Config.BattleLists["Pull"].UsableActions.Any(x =>
                    x.IsEnabled && x.IsUsedOnTarget && !x.IsCommandOutdated && ActionFilters.IsForTarget(x, Target)))
                    return IsFighting = true;
                else
                    return IsFighting = Target.Status.Equals(Status.Fighting);
            }

            return IsFighting = false;
        }
    }
}