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
using System.Linq;
using System.Windows.Input;
using EasyFarm.Classes;
using EasyFarm.Infrastructure;
using EasyFarm.Parsing;
using EasyFarm.UserSettings;
using CommunityToolkit.Mvvm.Input;

namespace EasyFarm.ViewModels
{
    public class BattlesViewModel : ViewModelBase
    {
        public BattlesViewModel()
        {
            AddActionCommand = new RelayCommand(AddAction);
            DeleteActionCommand = new RelayCommand(DeleteAction);
            ClearActionsCommand = new RelayCommand(ClearActions);
            ViewName = "Battles";
            AppServices.RegisterEvent<Events.ConfigLoadedEvent>(this, x => RefreshViewModel());
        }

        private void RefreshViewModel()
        {
            // They belong to the replaced settings, where changes would be lost.
            SelectedAbility = null;
            SelectedList = null;

            OnPropertyChanged(nameof(BattleLists));
            OnPropertyChanged(nameof(SelectedAbility));
            OnPropertyChanged(nameof(SelectedList));
        }

        public BattleLists BattleLists
        {
            get { return Config.Instance.BattleLists; }
            set { SetProperty(ref Config.Instance.BattleLists, value); }
        }

        /// <summary>
        ///     The currently selected ability.
        /// </summary>
        public BattleAbility SelectedAbility { get; set; }

        /// <summary>
        ///     The currently selected list.
        /// </summary>
        public BattleList SelectedList { get; set; }

        /// <summary>
        ///     Action to add an new move to the currently selected list.
        /// </summary>
        public ICommand AddActionCommand { get; set; }

        /// <summary>
        ///     Action to delete an existing move from the currently selected list.
        /// </summary>
        public ICommand DeleteActionCommand { get; set; }

        /// <summary>
        ///     Action to clear all moves from the currently selected list.
        /// </summary>
        public ICommand ClearActionsCommand { get; set; }

        /// <summary>
        ///     Finds the list containing the given battle ability.
        /// </summary>
        /// <param name="ability"></param>
        /// <returns></returns>
        public BattleList FindListContainingAbility(BattleAbility ability)
        {
            return Config.Instance.BattleLists
                .FirstOrDefault(x => x.Actions.Contains(ability));
        }

        /// <summary>
        ///     Add an move to the currently selected list.
        /// </summary>
        private void AddAction()
        {
            // Check to see if an ability is selected. If so, find the list with which to add the 
            // new ability under.
            if (SelectedAbility != null)
            {
                SelectedList = FindListContainingAbility(SelectedAbility);
            }

            // Now, if the user has either selected an ability or a list,
            // add the new ability. 
            if (SelectedList != null)
            {
                var action = new BattleAbility();
                SelectedList.Actions.Add(action);
            }
        }

        /// <summary>
        ///     Remove an move from the currently selected list.
        /// </summary>
        private void DeleteAction()
        {
            // Check if the user has selected an ability, do nothing if not. 
            if (SelectedAbility != null)
            {
                // Get the list with the selected ability in it. 
                if (SelectedList == null)
                {
                    SelectedList = FindListContainingAbility(SelectedAbility);
                }

                // Remove the selected item from the list. 
                if (SelectedList != null)
                {
                    // Removed the selected ability. 
                    SelectedList.Actions.Remove(SelectedAbility);

                    // Ensure there is atleast one ability. 
                    KeepOne();
                }
            }
        }

        /// <summary>
        ///     Clear the currently selected list.
        /// </summary>
        private void ClearActions()
        {
            // If the user has not selected a list...
            if (SelectedList == null)
            {
                // If they've selected an ability, use the list containing that ability. 
                if (SelectedAbility != null)
                {
                    SelectedList = FindListContainingAbility(SelectedAbility);
                }
            }

            // If they've selected a list or we've found a list containing an ability... 
            if (SelectedList != null)
            {
                // Remove all list items. 
                SelectedList.Actions.Clear();

                // Ensure there is atleast one ability. 
                KeepOne();
            }
        }

        /// <summary>
        ///     Ensures a list has at least one ability item in it.
        /// </summary>
        public void KeepOne()
        {
            KeepOne(SelectedList);
        }

        private static void KeepOne(BattleList list)
        {
            if (list != null && !list.Actions.Any()) list.Actions.Add(new BattleAbility());
        }

        /// <summary>
        ///     Whether an action may be moved to a list. Trusts and other actions do not mix: the bot waits for
        ///     everything in the trusts list to join the party before it fights.
        /// </summary>
        public bool CanMove(BattleAbility action, BattleList target)
        {
            var source = FindListContainingAbility(action);
            if (source == null || !BattleLists.Contains(target)) return false;
            if (source == target || IsBlank(action)) return true;
            return target.Name == "Trusts" == (action.AbilityType == AbilityType.Trust);
        }

        /// <summary>
        ///     Moves an action within its list or to another one.
        /// </summary>
        /// <param name="action"></param>
        /// <param name="target"></param>
        /// <param name="index">The action it goes in front of, or the number of actions to put it at the end.</param>
        /// <returns>Whether the action was moved.</returns>
        public bool MoveAction(BattleAbility action, BattleList target, int index)
        {
            if (!CanMove(action, target) || index < 0 || index > target.Actions.Count) return false;

            var source = FindListContainingAbility(action);
            var oldIndex = source.Actions.IndexOf(action);

            if (source == target)
            {
                // Those below move up when the action is taken out.
                var newIndex = index > oldIndex ? index - 1 : index;
                if (newIndex == oldIndex) return false;
                source.Actions.Move(oldIndex, newIndex);
                return true;
            }

            var isPlaceholder = target.Actions.Count == 1 && IsBlank(target.Actions[0]);
            source.Actions.RemoveAt(oldIndex);
            target.Actions.Insert(index, action);
            if (isPlaceholder) target.Actions.RemoveAt(index == 0 ? 1 : 0);
            KeepOne(source);

            AppServices.InformUser("{0}", DescribeMove(action, target));
            return true;
        }

        private static string DescribeMove(BattleAbility action, BattleList target)
        {
            var name = IsBlank(action) ? "New Action" : action.Name;
            if (target.Name == "Pull" && action.IsEnabled)
                return $"{name} moved to Pull: the bot now pulls before it walks up to a monster.";
            if ((target.Name == "Healing" || target.Name == "End") && action.IsUsedOnTarget)
                return $"{name} moved to {target.Name}, which does not select a monster to use it on.";
            return $"{name} moved to {target.Name}.";
        }

        /// <summary>An action that was added but not filled in yet.</summary>
        private static bool IsBlank(BattleAbility action)
        {
            return string.IsNullOrWhiteSpace(action.Name) && string.IsNullOrWhiteSpace(action.Command);
        }
    }
}