using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FFXI.Memory;
using MemoryAPI.Memory;

namespace MemoryAPI.Chat
{
    /// <summary>
    /// Receives chat lines from the EasyFarm Windower addon over loopback UDP.
    /// </summary>
    /// <remarks>
    /// Each feed picks a free port and a random token and hands both to its own client's addon,
    /// so several EasyFarm instances can run side by side and stray datagrams are ignored.
    /// The addon regularly sends a greeting, which is answered. When the greetings stop, for example because
    /// the addon was reloaded, the feed connects again; when the answers stop, the addon drops the connection.
    /// Without the addon everything except chat-triggered behavior still works.
    /// </remarks>
    public sealed class ChatFeed : IChatTools, IDisposable
    {
        private const int MaxEntries = 500;
        private const string Protocol = "EF2";
        private const string OldProtocol = "EF1";

        /// <summary>Attempts before reporting that the addon does not answer.</summary>
        private const int QuickAttempts = 5;

        /// <summary>After that, only the first of so many attempts are carried out.</summary>
        private const int SlowCycle = 15;

        private readonly GameInput _input;
        private readonly UdpClient _listener;
        private readonly CancellationTokenSource _cancellation = new CancellationTokenSource();
        private readonly Stopwatch _sinceHeard = new Stopwatch();
        private IPEndPoint _addon;
        private volatile bool _isOutdated;
        private volatile SpellResult _lastSpellResult;

        /// <summary>
        /// Held while asking the addon to connect, so that no such request is sent once the feed is disposed.
        /// </summary>
        private readonly object _connectLock = new object();

        /// <summary>Guards the state of the connection, and keeps its changes in order.</summary>
        private readonly object _statusLock = new object();

        static ChatFeed()
        {
            // The game writes Shift-JIS; .NET only ships the legacy code pages on request.
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        }

        public ChatFeed(GameInput input)
        {
            _input = input;
            _listener = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        }

        public ConcurrentQueue<ChatEntry> ChatEntries { get; } = new ConcurrentQueue<ChatEntry>();

        public bool IsConnected => Status == ChatStatus.Connected;

        public SpellResult LastSpellResult => _lastSpellResult;

        /// <summary>The pause before each attempt to connect.</summary>
        public TimeSpan ConnectInterval { get; set; } = TimeSpan.FromSeconds(2);

        /// <summary>How long the addon, which sends a greeting every five seconds, may stay silent.</summary>
        public TimeSpan ConnectionTimeout { get; set; } = TimeSpan.FromSeconds(15);

        public ChatStatus Status { get; private set; }

        /// <summary>Raised on any thread. Handlers must not wait for another thread.</summary>
        public event Action<ChatStatus> StatusChanged;

        public int Port => ((IPEndPoint)_listener.Client.LocalEndPoint).Port;

