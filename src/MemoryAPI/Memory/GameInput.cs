using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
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
    /// A key-up the channel does not accept would leave the character running. It is therefore sent again in
    /// the background until it is accepted, and nothing else is sent before it.
    /// </remarks>
    public class GameInput : IDisposable
    {
        private const int KeyPressMilliseconds = 50;
        private const int RetryMilliseconds = 50;

        private readonly ThirdPartyTools _thirdParty;
        private readonly object _lock = new object();

        /// <summary>Keys which are or may be down, including those in <see cref="_releasing"/>.</summary>
        private readonly HashSet<Keys> _held = new HashSet<Keys>();

        /// <summary>Held keys whose key-up has not been accepted yet.</summary>
        private readonly HashSet<Keys> _releasing = new HashSet<Keys>();

        private Stopwatch _releasingSince;
        private bool _isRetrying;
        private bool _hasWarned;

        /// <summary>Only key releases are sent any more.</summary>
        private bool _isClosing;

        /// <summary>Nothing is sent any more.</summary>
        private bool _isClosed;

        public GameInput(ThirdPartyTools thirdParty)
        {
            _thirdParty = thirdParty;
        }

        /// <summary>How long to wait for a key-up to be accepted. It is still sent again afterwards.</summary>
        public TimeSpan ReleaseTimeout { get; set; } = TimeSpan.FromSeconds(2);

        /// <summary>Reports a key which could not be released in time.</summary>
        public event Action<string> Warning;

        public bool TrySendString(string command, out string error)
        {
            lock (_lock) return IsReady(out error) && WriteString(command, out error);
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
            lock (_lock) TryPress(key);
        }

        /// <summary>Releases a key, waiting up to <see cref="ReleaseTimeout"/> until that is accepted.</summary>
        public void KeyUp(Keys key)
        {
            Release(new[] { key });
        }

        public void KeyPress(Keys key)
        {
            lock (_lock)
            {
                if (!TryPress(key)) return;

                try
                {
                    Thread.Sleep(KeyPressMilliseconds);
                }
                finally
                {
                    RequestRelease(key);
                    TryRelease(out _);
                }
            }

            WaitForRelease();
        }

        /// <summary>
        /// Releases every held key, waiting up to <see cref="ReleaseTimeout"/> until that is accepted.
        /// </summary>
        /// <param name="others">
        /// Keys to release even if they were not pressed here, such as those left behind by an earlier run.
        /// </param>
        public void ReleaseAll(params Keys[] others)
        {
            Keys[] keys;
            lock (_lock) keys = _held.Union(others).ToArray();
            Release(keys);
        }

        /// <summary>
        /// Refuses new input and releases the held keys. Nothing is sent afterwards, so the game may then be
        /// detached from.
        /// </summary>
        public void Dispose()
        {
            try
            {
                lock (_lock)
                {
                    if (_isClosed) return;

                    // Together with the release, so that no key can be pressed after it.
                    _isClosing = true;
                    foreach (var key in _held) RequestRelease(key);
                    TryRelease(out _);
                }

                WaitForRelease();
            }
            finally
            {
                Close();
            }
        }

        private void Close()
        {
            bool isHeld;
            lock (_lock)
            {
                if (_isClosed) return;
                _isClosed = true;
                isHeld = _held.Count > 0;
            }

            if (isHeld) Warning?.Invoke("The game did not accept a key release; the character may keep running.");
        }

        /// <summary>Writes a command to the channel.</summary>
        protected virtual bool WriteString(string command, out string error)
        {
            return _thirdParty.TrySendString(command, out error);
        }

        /// <summary>Writes a key event to the channel.</summary>
        protected virtual bool WriteKey(Keys key, bool isDown, out string error)
        {
            return _thirdParty.TrySetKey(key, isDown, out error);
        }

        private bool TryPress(Keys key)
        {
            // A pending release of the same key goes first too, so a press that fails cannot cancel it.
            if (!IsReady(out _)) return false;

            var wasHeld = !_held.Add(key);
            if (WriteKey(key, true, out _)) return true;

            if (!wasHeld) _held.Remove(key);
            return false;
        }

        private void Release(Keys[] keys)
        {
            lock (_lock)
            {
                if (_isClosed) return;
                foreach (var key in keys) RequestRelease(key);
                TryRelease(out _);
            }

            WaitForRelease();
        }

        private void RequestRelease(Keys key)
        {
            // Even if it was not pressed here: it is down for all we know until a key-up is accepted.
            _held.Add(key);
            if (!_releasing.Add(key) || _releasing.Count > 1) return;
            _releasingSince = Stopwatch.StartNew();
            _hasWarned = false;
        }

        /// <summary>Whether other input may be sent, which has to wait for the keys being released.</summary>
        private bool IsReady(out string error)
        {
            error = "The game is no longer attached.";
            return !_isClosing && TryRelease(out error);
        }

        private bool TryRelease(out string error)
        {
            error = null;
            try
            {
                foreach (var key in _releasing.ToArray())
                {
                    if (!WriteKey(key, false, out error)) return false;
                    _releasing.Remove(key);
                    _held.Remove(key);
                }

                return true;
            }
            finally
            {
                // Also when the thread was interrupted while waiting for the channel.
                if (_releasing.Count > 0 && !_isRetrying)
                {
                    _isRetrying = true;
                    _ = Task.Run(RetryAsync);
                }
            }
        }

        private async Task RetryAsync()
        {
            while (true)
            {
                await Task.Delay(RetryMilliseconds);

                bool isOverdue;
                lock (_lock)
                {
                    if (_isClosed || TryRelease(out _))
                    {
                        _isRetrying = false;
                        return;
                    }

                    isOverdue = !_hasWarned && _releasingSince.Elapsed >= ReleaseTimeout;
                    _hasWarned |= isOverdue;
                }

                if (isOverdue) Warning?.Invoke("The game does not accept a key release yet; still trying.");
            }
        }

        /// <summary>Waits while <see cref="RetryAsync"/> releases the keys.</summary>
        private void WaitForRelease()
        {
            while (true)
            {
                lock (_lock)
                {
                    if (_isClosed || _releasing.Count == 0 || _releasingSince.Elapsed >= ReleaseTimeout) return;
                }

                Thread.Sleep(10);
            }
        }
    }
}
