using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MemoryAPI.Chat;
using MemoryAPI.Memory;
using Xunit;

namespace EasyFarm.Tests.Memory
{
    public class ChatFeedTests : IDisposable
    {
        private readonly ChatFeed _sut = new ChatFeed(null);
        private readonly UdpClient _addon = new UdpClient();

        public ChatFeedTests()
        {
            _sut.Start();
        }

        [Fact]
        public void ChatLineFromAddonIsQueued()
        {
            Send($"EF2|{_sut.Token}|C|122|Unable to see the Mandragora | really.");

            Assert.True(SpinWait.SpinUntil(() => _sut.ChatEntries.Count == 1, 5000));
            var entry = _sut.ChatEntries.Single();
            Assert.Equal("Unable to see the Mandragora | really.", entry.Text);
            Assert.True(DateTime.Now - entry.Timestamp < TimeSpan.FromSeconds(10));
            Assert.Equal(122, entry.Mode);
            Assert.False(entry.IsFromPlayer);
            Assert.Equal(ChatStatus.Connected, _sut.Status);
        }

        [Theory]
        [InlineData(75, true)] // No effect.
        [InlineData(7, true)] // Recovers HP.
        [InlineData(2, false)] // Takes damage.
        public void SpellResultsAreKeptApartFromTheChat(int message, bool isWithoutDamage)
        {
            Send($"EF2|{_sut.Token}|S|x|{message}");
            Send($"EF2|{_sut.Token}|S|370|x");
            Send($"EF2|{_sut.Token}|S|370|{message}");

            Assert.True(SpinWait.SpinUntil(() => _sut.LastSpellResult != null, 5000));
            Assert.Equal(370, _sut.LastSpellResult.TargetId);
            Assert.Equal(isWithoutDamage, _sut.LastSpellResult.IsWithoutDamage);
            Assert.Empty(_sut.ChatEntries);
        }

        [Fact]
        public void InvalidDatagramsAreIgnored()
        {
            Send("");
            Send("garbage");
            Send("EF2|wrong token|C|0|spoofed");
            Send($"XX1|{_sut.Token}|C|0|other protocol");
            Send($"EF2|{_sut.Token}|H|");
            Send($"EF2|{_sut.Token}|C|no mode");
            Send($"EF2|{_sut.Token}|C|0|valid");

            Assert.True(SpinWait.SpinUntil(() => _sut.ChatEntries.Count > 0, 5000));
            Assert.Equal("valid", Assert.Single(_sut.ChatEntries).Text);
        }

        [Fact]
        public void MalformedDatagramsDoNotCountAsAnAnswer()
        {
            Send($"EF2|{_sut.Token}|C|no mode");
            Send($"EF2|{_sut.Token}|C|x|no number");
            Send($"EF2|{_sut.Token}|H|too|long");
            Send($"EF2|{_sut.Token}|X|");
            Thread.Sleep(300);
            Assert.Equal(ChatStatus.Connecting, _sut.Status);
            Assert.False(_sut.IsConnected);

            Send($"EF2|{_sut.Token}|H|");
            Assert.True(SpinWait.SpinUntil(() => _sut.Status == ChatStatus.Connected, 5000));
            Assert.True(_sut.IsConnected);
            Assert.Empty(_sut.ChatEntries);
        }

        [Fact]
        public void JapaneseCharactersThatContainControlLikeBytesAreKept()
        {
            const string text = "この方が会う口です";
            var bytes = Encoding.ASCII.GetBytes($"EF2|{_sut.Token}|C|0|")
                .Concat(CodePagesEncodingProvider.Instance.GetEncoding(932).GetBytes(text)).ToArray();
            _addon.Send(bytes, bytes.Length, new IPEndPoint(IPAddress.Loopback, _sut.Port));

            Assert.True(SpinWait.SpinUntil(() => !_sut.ChatEntries.IsEmpty, 5000));
            Assert.Equal(text, _sut.ChatEntries.Single().Text);
        }

        [Fact]
        public void OnlyTheNewestLinesAreKept()
        {
            for (var i = 0; i < 600; i++)
            {
                Send($"EF2|{_sut.Token}|C|0|{i}");
                if (i % 20 == 0) Thread.Sleep(1);
            }

            Assert.True(SpinWait.SpinUntil(() => _sut.ChatEntries.LastOrDefault()?.Text == "599", 5000));
            Assert.InRange(_sut.ChatEntries.Count, 1, 500);
        }

        [Fact]
        public void GreetingsAreAnsweredAndDisposeDisconnects()
        {
            Send($"EF2|{_sut.Token}|H|");
            Assert.Equal($"EF2|{_sut.Token}|A", Receive());

            _sut.Dispose();
            Assert.Equal($"EF2|{_sut.Token}|D", Receive());
            Assert.Equal(ChatStatus.None, _sut.Status);
        }

