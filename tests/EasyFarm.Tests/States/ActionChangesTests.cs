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
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EasyFarm.Classes;
using EasyFarm.States;
using EasyFarm.Tests.TestTypes;
using EasyFarm.UserSettings;
using EasyFarm.ViewModels;
using MemoryAPI;
using Xunit;

namespace EasyFarm.Tests.States
{
    /// <summary>
    ///     Changes the lists on one thread, as the window does, while a state goes through them on another.
    /// </summary>
    [Collection("Session")]
    public class ActionChangesTests : AbstractTestBase, IDisposable
    {
        private readonly Config _previous = Config.Instance;

        public ActionChangesTests()
        {
            Config.Instance = Config.CreateDefault();
            MockConfig.BattleLists = Config.Instance.BattleLists;
        }

        public void Dispose()
        {
            Config.Instance = _previous;
        }

        [Theory]
        [InlineData(typeof(ApproachState), "Pull", false)]
        [InlineData(typeof(BattleState), "Battle", true)]
        [InlineData(typeof(EndState), "End", true)]
        [InlineData(typeof(HealingState), "Healing", true)]
        [InlineData(typeof(PullState), "Pull", true)]
        [InlineData(typeof(SetFightingState), "Pull", false)]
        [InlineData(typeof(StartEngineState), "Battle", false)]
        [InlineData(typeof(StartState), "Start", true)]
        [InlineData(typeof(SummonTrustsState), "Trusts", true)]
        [InlineData(typeof(WeaponskillState), "Weaponskill", true)]
        public async Task AStateCanRunWhileActionsAreMoved(Type type, string name, bool isRun)
        {
            // Not active, so that every action is looked at and none is used.
            var list = MockConfig.BattleLists[name];
            for (var i = 0; i < 20; i++) list.Actions.Add(new BattleAbility());
            var memory = CreateStateMemory();
            memory.Target = FindUnit();
            memory.HasFought = true;
            if (type == typeof(WeaponskillState)) MockEliteAPI.Player.Status = Status.Fighting;
            var state = (IState)Activator.CreateInstance(type, memory);
            var model = new BattlesViewModel();
            var other = MockConfig.BattleLists.First(x => x != list && x.Name != "Trusts");

            using var stop = new CancellationTokenSource();
            var passes = 0;
            var bot = Task.Factory.StartNew(() =>
            {
                while (!stop.IsCancellationRequested)
                {
                    memory.IsEndPending = true;
                    state.Check();
                    if (isRun) state.Run();
                    passes++;
                }
            }, TaskCreationOptions.LongRunning);

            var time = Stopwatch.StartNew();
            while (time.ElapsedMilliseconds < 500 && !bot.IsCompleted)
            {
                var action = list.Actions[0];
                model.MoveAction(action, list, list.Actions.Count);
                model.MoveAction(action, other, 0);
                model.MoveAction(action, list, 0);
            }

            stop.Cancel();
            await bot.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.True(passes > 0);
        }
    }
}
