using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using EasyFarm.Classes;
using EasyFarm.Logging;
using EasyFarm.ViewModels;

namespace EasyFarm.Infrastructure
{
    /// <summary>
    /// Keeps the main window open until the session is closed. Ending the process while the bot is still
    /// stopping would leave the character running, as its thread could not release the keys any more.
    /// </summary>
    public class SessionCloser
    {
        /// <summary>
        /// How often the window stays open for a session that does not close. After that the program ends
        /// anyway, by way of <see cref="CloseNow"/>.
        /// </summary>
        private const int MaxRefusals = 2;

        private readonly Window _window;
        private int _refusals;

        public SessionCloser(Window window)
        {
            _window = window;
            _window.Closing += OnClosing;
        }

        /// <summary>
        /// Time between two attempts, in which the window can respond.
        /// </summary>
        public TimeSpan RetryInterval { get; set; } = TimeSpan.FromSeconds(1);

        /// <summary>
        /// Closes the session when the program can no longer be kept open. The keys are released and the settings
        /// saved even when the bot does not stop.
        /// </summary>
        public static void CloseNow()
        {
            if (ViewModelBase.CloseSession()) return;

            Logger.Log(new LogEntry(LoggingEventType.Warning, "Exiting although the session could not be closed; releasing the keys"));
            ViewModelBase.AbandonSession();
        }

        private void OnClosing(object sender, CancelEventArgs e)
        {
            if (e.Cancel || _refusals >= MaxRefusals || ViewModelBase.CloseSession()) return;

            _refusals++;
            e.Cancel = true;
            LogViewModel.Write("The bot is still stopping; the program will close by itself");
            AppServices.InformUser("Still stopping. The program will close in a moment.");
            CloseLater();
        }

        private void CloseLater()
        {
            var timer = new DispatcherTimer(DispatcherPriority.Background, _window.Dispatcher) { Interval = RetryInterval };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                _window.Close();
            };
            timer.Start();
        }
    }
}
