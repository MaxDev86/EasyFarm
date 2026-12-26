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
using EasyFarm.Classes;
using EasyFarm.ViewModels;
using GongSolutions.Wpf.DragDrop;

namespace EasyFarm.Views
{
    /// <summary>
    ///     Lets actions be dragged within the battle lists and between them.
    /// </summary>
    public class ActionDragDrop : DefaultDragHandler, IDropTarget
    {
        private readonly BattlesView _view;

        public ActionDragDrop(BattlesView view)
        {
            _view = view;
        }

        private BattlesViewModel Model => _view.DataContext as BattlesViewModel;

        /// <summary>Only actions can be dragged, not the lists.</summary>
        public override bool CanStartDrag(IDragInfo dragInfo)
        {
            return dragInfo.SourceItem is BattleAbility;
        }

        public void DragOver(IDropInfo dropInfo)
        {
            dropInfo.Effects = DragDropEffects.None;
            dropInfo.DropTargetAdorner = null;

            var action = dropInfo.Data as BattleAbility;
            if (action == null || !TryFindPlace(dropInfo, out var list, out _)) return;

            if (!Model.CanMove(action, list))
            {
                AppServices.InformUser("Only trusts can be in the Trusts list, and only there.");
                return;
            }

            dropInfo.Effects = DragDropEffects.Move;
            dropInfo.DropTargetAdorner = dropInfo.TargetItem is BattleList
                ? DropTargetAdorners.Highlight
                : DropTargetAdorners.Insert;
        }

        public void Drop(IDropInfo dropInfo)
        {
            if (dropInfo.Data is BattleAbility action && TryFindPlace(dropInfo, out var list, out var index))
                _view.MoveAction(action, list, index);
        }

        private bool TryFindPlace(IDropInfo dropInfo, out BattleList list, out int index)
        {
            list = dropInfo.TargetItem as BattleList;
            index = 0;
            if (Model == null) return false;

            // On the name of a list, which may be collapsed: at its end.
            if (list != null)
            {
                index = list.Actions.Count;
                return true;
            }

            var neighbor = dropInfo.TargetItem as BattleAbility;
            list = neighbor == null ? null : Model.FindListContainingAbility(neighbor);
            if (list == null) return false;

            index = list.Actions.IndexOf(neighbor);
            if (dropInfo.InsertPosition.HasFlag(RelativeInsertPosition.AfterTargetItem)) index++;
            return true;
        }
    }
}
