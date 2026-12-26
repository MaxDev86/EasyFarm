using EasyFarm.Classes;
using Xunit;

namespace EasyFarm.Tests.Classes
{
    public class TextPatternTests
    {
        [Theory]
        [InlineData("Goblin Thug", "goblin", true)]
        [InlineData("Goblin Thug", "^Thug", false)]
        [InlineData("Goblin Thug", "Goblin (Thug|Smithy)", true)]
        [InlineData("Goblin Thug", "Goblin (", false)] // Not a valid expression from here on.
        [InlineData("Goblin (Elite)", "goblin (", true)]
        [InlineData("Goblin Thug", "*", false)]
        [InlineData("Goblin Thug", "[", false)]
        public void PatternsAreExpressionsOrPlainText(string text, string pattern, bool isMatch)
        {
            Assert.Equal(isMatch, TextPattern.IsMatch(text, pattern));
            Assert.Equal(isMatch, TextPattern.IsMatch(text, pattern));
        }
    }
}
