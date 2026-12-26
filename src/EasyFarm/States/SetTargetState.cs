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
using System.Linq;
using EasyFarm.Classes;
using EasyFarm.UserSettings;
using EasyFarm.ViewModels;
using MemoryAPI.Chat;

namespace EasyFarm.States
{
    public class SetTargetState : AgentState
    {
        private readonly UnitService _units;
        private DateTime _lastTargetCheck = DateTime.Now;

        public SetTargetState(StateMemory memory) : base(memory)
        {
            _units = new UnitService(EliteApi);
        }

        public override bool Check()
        {
            // Currently fighting, do not change target. 
            if (!UnitFilters.MobFilter(EliteApi, Target, Config))
            {
                // The End actions go first, even when the next monster is already there.
                if (Memory.IsEndPending) return false;

                // Still not time to update for new target. 
                if (DateTime.Now < _lastTargetCheck.AddSeconds(Constants.UnitArrayCheckRate)) return false;

                // First get the first mob by distance.
                var mobs = _units.MobArray.Where(x => UnitFilters.MobFilter(EliteApi, x, Config))
                    .OrderByDescending(x => x.PartyClaim)
                    .ThenByDescending(x => x.HasAggroed)
                    .ThenBy(x => x.Distance)
                    .ToList();

                // Earlier lines are about another target. Later ones count even before the battle state is
                // entered, because attacking the target may already cause them.
                Memory.HandledChatId = ChatEntry.LatestId;

                // Set our new target at the end so that we don't accidentaly cast on a new target.
                Target = mobs.FirstOrDefault();

                if (Target != null)
                {
                    Memory.IsEndPending = true;
                    Memory.HasFought = false;

                    // The end state does this too, but counts may also be left from an earlier run.
                    foreach (var action in Config.BattleLists.Actions)
                    {
                        action.Usages = 0;
                        action.NoEffectOn = null;
                    }
                }

                // Update last time target was updated. 
                _lastTargetCheck = DateTime.Now;

                if (Target != null) LogViewModel.Write("Now targeting " + Target.Name + " : " + Target.Id);
            }

            return false;
        }
    }
}