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
using System.Threading;
using System.Threading.Tasks;
using EasyFarm.Logging;
using EasyFarm.States;
using EasyFarm.UserSettings;
using MemoryAPI;

namespace EasyFarm.Classes
{
    public class PlayerMonitor
    {
        /// <summary>A pass takes a moment, but reading from a busy game can take longer.</summary>
        private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(10);

        private CancellationTokenSource _tokenSource;
        private Task _task;
        private readonly PlayerMovementTracker _movementTracker;
        private readonly LeaderTrail _trail;
        private readonly Func<bool> _isPaused;
        private bool _isPositionMissing;
        private bool _isLeaderMissing;

        /// <param name="memory"></param>
        /// <param name="trail">Recorded as well, unless it is null.</param>
        /// <param name="isPaused">Whether nobody walks the trail at the moment; by default somebody always does.</param>
        public PlayerMonitor(IMemoryAPI memory, LeaderTrail trail = null, Func<bool> isPaused = null)
        {
            _trail = trail;
            _isPaused = isPaused ?? (() => false);
            _movementTracker = new PlayerMovementTracker(memory);
        }

        /// <summary>
        /// Starts monitoring once the previous run has ended. A run that was not stopped just goes on.
        /// </summary>
        /// <returns>False when the previous run is still going, in which case nothing is started.</returns>
        public bool Start()
        {
            if (_task?.IsCompleted == false && !_tokenSource.IsCancellationRequested) return true;
            if (!Stop()) return false;
            _tokenSource = new CancellationTokenSource();
            var token = _tokenSource.Token;
            _task = Task.Factory.StartNew(() => Monitor(token), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            return true;
        }

        /// <summary>
        /// Stops monitoring and waits for it to end.
        /// </summary>
        /// <returns>True when it has ended, false when it did not end in time.</returns>
        public bool Stop()
        {
            _tokenSource?.Cancel();
            return _task == null || _task.Wait(StopTimeout);
        }

        private void Monitor(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    _movementTracker.RunComponent();
                    _isPositionMissing = false;
                }
                catch (Exception ex)
                {
                    // Casting waits for the player to stand still, so never leave a stale "moving"
                    // behind; positions are readable again on a later pass.
                    Player.Instance.IsMoving = false;
                    // Once is enough: the character may stay logged out for hours.
                    if (!_isPositionMissing) Logger.Log(new LogEntry(LoggingEventType.Debug, "Player position unavailable", ex));
                    _isPositionMissing = true;
                }

                try
                {
                    _trail?.Record();
                    if (_isPaused()) _trail?.Trim(Config.Instance.FollowDistance);
                    _isLeaderMissing = false;
                }
                catch (Exception ex)
                {
                    if (!_isLeaderMissing) Logger.Log(new LogEntry(LoggingEventType.Debug, "The followed player's position is unavailable", ex));
                    _isLeaderMissing = true;
                }

                TimeWaiter.Pause(100);
            }
        }
    }
}
