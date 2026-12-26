using System.Linq;

namespace MemoryAPI.Chat
{
    /// <summary>What the game reported about a spell the player has cast.</summary>
    public sealed class SpellResult
    {
        /// <summary>
        /// The numbers of the messages "has no effect" and "recovers HP", as listed in Windower's
        /// res/action_messages.lua.
        /// </summary>
        private static readonly int[] NoDamageMessages = { 75, 283, 423, 659, 7, 24, 263, 367 };

        public SpellResult(int targetId, int message)
        {
            TargetId = targetId;
            Message = message;
        }

        /// <summary>The index of the spell's main target.</summary>
        public int TargetId { get; }

        /// <summary>The game's number for the message about the result.</summary>
        public int Message { get; }

        /// <summary>Whether a spell that was to damage the target had no effect on it, or even healed it.</summary>
        public bool IsWithoutDamage => NoDamageMessages.Contains(Message);
    }
}