        [Fact]
        public void ConnectsAgainWhenTheAddonBecomesSilent()
        {
            var input = new RecordingInput();
            using var feed = CreateFeed(input);
            var statuses = new ConcurrentQueue<ChatStatus>();
            feed.StatusChanged += statuses.Enqueue;
            feed.Start();
            Send($"EF2|{feed.Token}|H|", feed);
            Assert.True(SpinWait.SpinUntil(() => feed.Status == ChatStatus.Connected, 5000));

            input.Sent.Clear();
            Assert.True(SpinWait.SpinUntil(() => statuses.Contains(ChatStatus.Reconnecting), 5000));
            Assert.True(SpinWait.SpinUntil(() => !input.Sent.IsEmpty, 5000));
            Assert.Equal($"//easyfarm connect {feed.Port} {feed.Token}", input.Sent.First());

            Send($"EF2|{feed.Token}|H|", feed);
            Assert.True(SpinWait.SpinUntil(() => feed.Status == ChatStatus.Connected, 5000));
        }

        [Fact]
        public void AnAddonThatDoesNotAnswerIsReportedAndStillTried()
        {
            var input = new RecordingInput();
            using var feed = CreateFeed(input);
            feed.Start();

            Assert.True(SpinWait.SpinUntil(() => feed.Status == ChatStatus.NotConnected, 5000));
            input.Sent.Clear();
            Assert.True(SpinWait.SpinUntil(() => input.Sent.Count >= 2, 5000));
            Assert.Equal("//lua load EasyFarm", input.Sent.First());
        }

        [Fact]
        public void AnOutdatedAddonIsReloadedAndReported()
        {
            var input = new RecordingInput();
            using var feed = CreateFeed(input);
            feed.Start();
            Send($"EF1|{feed.Token}|H|", feed);

            Assert.True(SpinWait.SpinUntil(() => input.Sent.Contains("//lua reload EasyFarm"), 5000));
            Assert.True(SpinWait.SpinUntil(() => feed.Status == ChatStatus.Outdated, 5000));
        }

        [Fact]
        public async Task DisposeWaitsForAConnectBeingSentAndNoneFollows()
        {
            var input = new BlockingInput();
            var feed = new ChatFeed(input) { ConnectInterval = TimeSpan.FromMilliseconds(20) };
            feed.Start();
            Assert.True(input.IsConnecting.Wait(5000));

            var dispose = Task.Run(feed.Dispose);
            await Task.Delay(200);
            Assert.False(dispose.IsCompleted);

            input.Continue.Set();
            await dispose.WaitAsync(TimeSpan.FromSeconds(5));
            var sent = input.Sent.Count;
            await Task.Delay(200);

            Assert.Equal(sent, input.Sent.Count);
            Assert.Single(input.Sent, x => x.StartsWith("//easyfarm connect"));
        }

        private static ChatFeed CreateFeed(GameInput input)
        {
            return new ChatFeed(input)
            {
                ConnectInterval = TimeSpan.FromMilliseconds(20),
                ConnectionTimeout = TimeSpan.FromMilliseconds(300)
            };
        }

        private class RecordingInput : GameInput
        {
            public RecordingInput() : base(null)
            {
            }

            public ConcurrentQueue<string> Sent { get; } = new ConcurrentQueue<string>();

            protected override bool WriteString(string command, out string error)
            {
                error = null;
                Sent.Enqueue(command);
                return true;
            }
        }

        private class BlockingInput : GameInput
        {
            public BlockingInput() : base(null)
            {
            }

            public ConcurrentQueue<string> Sent { get; } = new ConcurrentQueue<string>();

            public ManualResetEventSlim IsConnecting { get; } = new ManualResetEventSlim();

            public ManualResetEventSlim Continue { get; } = new ManualResetEventSlim();

            protected override bool WriteString(string command, out string error)
            {
                error = null;
                if (command.StartsWith("//easyfarm connect"))
                {
                    IsConnecting.Set();
                    Continue.Wait();
                }

                Sent.Enqueue(command);
                return true;
            }
        }

        private void Send(string datagram, ChatFeed feed = null)
        {
            var bytes = Encoding.ASCII.GetBytes(datagram);
            _addon.Send(bytes, bytes.Length, new IPEndPoint(IPAddress.Loopback, (feed ?? _sut).Port));
        }

        private string Receive()
        {
            var sender = new IPEndPoint(IPAddress.Any, 0);
            _addon.Client.ReceiveTimeout = 5000;
            return Encoding.ASCII.GetString(_addon.Receive(ref sender));
        }

        public void Dispose()
        {
            _sut.Dispose();
            _addon.Dispose();
        }
    }
}
