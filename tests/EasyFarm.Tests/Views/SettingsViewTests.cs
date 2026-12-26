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
using System.Windows.Threading;
using EasyFarm.UserSettings;
using EasyFarm.ViewModels;
using EasyFarm.Views;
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
    }
}
