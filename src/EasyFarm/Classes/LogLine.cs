namespace EasyFarm.Classes
{
    /// <summary>
    /// One line of the Log tab. A class, because lines with the same text must be selectable separately.
    /// </summary>
    public class LogLine
    {
        public LogLine(string text)
        {
            Text = text;
        }

        public string Text { get; }

        public override string ToString()
        {
            return Text;
        }
    }
}
