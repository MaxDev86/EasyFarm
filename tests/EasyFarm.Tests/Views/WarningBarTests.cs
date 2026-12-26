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
using System.Windows.Threading;
using EasyFarm.Classes;
using EasyFarm.ViewModels;
using EasyFarm.Views;
using Xunit;

namespace EasyFarm.Tests.Views
{
    [Collection("Session")]
    public class WarningBarTests
    {
        [Fact]
        public void TheBarIsOnlyThereWithAWarningAndShowsAllOfIt()
        {
            ExceptionDispatchInfo error = null;
            var thread = new Thread(() =>
            {
                var master = new MasterViewModel(null);
                try
                {
                    var bar = new WarningBar { DataContext = master };
                    Assert.Equal(0, MeasureHeight(bar));

                    AppServices.SendAutoTarget(true);
                    Assert.True(MeasureHeight(bar) > 0);

                    var panel = (DockPanel)((Border)bar.Content).Child;
                    var text = panel.Children.OfType<TextBlock>().Single();
                    Assert.Equal(AutoTargetCheck.Warning, text.Text);
                    Assert.Equal(TextWrapping.Wrap, text.TextWrapping);
                    Assert.Equal(new[] { master.DismissWarningCommand, master.TurnOffAutoTargetCommand, master.ShowBattleSettingsCommand },
                        panel.Children.OfType<Button>().Select(x => x.Command));

                    AppServices.SendAutoTarget(false);
                    Assert.Equal(0, MeasureHeight(bar));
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

        private static double MeasureHeight(UIElement bar)
        {
            // Bindings are updated by the dispatcher.
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            bar.Measure(new Size(650, double.PositiveInfinity));
            return bar.DesiredSize.Height;
        }
    }
}
