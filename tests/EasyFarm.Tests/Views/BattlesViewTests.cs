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
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using EasyFarm.Classes;
using EasyFarm.Parsing;
using EasyFarm.UserSettings;
using EasyFarm.ViewModels;
using EasyFarm.Views;
using GongSolutions.Wpf.DragDrop;
using Newtonsoft.Json;
using Xunit;
using DragDrop = GongSolutions.Wpf.DragDrop.DragDrop;

namespace EasyFarm.Tests.Views
{
    /// <summary>
    ///     Drags with positions in the real window, but without a mouse.
    /// </summary>
    [Collection("Session")]
    public class BattlesViewTests
    {
        [Theory]
        [InlineData("A", "C", 0.9, "Battle", "BCA")]
        [InlineData("A", "C", 0.1, "Battle", "BAC")]
        [InlineData("C", "A", 0.1, "Battle", "CAB")]
        [InlineData("C", "A", 0.6, "Battle", "ACB")]
        [InlineData("B", "X", 0.1, "Start", "BX")]
        [InlineData("B", "X", 0.9, "Start", "XB")]
        [InlineData("B", "Start", 0.5, "Start", "XB")] // On the name of the list.
        [InlineData("B", "End", 0.5, "End", "B")] // The list is closed.
        public void AnActionLandsWhereItIsDropped(string dragged, string onto, double height, string list, string expected)
        {
            Run((view, tree) =>
            {
                var action = Find(dragged);
                var before = JsonConvert.SerializeObject(action);

                var effect = Drag(view, tree, action, FindRow(tree, onto), height);

                Assert.Equal(DragDropEffects.Move, effect);
                Assert.Equal(expected, string.Concat(Config.Instance.BattleLists[list].Actions.Select(x => x.Name)));
                Assert.Equal(before, JsonConvert.SerializeObject(action));
                Assert.Same(action, tree.SelectedItem);
                Assert.Same(action, ((BattlesViewModel)view.DataContext).SelectedAbility);
            });
        }

        [Fact]
        public void AnActionCannotBeDroppedOnTheTrusts()
        {
            Run((view, tree) =>
            {
                Assert.Equal(DragDropEffects.None, Drag(view, tree, Find("A"), FindRow(tree, "Trusts"), 0.5));
                Assert.Contains(Find("A"), Config.Instance.BattleLists["Battle"].Actions);
            });
        }

        [Fact]
        public void OnlyActionsCanBeDragged()
        {
            Run((view, tree) =>
            {
                var handler = DragDrop.GetDragHandler(tree);
                Assert.True(handler.CanStartDrag(CreateDrag(tree, FindRow(tree, "A"))));
                Assert.False(handler.CanStartDrag(CreateDrag(tree, FindRow(tree, "Battle"))));
            });
        }

        private static DragDropEffects Drag(BattlesView view, TreeView tree, BattleAbility action, FrameworkElement row, double height)
        {
            var drag = CreateDrag(tree, FindRow(tree, action.Name));
            drag.Data = drag.SourceItem;
            Assert.Same(action, drag.Data);

            var position = row.TranslatePoint(new Point(row.ActualWidth / 2, row.ActualHeight * height), tree);
            var args = (DragEventArgs)typeof(DragEventArgs)
                .GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic).Single()
                .Invoke(new object[] { new DataObject(DragDrop.DataFormat.Name, action), DragDropKeyStates.LeftMouseButton, DragDropEffects.All, tree, position });
            args.RoutedEvent = System.Windows.DragDrop.DragOverEvent;
            args.Source = tree.InputHitTest(position);

            var drop = new DropInfo(tree, args, drag, EventType.Bubbled);
            var handler = DragDrop.GetDropHandler(tree);
            handler.DragOver(drop);
            if (drop.Effects != DragDropEffects.None) handler.Drop(drop);
            return drop.Effects;
        }

        private static DragInfo CreateDrag(TreeView tree, FrameworkElement row)
        {
            var center = new Point(row.ActualWidth / 2, row.ActualHeight / 2);
            return new DragInfo(tree, row, MouseButton.Left, x => row.TranslatePoint(center, (UIElement)x));
        }

        /// <summary>The text of an action or a list.</summary>
        private static FrameworkElement FindRow(DependencyObject parent, string text)
        {
            for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
                if (child is TextBlock block && block.Text == text) return block;
                var row = FindRow(child, text);
                if (row != null) return row;
            }

            return null;
        }

        private static BattleAbility Find(string name)
        {
            return Config.Instance.BattleLists.Actions.Single(x => x.Name == name);
        }

        private static void Run(Action<BattlesView, TreeView> test)
        {
            ExceptionDispatchInfo error = null;
            var previous = Config.Instance;
            var thread = new Thread(() =>
            {
                try
                {
                    Config.Instance = Config.CreateDefault();
                    Fill("Start", "X");
                    Fill("Battle", "A", "B", "C");
                    var view = new BattlesView { DataContext = new BattlesViewModel() };

                    // Positions can only be looked up in a window; this one is never shown.
                    using var window = new HwndSource(new HwndSourceParameters("test", 800, 800) { WindowStyle = 0 });
                    window.RootVisual = view;
                    view.UpdateLayout();
                    var tree = (TreeView)view.FindName("Master");
                    foreach (var name in new[] { "Start", "Battle" })
                        ((TreeViewItem)tree.ItemContainerGenerator.ContainerFromItem(Config.Instance.BattleLists[name])).IsExpanded = true;
                    view.UpdateLayout();
                    test(view, tree);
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

        private static void Fill(string list, params string[] names)
        {
            var actions = Config.Instance.BattleLists[list].Actions;
            actions.Clear();
            foreach (var name in names)
                actions.Add(new BattleAbility
                {
                    Name = name,
                    AbilityType = AbilityType.Magic,
                    Command = $"/magic {name} <t>",
                    TargetType = TargetType.Enemy,
                    UsageLimit = 2,
                    Distance = 20,
                    IsEnabled = true
                });
        }
    }
}
