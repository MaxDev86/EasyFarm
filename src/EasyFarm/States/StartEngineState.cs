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
using EasyFarm.UserSettings;
using EasyFarm.ViewModels;
using MemoryAPI.Chat;

namespace EasyFarm.States
{
    /// <summary>
    ///     Sets up state before other states start firing.
    /// </summary>
    public class StartEngineState : AgentState
    {
        public StartEngineState(StateMemory memory) : base(memory)
        {
        }

        /// <summary>
        ///     Setup any state before other states start firing.
        /// </summary>
        /// <returns></returns>
        public override bool Check()
        {
            // Reset all action's last cast times on FSM start. 
            foreach (var action in Config.BattleLists.Actions)
            {
                action.LastCast = DateTime.Now;
                action.RetryAt = default(DateTime);
                action.NoEffectOn = null;

                // Not triggered by what was written while the bot was paused.
                action.HandledChatId = ChatEntry.LatestId;
            }

            // The target may be kept from before the pause.
            Memory.HandledChatId = ChatEntry.LatestId;

            // Say again whom the bot follows, or why it does not.
            Memory.FollowReport = null;

            // Nothing was recorded during the pause, so the old path does not lead to the player any more.
            Memory.Trail.Clear();

            // A fight that ended during the pause is over; its End actions would come too late.
            if (!UnitFilters.MobFilter(EliteApi, Target, Config)) Memory.IsEndPending = false;

            // The action filters skip these silently.
            foreach (var action in Config.BattleLists.Actions.Where(x => x.IsEnabled && !string.IsNullOrWhiteSpace(x.Name)))
            {
                var list = Config.BattleLists.FirstOrDefault(x => x.CurrentActions.Contains(action));
                if (list != null && !list.IsUsable(action))
                    LogViewModel.Write($"Skipping {action.Name}: {list.UnusableReason}");
                else if (string.IsNullOrWhiteSpace(action.Command))
                    LogViewModel.Write($"Skipping {action.Name}: it has no command. Auto-fill it to use it.");
                else if (action.IsCommandOutdated)
                    LogViewModel.Write($"Skipping {action.Name}: its name was changed. Auto-fill it to use it.");
            }

            // Only run once at the FSM start. 
            Enabled = false;

            // No need to run body. 
            return false;
        }
    }
}