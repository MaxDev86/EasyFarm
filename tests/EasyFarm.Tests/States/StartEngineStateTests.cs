using System;
using EasyFarm.Classes;
using EasyFarm.States;
using EasyFarm.Tests.TestTypes;
using MemoryAPI.Chat;
using Xunit;

namespace EasyFarm.Tests.States
{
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

        private void WriteChat()
        {
            MockEliteAPI.Chat.ChatEntries.Enqueue(new ChatEntry { Text = "test", Timestamp = DateTime.Now });
        }
    }
}
