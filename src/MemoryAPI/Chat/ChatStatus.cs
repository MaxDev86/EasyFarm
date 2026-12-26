namespace MemoryAPI.Chat
{
    /// <summary>State of the connection to the EasyFarm addon.</summary>
    public enum ChatStatus
    {
        /// <summary>There is no session.</summary>
        None,

        Connecting,

        Connected,

        /// <summary>The addon stopped answering.</summary>
        Reconnecting,

        /// <summary>The addon does not answer. Connecting is still tried from time to time.</summary>
        NotConnected,

        /// <summary>The addon that answers belongs to an older version of EasyFarm.</summary>
        Outdated
    }
}
