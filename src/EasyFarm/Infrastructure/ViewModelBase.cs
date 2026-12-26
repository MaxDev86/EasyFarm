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
using CommunityToolkit.Mvvm.ComponentModel;
using EasyFarm.Classes;
using EasyFarm.Logging;
using EasyFarm.Parsing;
using EasyFarm.Persistence;
using EasyFarm.States;
using EasyFarm.UserSettings;
using EasyFarm.ViewModels;
using MemoryAPI;

namespace EasyFarm.Infrastructure
{
    public class ViewModelBase : ObservableObject, IViewModel
    {
        /// <summary>
        ///     Global game engine controlling the player.
        /// </summary>
        protected static GameEngine GameEngine { get; set; }

        /// <summary>
        ///     Solo game instance for current player.
        /// </summary>
        public static IMemoryAPI FFACE { get; set; }

        /// <summary>
        ///     View Model name for header in tab control item.
        /// </summary>
        public string ViewName { get; set; }

        /// <summary>
        /// Path record to let users record waypoint paths
        /// </summary>
        protected static PathRecorder PathRecorder { get; set; }

        /// <summary>
        /// Looks after the game's auto-target feature for the attached character. Null without one.
        /// </summary>
        protected static AutoTargetCheck AutoTargetCheck { get; private set; }

        public static AbilityService AbilityService { get; set; } = new AbilityService(null);

        /// <summary>
        /// Settings file of the attached character, remembered so that it can still be saved after the
        /// game has been closed. Null when the character's name is unknown.
        /// </summary>
        private static CharacterProfile _profile;

        /// <summary>
        /// Name of the last attached character, whose settings are in use. Null when nobody was attached yet or
        /// the name is unknown.
        /// </summary>
        private static string _settingsOwner;

        /// <summary>
        /// Attach to a game session, replacing the current one.
        /// </summary>
        /// <param name="fface"></param>
        /// <returns>
        /// False when the current session is still being used by a running thread. It then stays in place, and
        /// the new one is left untouched for the caller to dispose.
        /// </returns>
        public static bool SetSession(IMemoryAPI fface)
        {
            if (fface == null) return false;
            if (!CloseSession()) return false;

            FFACE = fface;

            // Before connecting, which reports the status of the chat.
            AutoTargetCheck = new AutoTargetCheck(FFACE);

            // Not earlier: closing a session of the same client would disconnect this one.
            FFACE.Connect();

            // Create a new game engine to control our character. 
            GameEngine = new GameEngine(FFACE);

            // Create path record for navigation
            PathRecorder = new PathRecorder(FFACE);

            AbilityService = new AbilityService(FFACE);

            // Not before this point: closing the session saves to the profile, even if it was never loaded.
            var name = FFACE.Player?.Name;
            if (string.IsNullOrWhiteSpace(name)) name = null;
            _profile = name == null ? null : new CharacterProfile($"{name}.eup");
            if (_settingsOwner != null && _settingsOwner != name) ResetSettings();
            _settingsOwner = name;
            AutoLoadSettings();
            AutoTargetCheck.Begin();

            // Not earlier: the settings say whom to follow.
            GameEngine.Watch();
            AppServices.SendSessionChanged();
            return true;
        }

        /// <summary>
        /// Stop controlling the current character, save its settings and detach from the game.
        /// </summary>
        /// <returns>
        /// False when a thread did not end in time. The session then stays attached, so that a later call can
        /// finish closing it and nothing else can start before that thread has ended.
        /// </returns>
        public static bool CloseSession()
        {
            if (FFACE == null) return true;

            // Taken away for now, so that the pause event does not wait for it a second time.
            var engine = GameEngine;
            GameEngine = null;

            var wasWorking = engine?.IsWorking == true;
            var hasStopped = engine?.Close() ?? true;
            hasStopped &= PathRecorder?.Stop() ?? true;

            // Back in place before the pause event, which would otherwise report a bot that has stopped.
            if (!hasStopped) GameEngine = engine;
            if (wasWorking) AppServices.SendPauseEvent();

            if (!hasStopped)
            {
                Logger.Log(new LogEntry(LoggingEventType.Warning, "The bot or the route recorder did not stop in time; the session stays attached"));

                // Recording a route has been stopped.
                AppServices.SendSessionChanged();
                return false;
            }

            // Not earlier: a running bot still changes the settings.
            _profile?.Save(Config.Instance);

            AutoTargetCheck?.Dispose();
            AutoTargetCheck = null;
            (FFACE as IDisposable)?.Dispose();
            FFACE = null;
            PathRecorder = null;
            _profile = null;
            return true;
        }

        /// <summary>
        /// Does what is still possible for a session that cannot be closed, right before the program ends:
        /// releases the keys and saves the settings.
        /// </summary>
        public static void AbandonSession()
        {
            FFACE?.Navigator.Reset();
            _profile?.Save(Config.Instance);
        }

        /// <summary>
        /// Lets every property be read again whenever other settings are loaded.
        /// </summary>
        protected void RefreshWhenConfigLoaded()
        {
            AppServices.RegisterEvent<Events.ConfigLoadedEvent>(this, x => OnPropertyChanged(string.Empty));
        }

        /// <summary>
        /// Keeps the settings of one character from being used for, and saved to, another one. Settings made
        /// before the first character is attached belong to nobody and are kept.
        /// </summary>
        private static void ResetSettings()
        {
            Config.Instance = Config.CreateDefault();
            AppServices.SendConfigLoaded();
            LogViewModel.Write("Another character was selected; the previous character's settings are no longer used");
        }

        private static void AutoLoadSettings()
        {
            if (_profile == null) return;

            var previous = Config.Instance;
            var isUsable = _profile.TryLoad(config =>
            {
                Config.Instance = config;
                AppServices.SendConfigLoaded();
            });

            if (isUsable) return;

            if (Config.Instance != previous)
            {
                Config.Instance = previous;
                AppServices.SendConfigLoaded();
            }

            AppServices.InformUser("Failed to load settings.");
            LogViewModel.Write(_profile.CanSave
                ? $"Could not read {_profile.FileName}. A copy was kept as {_profile.BackupFileName}."
                : $"Could not read or back up {_profile.FileName}. Settings will not be saved automatically for this character.");
        }
    }
}
