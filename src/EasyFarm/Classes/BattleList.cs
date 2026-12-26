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
using EasyFarm.Infrastructure;
using CommunityToolkit.Mvvm.ComponentModel;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using EasyFarm.Parsing;
using Newtonsoft.Json;


namespace EasyFarm.Classes
{
    public class BattleList : ObservableObject
    {
        private string _name;
        private ObservableCollection<BattleAbility> _value;
        private volatile BattleAbility[] _currentActions = new BattleAbility[0];

        public BattleList()
        {
        }

        public BattleList(string name)
        {
            _name = name;
            Actions = new ObservableCollection<BattleAbility> {new BattleAbility()};
        }

        public string Name
        {
            get { return _name; }
            set { SetProperty(ref _name, value); }
        }

        /// <summary>
        ///     The actions as shown in the window, whose thread is the only one that may read or change this
        ///     collection. The bot uses <see cref="CurrentActions"/>.
        /// </summary>
        public ObservableCollection<BattleAbility> Actions
        {
            get {
                return _value;
            }
            set
            {
                if (_value != null)
                {
                    _value.CollectionChanged -= OnActionsChanged;
                    foreach (var action in _value) action.PropertyChanged -= OnActionChanged;
                }

                SetProperty(ref _value, value);
                _currentActions = value?.ToArray() ?? new BattleAbility[0];
                if (value == null) return;

                value.CollectionChanged += OnActionsChanged;
                foreach (var action in value) Watch(action);
            }
        }

        /// <summary>
        ///     A copy of the actions that is replaced, never changed, when they change. The bot can go through it on
        ///     its own thread while the user adds, moves or removes actions.
        /// </summary>
        [JsonIgnore]
        public IReadOnlyList<BattleAbility> CurrentActions => _currentActions;

        /// <summary>
        ///     The <see cref="CurrentActions"/> that can be used in this list. Profiles may contain others.
        /// </summary>
        [JsonIgnore]
        public IEnumerable<BattleAbility> UsableActions => CurrentActions.Where(IsUsable);

        /// <summary>
        ///     Whether the action is one the bot can use in this list. It waits for everything in the trusts list to
        ///     join the party, which only trusts can do. Elsewhere, it would summon trusts that are already there.
        /// </summary>
        internal bool IsUsable(BattleAbility action)
        {
            return Name == "Trusts" == (action.AbilityType == AbilityType.Trust);
        }

        /// <summary>
        ///     Why an action cannot be used in this list, to go after its name.
        /// </summary>
        internal string UnusableReason => Name == "Trusts"
            ? "only trusts can be used in the Trusts list. Auto-Fill it if it is one."
            : "trusts can only be used in the Trusts list. Move it there.";

        private void Watch(BattleAbility action)
        {
            action.PropertyChanged -= OnActionChanged;
            action.PropertyChanged += OnActionChanged;
        }

        private void OnActionsChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            _currentActions = _value.ToArray();

            if (e.Action == NotifyCollectionChangedAction.Move) return;
            foreach (var action in e.OldItems?.Cast<BattleAbility>() ?? Enumerable.Empty<BattleAbility>())
                action.PropertyChanged -= OnActionChanged;
            foreach (var action in e.NewItems?.Cast<BattleAbility>() ?? Enumerable.Empty<BattleAbility>())
                Watch(action);
        }

        /// <summary>Turns off an action that was activated in, or changed to, something the list cannot use.</summary>
        private void OnActionChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(BattleAbility.IsEnabled) && e.PropertyName != nameof(BattleAbility.AbilityType)) return;

            // An empty one may be activated before it is filled in. Clearing the list does not report what it removed.
            var action = (BattleAbility)sender;
            if (!action.IsEnabled || action.IsBlank || IsUsable(action) || !Actions.Contains(action)) return;

            action.IsEnabled = false;
            AppServices.InformUser("{0} was turned off: {1}", action.DisplayName, UnusableReason);
        }
    }
}