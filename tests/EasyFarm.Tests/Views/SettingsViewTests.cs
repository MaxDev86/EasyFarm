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
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using EasyFarm.Classes;
using EasyFarm.Infrastructure;
using EasyFarm.UserSettings;
using EasyFarm.ViewModels;
using EasyFarm.Views;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EasyFarm.Tests.Views
{
    [Collection("Session")]
    public class SettingsViewTests
    {
        [Fact]
        public void AutoTargetCanBeTurnedOffInTheSettings()
        {
            ExceptionDispatchInfo error = null;
            var previous = Config.Instance;
            var thread = new Thread(() =>
            {
                try
                {
                    Config.Instance = Config.CreateDefault();
                    var view = new SettingsView { DataContext = new SettingsViewModel() };
                    var expander = ((StackPanel)((ScrollViewer)view.Content).Content).Children.OfType<Expander>()
                        .Single(x => Equals(x.Header, "Battle Settings"));

                    // The options are only connected once they are shown.
                    expander.IsExpanded = true;
                    view.Measure(new Size(400, 400));
                    view.Arrange(new Rect(0, 0, 400, 400));
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    var option = ((UniformGrid)expander.Content).Children.OfType<CheckBox>()
                        .Single(x => Equals(x.Content, "Turn Off Auto-Target"));
                    Assert.False(option.IsChecked);

                    option.IsChecked = true;
                    Assert.True(Config.Instance.TurnOffAutoTarget);

                    ((SettingsViewModel)view.DataContext).RestoreDefaultsCommand.Execute(null);
                    Assert.False(option.IsChecked);
                    Assert.False(Config.Instance.TurnOffAutoTarget);
                }
                catch (Exception ex)
                {
                    error = ExceptionDispatchInfo.Capture(ex);
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            Config.Instance = previous;
            error?.Throw();
        }

        [Fact]
        public void TheWarningBarOpensTheBattleSettings()
        {
            ExceptionDispatchInfo error = null;
            var thread = new Thread(() =>
            {
                using var container = new ServiceCollection().AddEasyFarm().BuildServiceProvider();
                var master = container.GetRequiredService<MasterViewModel>();
                try
                {
                    var main = (MainViewModel)master.ViewModel;
                    Assert.IsNotType<SettingsViewModel>(main.ViewModels[main.SelectedIndex]);

                    master.ShowBattleSettingsCommand.Execute(null);
                    var settings = Assert.IsType<SettingsViewModel>(main.ViewModels[main.SelectedIndex]);

                    // As in the window, where the tab's view is only created once the tab is shown.
                    var host = new ContentControl { Content = settings, ContentTemplate = CreateTemplate() };
                    Arrange(host);
                    var view = FindChild<SettingsView>(host);
                    var scroller = (ScrollViewer)view.Content;
                    var expanders = ((StackPanel)scroller.Content).Children.OfType<Expander>().ToList();
                    Assert.Equal(new object[] { "Battle Settings" }, expanders.Where(x => x.IsExpanded).Select(x => x.Header));

                    // Already open, but scrolled out of sight.
                    expanders.ForEach(x => x.IsExpanded = true);
                    Arrange(host);
                    scroller.ScrollToBottom();
                    Arrange(host);
                    Assert.True(scroller.VerticalOffset > 50);

                    master.ShowBattleSettingsCommand.Execute(null);
                    Arrange(host);
                    Assert.True(expanders[0].IsExpanded);
                    Assert.True(scroller.VerticalOffset < 10);

                    expanders[0].IsExpanded = false;
                    Assert.False(settings.AreBattleSettingsExpanded);
                }
                catch (Exception ex)
                {
                    error = ExceptionDispatchInfo.Capture(ex);
                }
                finally
                {
                    AppServices.EventAggregator.UnregisterAll(master);
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            error?.Throw();
        }

        private static DataTemplate CreateTemplate()
        {
            return new DataTemplate { VisualTree = new FrameworkElementFactory(typeof(SettingsView)) };
        }

        private static void Arrange(UIElement element)
        {
            for (var pass = 0; pass < 3; pass++)
            {
                element.Measure(new Size(400, 120));
                element.Arrange(new Rect(0, 0, 400, 120));
                element.UpdateLayout();
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            }
        }

        private static T FindChild<T>(DependencyObject parent) where T : DependencyObject
        {
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                var found = child as T ?? FindChild<T>(child);
                if (found != null) return found;
            }

            return null;
        }
    }
}
