using System.Collections.Concurrent;

namespace MemoryAPI.Chat
{
    public interface IChatTools
    {
        /// <summary>
        /// Most recent chat lines, oldest first. Filled by a background listener while the
        /// bot thread reads it, hence the concurrent collection.
        /// </summary>
        ConcurrentQueue<ChatEntry> ChatEntries { get; }

        /// <summary>Whether the addon is connected, so that lines and results can arrive.</summary>
        bool IsConnected { get; }

        /// <summary>
        /// The result of the player's latest spell; null when none was reported yet. Another object for each spell.
        /// </summary>
        SpellResult LastSpellResult { get; }
    }
}
