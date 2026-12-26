using System;
using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using EasyFarm.ViewModels;

namespace EasyFarm.Classes
{
    /// <summary>
    /// Compares names with what the user entered, which may be a regular expression.
    /// </summary>
    public static class TextPattern
    {
        private static readonly ConcurrentDictionary<string, Regex> Cache = new ConcurrentDictionary<string, Regex>();

        /// <summary>
        /// Whether any part of the text matches, ignoring case. A pattern that is not a valid regular
        /// expression, such as "Goblin (", is searched for as it is written.
        /// </summary>
        public static bool IsMatch(string text, string pattern)
        {
            return Cache.GetOrAdd(pattern, Create).IsMatch(text);
        }

        private static Regex Create(string pattern)
        {
            try
            {
                return new Regex(pattern, RegexOptions.IgnoreCase);
            }
            catch (ArgumentException)
            {
                LogViewModel.Write($"\"{pattern}\" is not a valid search pattern; it is used as plain text");
                return new Regex(Regex.Escape(pattern), RegexOptions.IgnoreCase);
            }
        }
    }
}
