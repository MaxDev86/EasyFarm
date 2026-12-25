using System.Threading;
using FFXI.Memory;

namespace MemoryAPI.Memory
{
    /// <summary>
    /// Serializes access to Windower's keyboard channel, which the bot, UI and chat threads share.
    /// </summary>
    /// <remarks>
    /// The channel passes on one event at a time: a write waits until Windower has taken the previous one, and
    /// the lock keeps two threads from writing at once. A held key does not occupy the channel. Windower keeps
    /// it in its own key table until the key-up, so commands can be sent while the character is moving.
    /// </remarks>
    public class GameInput
    {
        private const int KeyPressMilliseconds = 50;

        private readonly ThirdPartyTools _thirdParty;
        private readonly object _lock = new object();

        public GameInput(ThirdPartyTools thirdParty)
        {
            _thirdParty = thirdParty;
        }

        public virtual bool TrySendString(string command, out string error)
        {
            lock (_lock) return _thirdParty.TrySendString(command, out error);
        }

        /// <summary>Sends a command that must not get lost.</summary>
        /// <exception cref="GameStateUnavailableException">
        /// The command was not sent. The bot then releases the keys and tries again on its next pass.
        /// </exception>
        public void SendString(string command)
        {
            if (!TrySendString(command, out var error))
                throw new GameStateUnavailableException(error ?? "The command channel is unavailable.");
        }

        public void KeyDown(Keys key)
        {
            lock (_lock) _thirdParty.KeyDown(key);
        }

        public void KeyUp(Keys key)
        {
            lock (_lock) _thirdParty.KeyUp(key);
        }

        public void KeyPress(Keys key)
        {
            lock (_lock)
            {
                _thirdParty.KeyDown(key);
                try
                {
                    Thread.Sleep(KeyPressMilliseconds);
                }
                finally
                {
                    _thirdParty.KeyUp(key);
                }
            }
        }
    }
}
