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
using EasyFarm.Infrastructure;
using EasyFarm.Logging;
using EasyFarm.Persistence;
using EasyFarm.States;
using EasyFarm.UserSettings;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Threading.Tasks;
using System.Windows.Input;
using EasyFarm.Handlers;
using MahApps.Metro.Controls;
using MemoryAPI.Chat;
using Application = System.Windows.Application;

namespace EasyFarm.ViewModels
{
    /// <summary>
    ///     The view model for the main window.
    /// </summary>
    public class MasterViewModel : ViewModelBase
    {
        private const string StoppingMessage = "Still stopping. The bot will be paused in a moment.";

        /// <summary>
        ///     True from a stop that did not finish until the bot's threads have ended.
        /// </summary>
        private volatile bool _isStopping;

        /// <summary>
        ///     Saves and loads settings from file.
        /// </summary>
        private readonly SettingsManager _settingsManager;

        /// <summary>
        ///     The text displayed on the start / pause button.
        /// </summary>
        private string _startStopHeader = "St_art";

        /// <summary>
        /// The view's main body content.
        /// </summary>
        public IViewModel ViewModel { get; set; }

        public MasterViewModel(
            MainViewModel mainViewModel)
        {
            ViewModel = mainViewModel;

            _settingsManager = new SettingsManager("eup", "EasyFarm User Preference");

            AppServices.RegisterEvent<Events.TitleEvent>(this, e => MainWindowTitle = e.Message);
            AppServices.RegisterEvent<Events.StatusBarEvent>(this, e => StatusBarText = e.Message);
            AppServices.RegisterEvent<Events.ChatStatusEvent>(this, e => ShowChatStatus(e.Status));
            AppServices.RegisterEvent<Events.AutoTargetEvent>(this, e => WarningText = e.IsOn ? AutoTargetCheck.Warning : "");
            AppServices.RegisterEvent<Events.PauseEvent>(this, x => StopEngine());
            AppServices.RegisterEvent<Events.ResumeEvent>(this, x => StartEngine());
            AppServices.RegisterEvent<Events.ConfigLoadedEvent>(this, x => OnPropertyChanged(nameof(MinimizeToTray)));

            StartCommand = new RelayCommand(Start);
            ExitCommand = new RelayCommand(Exit);
            SaveCommand = new RelayCommand(Save);
            LoadCommand = new RelayCommand(Load);
            TurnOffAutoTargetCommand = new RelayCommand(() => AutoTargetCheck?.TurnOff());
            ShowBattleSettingsCommand = new RelayCommand(() => mainViewModel?.ShowBattleSettings());
            DismissWarningCommand = new RelayCommand(() => WarningText = "");
            SelectProcessCommand = new AsyncRelayCommand(SelectProcess);
        }

        private string _mainWindowTitle = "EasyFarm";

        public string MainWindowTitle
        {
            get { return _mainWindowTitle; }
            set { SetProperty(ref _mainWindowTitle, value); }
        }

        private string _statusBarText = "";

        public string StatusBarText
        {
            get { return _statusBarText; }
            set { SetProperty(ref _statusBarText, value); }
        }

        private string _warningText = "";

        /// <summary>
        ///     The text of the bar at the top of the window; without a text there is no bar.
        /// </summary>
        public string WarningText
        {
            get { return _warningText; }
            set { SetProperty(ref _warningText, value); }
        }

        private string _chatStatusText = "";

        /// <summary>
        ///     Whether chat triggers can work; empty while no character is selected.
        /// </summary>
        public string ChatStatusText
        {
            get { return _chatStatusText; }
            set { SetProperty(ref _chatStatusText, value); }
        }

        /// <summary>
        ///     Tells whether the bot is working or not.
        /// </summary>
        public bool IsWorking
        {
            get { return GameEngine?.IsWorking ?? false; }
        }

        /// <summary>
        ///     Binding for File -> Start/Pause text.
        /// </summary>
        public string StartPauseHeader
        {
            get { return _startStopHeader; }
            set { SetProperty(ref _startStopHeader, value); }
        }

        public bool MinimizeToTray
        {
            get { return Config.Instance.MinimizeToTray; }
            set
            {
                Config.Instance.MinimizeToTray = value;
                OnPropertyChanged();
            }
        }

        private void ShowChatStatus(ChatStatus status)
        {
            AutoTargetCheck?.OnChatStatusChanged(status);

            switch (status)
            {
                case ChatStatus.Connecting:
                    ChatStatusText = "Chat: connecting";
                    break;
                case ChatStatus.Connected:
                    ChatStatusText = "Chat: connected";
                    LogViewModel.Write("Chat connected");
                    break;
                case ChatStatus.Reconnecting:
                    ChatStatusText = "Chat: reconnecting";
                    LogViewModel.Write("The chat connection was lost; connecting again");
                    break;
                case ChatStatus.NotConnected:
                    ChatStatusText = "Chat: not connected";
                    LogViewModel.Write("Chat triggers do not work: the EasyFarm addon does not answer. " +
                                       "Is addons\\EasyFarm copied to Windower's addons folder?");
                    break;
                case ChatStatus.Outdated:
                    ChatStatusText = "Chat: addon outdated";
                    LogViewModel.Write("Chat triggers do not work: the EasyFarm addon is outdated. " +
                                       "Copy addons\\EasyFarm to Windower's addons folder again.");
                    break;
                default:
                    ChatStatusText = "";
                    break;
            }
        }

