using System;

namespace MemoryAPI
{
    /// <summary>
    /// The game cannot be read or controlled right now. Expected while zoning or logging in, or
    /// when Windower is too busy to take a command, so callers should wait and retry rather than treat it as a fault.
    /// </summary>
    public class GameStateUnavailableException : Exception
    {
        public GameStateUnavailableException(string message) : base(message)
        {
        }
    }
}
