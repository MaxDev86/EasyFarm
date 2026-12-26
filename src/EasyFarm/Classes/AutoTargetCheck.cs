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
using System.Threading;
using System.Threading.Tasks;
using EasyFarm.Logging;
using EasyFarm.UserSettings;
using EasyFarm.ViewModels;
using MemoryAPI;
using MemoryAPI.Chat;

namespace EasyFarm.Classes
{
    /// <summary>
    ///     Finds out whether the game's auto-target feature is on, and warns or turns it off, depending on
    ///     <see cref="Config.TurnOffAutoTarget"/>. With the feature on, the game chooses the next monster itself,
    ///     which may be another one than the bot's.
    /// </summary>
    /// <remarks>
    ///     The game only tells in its chat, so the addon has to be connected. Without it, the feature is turned
    ///     off without asking when the user wants that, and nothing is done otherwise.
    /// </remarks>
    public sealed class AutoTargetCheck : IDisposable
    {
        private const int PollMilliseconds = 50;

        private readonly IMemoryAPI _fface;
        private readonly CancellationTokenSource _cancellation = new CancellationTokenSource();
        private readonly object _lock = new object();
        private ChatStatus _chatStatus;
        private bool _hasBegun;
        private bool _isRunning;

        /// <summary>Whether a check is still due, and has to wait for the chat or for the one that is running.</summary>
        private bool _isDue = true;

        public AutoTargetCheck(IMemoryAPI fface)
        {
            _fface = fface;
        }

        /// <summary>How long to wait for the answer in the chat.</summary>
        public TimeSpan AnswerTimeout { get; set; } = TimeSpan.FromSeconds(10);

        /// <summary>Allows the first check. Call it once the settings of the character are loaded.</summary>
        public void Begin()
        {
            lock (_lock)
            {
                _hasBegun = true;
                RunIfDue();
            }
        }

        /// <summary>Checks as soon as the chat is connected, or known not to be. Does not wait.</summary>
        public void Request()
        {
            lock (_lock)
            {
                _isDue = true;
                RunIfDue();
            }
        }

        public void OnChatStatusChanged(ChatStatus status)
        {
            lock (_lock)
            {
                _chatStatus = status;
                RunIfDue();
            }
        }

        public void Dispose()
        {
            _cancellation.Cancel();
        }

        private void RunIfDue()
        {
            if (!_isDue || !_hasBegun || _isRunning || _cancellation.IsCancellationRequested) return;

            var isConnected = _chatStatus == ChatStatus.Connected;
            var isUnavailable = _chatStatus == ChatStatus.NotConnected || _chatStatus == ChatStatus.Outdated;
            if (!isConnected && !isUnavailable) return;

            // Still due without the chat, which may be connected later.
            if (isConnected) _isDue = false;
            _isRunning = true;
            _ = Task.Run(() => RunAsync(isConnected));
        }

        private async Task RunAsync(bool isConnected)
        {
            try
            {
                if (isConnected) await CheckAsync();
                else if (Config.Instance.TurnOffAutoTarget) TurnOff();
            }
            catch (OperationCanceledException)
            {
                // Another character was selected.
            }
            catch (GameStateUnavailableException ex)
            {
                Logger.Log(new LogEntry(LoggingEventType.Warning, "Auto-target could not be checked", ex));
            }
            finally
            {
                lock (_lock)
                {
                    _isRunning = false;

                    // Not again without the chat, as that would never end.
                    if (isConnected || _chatStatus == ChatStatus.Connected) RunIfDue();
                }
            }
        }

        private async Task CheckAsync()
        {
            var isOn = await AskAsync();

            // No answer may also mean that the client has another language.
            if (isOn == false) return;

            if (Config.Instance.TurnOffAutoTarget)
            {
                TurnOff();
                isOn = await AskAsync();
            }

            if (isOn == true) Warn();
        }

        /// <summary>Asks the game, which answers in its chat.</summary>
        /// <returns>Null when there was no answer.</returns>
        private async Task<bool?> AskAsync()
        {
            var lastIdBefore = ChatEntry.LatestId;
            Send(Constants.AutoTarget);

            var sinceQuestion = Stopwatch.StartNew();
            while (true)
            {
                var isOn = ReadAnswer(lastIdBefore);
                if (isOn != null || sinceQuestion.Elapsed >= AnswerTimeout) return isOn;
                await Task.Delay(PollMilliseconds, _cancellation.Token);
            }
        }

        private bool? ReadAnswer(long lastIdBefore)
        {
            // Players may write the same words.
            var answer = _fface.Chat.ChatEntries
                .Where(x => x.Id > lastIdBefore && !x.IsFromPlayer)
                .Select(x => Regex.Match(x.Text ?? "", @"\bAuto-target: (ON|OFF)\b", RegexOptions.IgnoreCase))
                .LastOrDefault(x => x.Success);

            return answer?.Groups[1].Value.Equals("ON", StringComparison.OrdinalIgnoreCase);
        }

        private void TurnOff()
        {
            Send(Constants.AutoTargetOff);
            LogViewModel.Write("Told the game to turn auto-target off");
        }

        private void Send(string command)
        {
            _cancellation.Token.ThrowIfCancellationRequested();
            _fface.Windower.SendString(command);
        }

        private void Warn()
        {
            _cancellation.Token.ThrowIfCancellationRequested();
            const string message = "Auto-target is on in the game: the character may fight another monster than the bot. " +
                                   "Turn it off with /autotarget off or in the Settings tab.";
            LogViewModel.Write(message);
            AppServices.InformUser(message);
        }
    }
}
