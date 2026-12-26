using EasyFarm.Classes;
using EasyFarm.Tests.TestTypes;
using Xunit;

namespace EasyFarm.Tests.Classes
{
    public class ActionPatternTests : AbstractTestBase
    {
        [Fact]
        public void AnInvalidMonsterNameDoesNotFail()
        {
            var action = FindAbility();
            action.TargetName = "Mandragora (";

            Assert.False(ActionFilters.IsForTarget(action, FindUnit()));
        }

        [Fact]
        public void AnInvalidStatusEffectDoesNotFail()
        {
            var action = FindAbility();
            action.StatusEffect = "Dia (";
            action.TriggerOnEffectPresent = true;
            MockEliteAPI.Player.StatusEffects = new[] { MemoryAPI.StatusEffect.Dia };

            Assert.False(ActionFilters.BuffingFilter(MockEliteAPI.AsMemoryApi(), action));
        }
    }
}
