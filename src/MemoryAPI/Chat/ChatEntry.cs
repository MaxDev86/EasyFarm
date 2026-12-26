using System;
using System.Collections.Generic;
using System.Threading;

namespace MemoryAPI.Chat
{
    /// <summary>A line that appeared in the game's chat log.</summary>
    public class ChatEntry
    {
        /// <summary>
        /// Modes of what players write: say, shout, yell, tell, party, linkshells, emote, unity and assist
        /// channels, each for the own and for other characters' messages.
        /// </summary>
        private static readonly HashSet<int> PlayerModes = new HashSet<int>
        {
            1, 2, 3, 4, 5, 6, 7,
            9, 10, 11, 12, 13, 14, 15,
            211, 212, 213, 214, 219, 220, 221, 222
        };

        private static long _latestId;

        /// <summary>The <see cref="Id"/> of the newest line; every later line has a higher one.</summary>
        public static long LatestId => Interlocked.Read(ref _latestId);

        /// <summary>Rises with every line, also across sessions.</summary>
        public long Id { get; } = Interlocked.Increment(ref _latestId);

        public string Text { get; set; }

        public DateTime Timestamp { get; set; }

        /// <summary>The game's number for the kind of message, which also determines its color.</summary>
        public int Mode { get; set; }

        /// <summary>Whether a player wrote the line, as opposed to the game itself.</summary>
        public bool IsFromPlayer => PlayerModes.Contains(Mode);
    }
}
