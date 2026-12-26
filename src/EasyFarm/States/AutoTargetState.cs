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
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using EasyFarm.Classes;
using EasyFarm.UserSettings;
using EasyFarm.ViewModels;
using MemoryAPI.Chat;

namespace EasyFarm.States
{
    /// <summary>
    ///     Warns once per start when the game's auto-target feature is on. The game then chooses the next monster
    ///     itself, which may be another one than the bot's.
    /// </summary>
    public class AutoTargetState : AgentState
    {
        /// <summary>The first question may be asked before the chat is connected.</summary>
        private const int MaximumQuestions = 2;

        private readonly Stopwatch _sinceQuestion = new Stopwatch();
        private long _lastIdBefore;
        private int _questions;

        public AutoTargetState(StateMemory memory) : base(memory)
        {
        }

        /// <summary>How long to wait for the answer in the chat.</summary>
        public TimeSpan AnswerTimeout { get; set; } = TimeSpan.FromSeconds(10);

        /// <summary>Asks again, because the setting may have been changed while the bot was paused.</summary>
        public void Restart()
        {
            _questions = 0;
            _sinceQuestion.Reset();
            Enabled = true;
        }

        /// <summary>Never holds up the other states while waiting for the answer.</summary>
        public override bool Check()
        {
            if (_questions > 0 && TryReadAnswer(out var isOn))
            {
                Enabled = false;
                if (isOn) Warn();
                return false;
            }

            if (_questions > 0 && _sinceQuestion.Elapsed < AnswerTimeout) return false;

            if (_questions == MaximumQuestions)
            {
                Enabled = false;
                return false;
            }

            // Only once, as an answer to the first question may still arrive.
            if (_questions == 0) _lastIdBefore = ChatEntry.LatestId;
            EliteApi.Windower.SendString(Constants.AutoTarget);
            _questions++;
            _sinceQuestion.Restart();
            return false;
        }

        private bool TryReadAnswer(out bool isOn)
        {
            // Players may write the same words.
            var answer = EliteApi.Chat.ChatEntries
                .Where(x => x.Id > _lastIdBefore && !x.IsFromPlayer)
                .Select(x => Regex.Match(x.Text ?? "", @"\bAuto-target: (ON|OFF)\b", RegexOptions.IgnoreCase))
                .LastOrDefault(x => x.Success);

            isOn = answer != null && answer.Groups[1].Value.Equals("ON", StringComparison.OrdinalIgnoreCase);
            return answer != null;
        }

        private static void Warn()
        {
            const string message = "Auto-target is on in the game: the character may fight another monster than the bot. " +
                                   "Turn it off with /autotarget off.";
            LogViewModel.Write(message);
            AppServices.InformUser(message);
        }
    }
}
