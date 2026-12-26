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
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using EasyFarm.Classes;
using EasyFarm.Parsing;
using EasyFarm.Persistence;
using EasyFarm.Tests.TestTypes;
using EasyFarm.Views;
using Xunit;

namespace EasyFarm.Tests.Classes
{
    public class BattleAbilityTargetTests : AbstractTestBase
    {
        [Theory]
        [InlineData("/magic \"Cure II\" <me>", TargetType.Enemy, "/magic \"Cure II\" <t>")]
        [InlineData("/magic Cure <t>", TargetType.Self, "/magic Cure <me>")]
        [InlineData("/magic Cure <me>", TargetType.Unknown, "/magic Cure <me>")]
        [InlineData("/magic Cure Someone", TargetType.Enemy, "/magic Cure Someone")]
        [InlineData(null, TargetType.Enemy, null)]
        public void TheCommandUsesTheChosenTargetInAnyOrder(string command, TargetType target, string expected)
        {
            Assert.Equal(expected, new BattleAbility { Command = command, TargetType = target }.Command);
            Assert.Equal(expected, new BattleAbility { TargetType = target, Command = command }.Command);
        }

        [Fact]
        public void TheChosenTargetIsSaved()
        {
            var path = Path.Combine(Environment.CurrentDirectory, Path.GetRandomFileName());
            Serialization.Serialize(path, new BattleAbility { Command = "/magic Cure <me>", TargetType = TargetType.Enemy });

            var action = Serialization.Deserialize<BattleAbility>(path);
            File.Delete(path);

            Assert.Equal(TargetType.Enemy, action.TargetType);
            Assert.Equal("/magic Cure <t>", action.Command);
        }

        [Fact]
        public void ACureSetToEnemyIsCastOnTheMonster()
        {
            var cure = FindAbility();
            cure.AbilityType = AbilityType.Magic;
            cure.Command = "/magic Cure <me>";
            cure.TargetType = TargetType.Enemy;

            new Executor(MockEliteAPI.AsMemoryApi()).UseTargetedActions(new List<BattleAbility> { cure }, FindUnit());

            Assert.Equal("/magic Cure <t>", MockEliteAPI.Windower.LastCommand);
        }

        [Fact]
        public void TheTargetCanBeChosenInTheWindow()
        {
            RunOnUiThread(() =>
            {
                var cure = new BattleAbility { Command = "/magic Cure <me>", TargetType = TargetType.Self };
                var view = new AbilityView { DataContext = cure };
                view.Measure(new Size(600, 600));
                view.Arrange(new Rect(0, 0, 600, 600));
                view.UpdateLayout();
                var targets = Descendants(view).OfType<ComboBox>().Single(x => x.Items.Contains(TargetType.Enemy));

                Assert.Equal(TargetType.Self, targets.SelectedItem);
                targets.SelectedItem = TargetType.Enemy;

                Assert.Equal("/magic Cure <t>", cure.Command);
            });
        }

        private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
        {
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                yield return child;
                foreach (var descendant in Descendants(child)) yield return descendant;
            }
        }

        private static void RunOnUiThread(Action action)
        {
            ExceptionDispatchInfo failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    failure = ExceptionDispatchInfo.Capture(ex);
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            failure?.Throw();
        }
    }
}
