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
using EasyFarm.Classes;
using EasyFarm.Parsing;
using EasyFarm.UserSettings;
using EasyFarm.ViewModels;
using Xunit;

namespace EasyFarm.Tests.ViewModels
{
    [Collection("Session")]
    public class BattlesViewModelTests : IDisposable
    {
        private readonly Config _previous = Config.Instance;
        private readonly BattlesViewModel _sut;

        public BattlesViewModelTests()
        {
            Config.Instance = Config.CreateDefault();
            _sut = new BattlesViewModel();
            Fill("Battle", "A", "B", "C");
        }

        public void Dispose()
        {
            Config.Instance = _previous;
        }

        [Theory]
        [InlineData("A", 0, "ABC")]
        [InlineData("A", 1, "ABC")]
        [InlineData("A", 2, "BAC")]
        [InlineData("A", 3, "BCA")]
        [InlineData("C", 0, "CAB")]
        [InlineData("C", 2, "ABC")]
        [InlineData("B", -1, "ABC")]
        [InlineData("B", 4, "ABC")]
        public void AnActionMovesWithinItsList(string name, int index, string expected)
        {
            var isMoved = _sut.MoveAction(Find(name), _sut.BattleLists["Battle"], index);

            Assert.Equal(expected, Names("Battle"));
            Assert.Equal(expected != "ABC", isMoved);
        }

        [Theory]
        [InlineData(0, "BXY")]
        [InlineData(1, "XBY")]
        [InlineData(2, "XYB")]
        public void AnActionMovesToAnotherList(int index, string expected)
        {
            Fill("Start", "X", "Y");
            var action = Find("B");

            Assert.True(_sut.MoveAction(action, _sut.BattleLists["Start"], index));

            Assert.Equal(expected, Names("Start"));
            Assert.Equal("AC", Names("Battle"));
            Assert.Same(action, _sut.BattleLists["Start"].Actions[index]);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        public void TheEmptyActionIsReplacedAndAnotherOneIsLeftBehind(int index)
        {
            Fill("Battle", "A");

            _sut.MoveAction(Find("A"), _sut.BattleLists["End"], index);

            Assert.Equal("A", Names("End"));
            Assert.Null(Assert.Single(_sut.BattleLists["Battle"].Actions).Name);
        }

        [Theory]
        [InlineData(AbilityType.Trust, "Battle", "Trusts", true)]
        [InlineData(AbilityType.Trust, "Trusts", "Battle", false)]
        [InlineData(AbilityType.Trust, "Trusts", "Trusts", true)]
        [InlineData(AbilityType.Magic, "Battle", "Trusts", false)]
        [InlineData(AbilityType.Magic, "Trusts", "Battle", true)]
        [InlineData(AbilityType.Unknown, "Battle", "Trusts", false)]
        public void OnlyTrustsCanBeMovedToTheTrusts(AbilityType type, string from, string to, bool isAllowed)
        {
            Fill(from, "A", "B");
            var action = _sut.BattleLists[from].Actions[0];
            action.AbilityType = type;

            Assert.Equal(isAllowed, _sut.CanMove(action, _sut.BattleLists[to]));
            Assert.Equal(isAllowed, _sut.MoveAction(action, _sut.BattleLists[to], _sut.BattleLists[to].Actions.Count));
        }

        [Fact]
        public void AnActionOfAReplacedProfileIsNotMoved()
        {
            var action = Find("A");
            Config.Instance = Config.CreateDefault();

            Assert.False(_sut.MoveAction(action, _sut.BattleLists["Start"], 0));
            Assert.DoesNotContain(action, _sut.BattleLists.Actions);
        }

        private void Fill(string list, params string[] names)
        {
            var actions = _sut.BattleLists[list].Actions;
            actions.Clear();
            foreach (var name in names)
                actions.Add(new BattleAbility { Name = name, AbilityType = AbilityType.Magic });
        }

        private BattleAbility Find(string name)
        {
            return _sut.BattleLists.Actions.Single(x => x.Name == name);
        }

        private string Names(string list)
        {
            return string.Concat(_sut.BattleLists[list].Actions.Select(x => x.Name));
        }
    }
}
