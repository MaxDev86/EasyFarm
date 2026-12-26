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
    ///     The game only tells in its chat, so asking has to wait until the addon is connected. Turning the
    ///     feature off does not wait for that. It is then checked later, if the addon does connect.
    /// </remarks>
    public sealed class AutoTargetCheck : IDisposable
    {
        /// <summary>What the user is told when the feature is on.</summary>
        public const string Warning = "Auto-target is on in the game: the character may fight another monster than the bot. " +
                                      "To always turn it off, check Turn Off Auto-Target in the Settings tab.";

        private const int PollMilliseconds = 50;

        /// <summary>How often a check is tried while the game takes no commands.</summary>
        private const int MaximumAttempts = 5;

        private readonly IMemoryAPI _fface;
        private readonly CancellationTokenSource _cancellation = new CancellationTokenSource();
        private readonly object _lock = new object();
        private ChatStatus _chatStatus;
        private bool _hasBegun;
        private bool _isRunning;

        /// <summary>Whether the game is still to be asked.</summary>
        private bool _isDue = true;

        /// <summary>Whether there was a request since the last run began. The first one is the selection.</summary>
        private bool _isRequested = true;

        /// <summary>Whether it was turned off without the chat since the last request.</summary>
        private bool _isSentUnasked;

        /// <summary>Whether the user asked to turn it off, whatever the settings say.</summary>
        private bool _isTurnOffRequested;

        /// <summary>Only used by the run, of which there is one at a time.</summary>
        private Stopwatch _sinceTurnedOff;

        public AutoTargetCheck(IMemoryAPI fface)
        {
            _fface = fface;
        }

        /// <summary>How long to wait for the answer in the chat.</summary>
        public TimeSpan AnswerTimeout { get; set; } = TimeSpan.FromSeconds(10);

        /// <summary>
        ///     How long not to ask after turning it off. When asked at once, the game still answers that it is on.
        /// </summary>
        public TimeSpan SettleTime { get; set; } = TimeSpan.FromSeconds(2);

        /// <summary>The pause before trying again when the game took no command.</summary>
        public TimeSpan RetryInterval { get; set; } = TimeSpan.FromSeconds(2);

        /// <summary>Allows the first check. Call it once the settings of the character are loaded.</summary>
        public void Begin()
        {
            lock (_lock)
            {
                _hasBegun = true;
                RunIfDue();
            }
        }

        /// <summary>
        ///     Turns the feature off if the user wants that, and checks as soon as the chat is connected. Does not wait.
        /// </summary>
        public void Request()
        {
            lock (_lock)
            {
                _isDue = true;
                _isRequested = true;
                _isSentUnasked = false;
                RunIfDue();
            }
        }

        /// <summary>Turns the feature off this once. Does not wait.</summary>
        public void TurnOff()
        {
            lock (_lock)
            {
                _isTurnOffRequested = true;
                Request();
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
            AppServices.SendAutoTarget(false);
        }

        private void RunIfDue()
        {
            if (!_isDue || !_hasBegun || _isRunning || _cancellation.IsCancellationRequested) return;

            var isConnected = _chatStatus == ChatStatus.Connected;
            var isToBeTurnedOff = _isTurnOffRequested || Config.Instance.TurnOffAutoTarget;

            // Without the chat only once for each request, and still due afterwards.
            if (!isConnected && !(_isRequested && isToBeTurnedOff)) return;
            if (isConnected) _isDue = false;
            _isRequested = false;
            _isRunning = true;
            var isTurnOffRequested = _isTurnOffRequested;
            _isTurnOffRequested = false;
            _ = Task.Run(() => RunAsync(isConnected, isTurnOffRequested));
        }

        private async Task RunAsync(bool isConnected, bool isTurnOffRequested)
        {
            try
            {
                for (var attempt = 1; !await TryRunAsync(isConnected, isTurnOffRequested); attempt++)
                {
                    if (attempt == MaximumAttempts)
                    {
                        Logger.Log(new LogEntry(LoggingEventType.Warning, "Auto-target could not be checked; the game takes no commands"));
                        return;
                    }

                    await Task.Delay(RetryInterval, _cancellation.Token);
                }
            }
            catch (OperationCanceledException)
            {
                // Another character was selected.
            }
            finally
            {
                lock (_lock)
                {
                    _isRunning = false;
                    RunIfDue();
                }
            }
        }

        /// <returns>False when the game took no command, most often because another one was being sent.</returns>
        private async Task<bool> TryRunAsync(bool isConnected, bool isTurnOffRequested)
        {
            try
            {
                if (isConnected)
                {
                    await CheckAsync(isTurnOffRequested);
                }
                else
                {
                    SendOff();
                    lock (_lock) _isSentUnasked = !_isRequested;
                    Report(false);
                }

                return true;
            }
            catch (GameStateUnavailableException)
            {
                return false;
            }
        }

        private async Task CheckAsync(bool isTurnOffRequested)
        {
            var isToBeTurnedOff = isTurnOffRequested || Config.Instance.TurnOffAutoTarget;
            bool isSent;
            lock (_lock) isSent = _isSentUnasked;

            bool? isOn = null;

            // Before asking: a client in another language gives no answer that can be read.
            if (isToBeTurnedOff && !isSent && await TurnOffAsync()) isOn = false;

            if (isOn == null && !IsTurnOffWaiting()) isOn = await AskAsync();

            // The game may not have been ready before.
            if (isOn == true && isToBeTurnedOff && await TurnOffAsync()) isOn = false;

            // The next check follows at once.
            if (isOn != false && IsTurnOffWaiting()) return;

            if (isOn != null || isToBeTurnedOff) Report(isOn == true);
        }

        /// <summary>Whether it is to be turned off by a check that waits for this one to end.</summary>
        private bool IsTurnOffWaiting()
        {
            lock (_lock) return _isDue && (_isTurnOffRequested || Config.Instance.TurnOffAutoTarget);
        }

        /// <summary>Turns it off, which the game confirms in its chat.</summary>
        /// <returns>False when there was no confirmation, or no time to wait for it.</returns>
        private async Task<bool> TurnOffAsync()
        {
            var lastIdBefore = ChatEntry.LatestId;
            SendOff();

            // An answer that it is on belongs to an earlier question.
            return await WaitForAnswerAsync(lastIdBefore, "OFF") != null;
        }

        /// <summary>Asks the game, which answers in its chat.</summary>
        /// <returns>Null when there was no answer, or no time to wait for it.</returns>
        private async Task<bool?> AskAsync()
        {
            while (_sinceTurnedOff != null && _sinceTurnedOff.Elapsed < SettleTime)
            {
                if (IsTurnOffWaiting()) return null;
                await Task.Delay(PollMilliseconds, _cancellation.Token);
            }

            var lastIdBefore = ChatEntry.LatestId;
            Send(Constants.AutoTarget);

            var answer = await WaitForAnswerAsync(lastIdBefore, "ON|OFF");
            return answer?.Equals("ON", StringComparison.OrdinalIgnoreCase);
        }

        private async Task<string> WaitForAnswerAsync(long lastIdBefore, string states)
        {
            var sinceCommand = Stopwatch.StartNew();
            while (true)
            {
                var answer = ReadAnswer(lastIdBefore, states);
                if (answer != null || sinceCommand.Elapsed >= AnswerTimeout || IsTurnOffWaiting()) return answer;
                await Task.Delay(PollMilliseconds, _cancellation.Token);
            }
        }

        private string ReadAnswer(long lastIdBefore, string states)
        {
            // Players may write the same words.
            return _fface.Chat.ChatEntries
                .Where(x => x.Id > lastIdBefore && !x.IsFromPlayer)
                .Select(x => Regex.Match(x.Text ?? "", $@"\bAuto-target: ({states})\b", RegexOptions.IgnoreCase))
                .LastOrDefault(x => x.Success)?.Groups[1].Value;
        }

        private void SendOff()
        {
            Send(Constants.AutoTargetOff);
            _sinceTurnedOff = Stopwatch.StartNew();
            LogViewModel.Write("Told the game to turn auto-target off");
        }

        private void Send(string command)
        {
            _cancellation.Token.ThrowIfCancellationRequested();
            _fface.Windower.SendString(command);
        }

        private void Report(bool isOn)
        {
            _cancellation.Token.ThrowIfCancellationRequested();
            AppServices.SendAutoTarget(isOn);
            if (!isOn) return;

            LogViewModel.Write(Warning);
            AppServices.InformUser("Auto-target is on in the game.");
        }
    }
}
