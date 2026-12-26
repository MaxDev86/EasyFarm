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
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using EasyFarm.Classes;
using EasyFarm.ViewModels;

namespace EasyFarm.Views
{
    /// <summary>
    ///     Interaction logic for BattlesView.xaml
    /// </summary>
    public partial class BattlesView
    {
        public BattlesView()
        {
            InitializeComponent();

            var dragDrop = new ActionDragDrop(this);
            GongSolutions.Wpf.DragDrop.DragDrop.SetDragHandler(Master, dragDrop);
            GongSolutions.Wpf.DragDrop.DragDrop.SetDropHandler(Master, dragDrop);
        }

        /// <summary>
        ///     Moves an action and keeps it selected.
        /// </summary>
        public void MoveAction(BattleAbility action, BattleList list, int index)
        {
            var model = DataContext as BattlesViewModel;
            if (model == null || !model.MoveAction(action, list, index)) return;

            var parent = Master.ItemContainerGenerator.ContainerFromItem(list) as TreeViewItem;
            if (parent == null) return;

            // The item is only created once its list is open and laid out.
            parent.IsExpanded = true;
            Master.UpdateLayout();
            var item = parent.ItemContainerGenerator.ContainerFromItem(action) as TreeViewItem;
            if (item == null) return;

            item.IsSelected = true;
            item.Focus();
            item.BringIntoView();
        }

        private void Master_OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            // Together with Alt, the key is reported as a system key.
            if (Keyboard.Modifiers != ModifierKeys.Alt || e.SystemKey != Key.Up && e.SystemKey != Key.Down) return;

            var model = DataContext as BattlesViewModel;
            var action = Master.SelectedItem as BattleAbility;
            if (model == null || action == null) return;

            // The place is counted before the action is taken out, so one down is two further.
            var list = model.FindListContainingAbility(action);
            var index = list.Actions.IndexOf(action) + (e.SystemKey == Key.Up ? -1 : 2);
            MoveAction(action, list, index);
            e.Handled = true;
        }

        private void Master_OnSelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            var model = DataContext as BattlesViewModel;
            if (model == null) return;

            model.SelectedAbility = e.NewValue as BattleAbility;
            model.SelectedList = e.NewValue as BattleList;

            Details.DataContext = (e.NewValue as BattleAbility);
            Details.IsEnabled = model.SelectedAbility != null;
        }
    }
}