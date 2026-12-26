using System;
using EasyFarm.Classes;
using EasyFarm.States;
using EasyFarm.Tests.TestTypes;
using MemoryAPI.Chat;
using System.Linq;
using EasyFarm.ViewModels;
using Xunit;

namespace EasyFarm.Tests.States
{
    /// <summary>
    /// Reads the log, to which tests that run at the same time would write.
    /// </summary>
    [Collection("Session")]
    public class StartEngineStateTests : AbstractTestBase
    {
        [Fact]
        public void ChatFromBeforeTheStartDoesNotTriggerActions()
        {
            var actions = MockConfig.BattleLists["Battle"].Actions;
            actions.Clear();
            var action = FindAbility();
            action.ChatEvent = "test";
            actions.Add(action);
            WriteChat();
            Assert.True(ActionFilters.BuffingFilter(MockEliteAPI.AsMemoryApi(), action));

            new StartEngineState(CreateStateMemory()).Check();
            Assert.False(ActionFilters.BuffingFilter(MockEliteAPI.AsMemoryApi(), action));

            WriteChat();
            Assert.True(ActionFilters.BuffingFilter(MockEliteAPI.AsMemoryApi(), action));
        }

        [Fact]
        public void ARenamedActionIsReportedUntilItIsAutoFilled()
        {
            var action = FindAbility();
            action.Command = "/jobability Provoke <t>";
            action.Name = "Renamed action";
            MockConfig.BattleLists["Start"].Actions.Add(action);

            new StartEngineState(CreateStateMemory()).Check();

            Assert.Contains(new LogViewModel().LoggedItems.ToList(), x => x.ToString().Contains("Skipping Renamed action: its name was changed"));
        }

        [Fact]
        public void AnActionThatIsNotATrustIsReported()
        {
            var action = FindAbility();
            action.Name = "Not a trust";
            MockConfig.BattleLists["Trusts"].Actions.Add(action);

            new StartEngineState(CreateStateMemory()).Check();

            Assert.Contains(new LogViewModel().LoggedItems.ToList(), x => x.ToString().Contains("Skipping Not a trust: only trusts"));
        }

        [Fact]
        public void ATrustInAnotherListIsReported()
        {
            var action = FindAbility();
            action.Name = "Misplaced trust";
            action.AbilityType = EasyFarm.Parsing.AbilityType.Trust;
            MockConfig.BattleLists["Pull"].Actions.Add(action);

            new StartEngineState(CreateStateMemory()).Check();

            Assert.Contains(new LogViewModel().LoggedItems.ToList(), x => x.ToString().Contains("Skipping Misplaced trust: trusts can only"));
        }

        private void WriteChat()
        {
            MockEliteAPI.Chat.ChatEntries.Enqueue(new ChatEntry { Text = "test", Timestamp = DateTime.Now });
        }
    }
}