        public string Token { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

        /// <summary>Starts listening and asks the client to load the addon.</summary>
        /// <returns>Why the client cannot receive commands, or null when it can.</returns>
        public string Start()
        {
            SetStatus(ChatStatus.Connecting);
            _ = Task.Run(ReceiveAsync);
            if (_input == null) return null;

            var isSent = _input.TrySendString("//lua load EasyFarm", out var error);
            _ = Task.Run(ConnectAsync);
            return isSent ? null : error ?? "The command channel is unavailable.";
        }

        private async Task ConnectAsync()
        {
            var attempts = 0;

            try
            {
                while (true)
                {
                    await Task.Delay(ConnectInterval, _cancellation.Token);

                    if (IsAnswering())
                    {
                        attempts = 0;
                        continue;
                    }

                    attempts++;
                    if (attempts > QuickAttempts)
                        SetStatus(_isOutdated ? ChatStatus.Outdated : ChatStatus.NotConnected);

                    // Most often the addon is loaded, so that is asked for only every third time.
                    var step = attempts <= QuickAttempts ? attempts % 3 : attempts % SlowCycle;
                    if (step > 2) continue;

                    var command = step > 0 ? $"//easyfarm connect {Port} {Token}"
                        : _isOutdated ? "//lua reload EasyFarm"
                        : "//lua load EasyFarm";

                    lock (_connectLock)
                    {
                        if (_cancellation.IsCancellationRequested) return;
                        _input.TrySendString(command, out _);
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
        }

        private bool IsAnswering()
        {
            lock (_statusLock)
            {
                if (_sinceHeard.IsRunning && _sinceHeard.Elapsed < ConnectionTimeout) return true;
                if (Status == ChatStatus.Connected) SetStatus(ChatStatus.Reconnecting);
                return false;
            }
        }

        private void SetStatus(ChatStatus status)
        {
            lock (_statusLock)
            {
                if (Status == status) return;
                if (_cancellation.IsCancellationRequested && status != ChatStatus.None) return;
                Status = status;
                StatusChanged?.Invoke(status);
            }
        }

        private async Task ReceiveAsync()
        {
            while (!_cancellation.IsCancellationRequested)
            {
                try
                {
                    var datagram = await _listener.ReceiveAsync(_cancellation.Token);
                    Handle(datagram);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (ObjectDisposedException)
                {
                    return;
                }
                catch (SocketException)
                {
                    // Affects a single datagram only. Also reports that an answer found no addon any more.
                }
            }
        }

        /// <summary>
        /// Handles one "EF2|token|H|", "EF2|token|C|mode|text" or "EF2|token|S|target|message" datagram.
        /// </summary>
        private void Handle(UdpReceiveResult datagram)
        {
            var fields = Encoding.GetEncoding(1252).GetString(datagram.Buffer).Split('|', 5);
            if (fields.Length < 4 || fields[1] != Token) return;

            if (fields[0] == OldProtocol) _isOutdated = true;
            if (fields[0] != Protocol) return;

            var mode = 0;
            var isGreeting = fields[2] == "H" && fields.Length == 4;
            var isChat = fields[2] == "C" && fields.Length == 5 && int.TryParse(fields[3], out mode);
            int target = 0, message = 0;
            var isSpell = fields[2] == "S" && fields.Length == 5 &&
                          int.TryParse(fields[3], out target) && int.TryParse(fields[4], out message);
            if (!isGreeting && !isChat && !isSpell) return;

            _isOutdated = false;
            lock (_statusLock)
            {
                _addon = datagram.RemoteEndPoint;
                _sinceHeard.Restart();
                SetStatus(ChatStatus.Connected);
            }

            if (isGreeting)
            {
                Answer("A");
                return;
            }

            if (isSpell)
            {
                _lastSpellResult = new SpellResult(target, message);
                return;
            }

            ChatEntries.Enqueue(new ChatEntry
            {
                Text = EliteAPI.ChatTools.CleanChatLine(fields[4]),
                Timestamp = DateTime.Now,
                Mode = mode
            });

            while (ChatEntries.Count > MaxEntries) ChatEntries.TryDequeue(out _);
        }

        private void Answer(string kind)
        {
            var bytes = Encoding.ASCII.GetBytes($"{Protocol}|{Token}|{kind}");
            _listener.Send(bytes, bytes.Length, _addon);
        }

        /// <summary>
        /// Disconnects the addon, which unloads itself unless another EasyFarm window is using it. Waits for a
        /// connect request that is being sent; none follows afterwards.
        /// </summary>
        public void Dispose()
        {
            lock (_connectLock)
            {
                if (_cancellation.IsCancellationRequested) return;
                _cancellation.Cancel();
            }

            lock (_statusLock)
            {
                try
                {
                    if (_addon != null) Answer("D");
                }
                catch (SocketException)
                {
                    // The addon then notices that it gets no more answers.
                }

                SetStatus(ChatStatus.None);
            }

            _listener.Dispose();
        }
    }
}
