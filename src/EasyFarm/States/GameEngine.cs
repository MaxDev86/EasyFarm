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

using EasyFarm.Classes;
using EasyFarm.UserSettings;
using MemoryAPI;

namespace EasyFarm.States
{
    /// <summary>
    ///     Controls whether or not the bot should run. Basically anything that can pause or resume the
    ///     bot's engine should be here.
    /// </summary>
    public class GameEngine
    {
        /// <summary>
        ///     Provides information about game data.
        /// </summary>
        private readonly IMemoryAPI _fface;

        private readonly PlayerMonitor _playerMonitor;

        /// <summary>
        ///     The engine that controls player actions.
        /// </summary>
        private readonly FiniteStateMachine _stateMachine;

        /// <summary>
        ///     Tells us whether the bot is working or not.
        /// </summary>
        public bool IsWorking;

        /// <summary>
        ///     Whether the bot was stopped and its thread has ended. Does not wait for it.
        /// </summary>
        public bool HasStopped => !IsWorking && _stateMachine.HasEnded;

        public GameEngine(IMemoryAPI fface) : this(fface, new FiniteStateMachine(fface))
        {
        }

        public GameEngine(IMemoryAPI fface, FiniteStateMachine stateMachine)
        {
            _fface = fface;
            _stateMachine = stateMachine;
            _playerMonitor = new PlayerMonitor(fface, stateMachine.Trail, () => !IsWorking);
        }

        /// <summary>
        ///     Starts recording the path of the followed player, so that it is known once the bot is started. Goes on
        ///     while the bot is paused, until <see cref="Close"/>.
        /// </summary>
        public void Watch()
        {
            _playerMonitor.Start();
        }

        /// <summary>
        ///     Start the bot up
        /// </summary>
        public bool Start()
        {
            var route = Config.Instance.Route;
            // The route is not walked while following somebody, so it may be anywhere.
            var isPathReachable = !string.IsNullOrWhiteSpace(Config.Instance.FollowedPlayer) ||
                                  !route.IsPathSet || route.IsPathReachable(_fface);

            if (isPathReachable)
            {
                // A run that is still ending could otherwise stop the new one.
                if (!Stop() || !_playerMonitor.Start())
                {
                    AppServices.InformUser("Still stopping. Please try again in a moment.");
                    return false;
                }

                IsWorking = true;
                _stateMachine.Start();
                return true;
            }

            AppServices.InformUser("The route is not reachable");
            return false;
        }

        /// <summary>
        ///     Stop the bot from going any further and wait for its thread to end. The path of the followed player is
        ///     still recorded.
        /// </summary>
        /// <returns>False when the thread is still ending.</returns>
        public bool Stop()
        {
            IsWorking = false;
            return _stateMachine.Stop();
        }

        /// <summary>
        ///     Stop the bot and then everything else that uses the game. When the bot does not end in time, the path
        ///     of the followed player is still recorded, because the session stays in use until a later call succeeds.
        /// </summary>
        /// <returns>True when nothing uses the game any more, false when a thread is still ending.</returns>
        public bool Close()
        {
            return Stop() && _playerMonitor.Stop();
        }
    }
}