        /// <summary>
        ///     Command to start the bot.
        /// </summary>
        public ICommand StartCommand { get; set; }

        /// <summary>
        ///     Command to shut down the program.
        /// </summary>
        public ICommand ExitCommand { get; set; }

        /// <summary>
        ///     Command to save the user's settings.
        /// </summary>
        public RelayCommand SaveCommand { get; set; }

        /// <summary>
        ///     Command to load the user's settings.
        /// </summary>
        public RelayCommand LoadCommand { get; set; }

        /// <summary>
        ///     Command to turn off the game's auto-target feature.
        /// </summary>
        public ICommand TurnOffAutoTargetCommand { get; }

        /// <summary>
        ///     Command to show the setting that always turns off auto-target.
        /// </summary>
        public ICommand ShowBattleSettingsCommand { get; }

        /// <summary>
        ///     Command to hide the warning until the next one.
        /// </summary>
        public ICommand DismissWarningCommand { get; }

        /// <summary>
        ///     Binding for selecting a PlayOnline process.
        /// </summary>
        public IAsyncRelayCommand SelectProcessCommand { get; set; }

        /// <summary>
        ///     Tells the program to start farming.
        /// </summary>
        public void Start()
        {
            // Return when the user has not selected a process.
            if (FFACE == null)
            {
                AppServices.InformUser("No process has been selected.");
                return;
            }

            if (GameEngine.IsWorking || _isStopping)
            {
                StopEngine();
            }
            else
            {
                StartEngine();
            }
        }

        private void StartEngine()
        {
            var isStarted = GameEngine?.Start() ?? false;
            if (!isStarted) return;
            LogViewModel.Write("Bot now running");
            AppServices.InformUser("Program running.");
            StartPauseHeader = "P_ause";

            // It may have been turned on since the character was selected.
            AutoTargetCheck?.Request();
        }

        private void StopEngine()
        {
            var engine = GameEngine;

            // Waiting a second time for an engine that is already stopping would only block the window.
            var hasStopped = engine == null || (engine.IsWorking ? engine.Stop() : engine.HasStopped);

            if (hasStopped && !_isStopping)
            {
                AppServices.InformUser("Program paused.");
                ShowPaused();
                return;
            }

            AppServices.InformUser(StoppingMessage);
            if (_isStopping) return;
            _isStopping = true;
            _ = ShowPausedOnceStopped(engine);
        }

        /// <summary>
        ///     Waits for an engine that did not stop in time. That includes one stopped by its own thread, as when
        ///     the character dies: it cannot wait for itself.
        /// </summary>
        private async Task ShowPausedOnceStopped(GameEngine engine)
        {
            while (!engine.HasStopped) await Task.Delay(50).ConfigureAwait(false);

            _isStopping = false;

            // Keep a newer message, such as the error that stopped the bot.
            if (StatusBarText == StoppingMessage) AppServices.InformUser("Program paused.");
            ShowPaused();
        }

        private void ShowPaused()
        {
            LogViewModel.Write("Bot now paused");
            StartPauseHeader = "St_art";
        }

        /// <summary>
        ///     Saves the player's data to file.
        /// </summary>
        private void Save()
        {
            try
            {
                if (!_settingsManager.TrySave(Config.Instance))
                {
                    AppServices.InformUser("Failed to save settings.");
                    return;
                }

                AppServices.InformUser("Settings have been saved.");
                LogViewModel.Write("Settings saved");
            }
            catch (InvalidOperationException ex)
            {
                AppServices.InformUser("Failed to save settings.");
                Logger.Log(new LogEntry(LoggingEventType.Error, $"{GetType()}.{nameof(Save)} : Failure on save settings", ex));
            }
        }

        /// <summary>
        ///     Loads easyfarm settings from file.
        /// </summary>
        private void Load()
        {
            try
            {
                // Load the settings.
                var settings = _settingsManager.TryLoad<Config>();

                // Did we fail to load the settings?
                if (settings == null)
                {
                    AppServices.InformUser("Failed to load settings.");
                    return;
                }

                // Inform the user of our success.
                Config.Instance = settings;
                AppServices.SendConfigLoaded();
                AppServices.InformUser("Settings have been loaded.");
                LogViewModel.Write("Settings loaded");
            }
            catch (InvalidOperationException ex)
            {
                AppServices.InformUser("Failed to load settings.");
                Logger.Log(new LogEntry(LoggingEventType.Error, $"{GetType()}.{nameof(Load)} : Failed to load settings", ex));
            }
        }

        /// <summary>
        ///     Selects a process to user for this application.
        /// </summary>
        private async Task SelectProcess()
        {
            MetroWindow window = (MetroWindow)Application.Current.MainWindow;
            SelectCharacterRequestHandler handler = new SelectCharacterRequestHandler(window);
            await handler.Handle();
        }

        /// <summary>
        ///     Shutsdown the program.
        /// </summary>
        private void Exit()
        {
            // Not Shutdown, which the window cannot put off while the bot is still stopping.
            Application.Current.MainWindow?.Close();
        }
    }
}
