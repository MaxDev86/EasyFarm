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
            Send($"EF1|{_sut.Token}|C|Unable to see the Mandragora | really.");

            Assert.True(SpinWait.SpinUntil(() => _sut.ChatEntries.Count == 1, 5000));
            var entry = _sut.ChatEntries.Single();
            Assert.Equal("Unable to see the Mandragora | really.", entry.Text);
            Assert.True(DateTime.Now - entry.Timestamp < TimeSpan.FromSeconds(10));
            Assert.True(_sut.IsConnected);
        }

        [Fact]
        public void InvalidDatagramsAreIgnored()
        {
            Send("");
            Send("garbage");
            Send("EF1|wrong token|C|spoofed");
            Send($"XX1|{_sut.Token}|C|other protocol");
            Send($"EF1|{_sut.Token}|H|");
            Send($"EF1|{_sut.Token}|C|valid");

            Assert.True(SpinWait.SpinUntil(() => _sut.ChatEntries.Count > 0, 5000));
            Assert.Equal("valid", Assert.Single(_sut.ChatEntries).Text);
        }

        [Fact]
        public void OnlyTheNewestLinesAreKept()
        {
            for (var i = 0; i < 600; i++)
            {
                Send($"EF1|{_sut.Token}|C|{i}");
                if (i % 20 == 0) Thread.Sleep(1);
            }

            Assert.True(SpinWait.SpinUntil(() => _sut.ChatEntries.LastOrDefault()?.Text == "599", 5000));
            Assert.InRange(_sut.ChatEntries.Count, 1, 500);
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

        private void Send(string datagram)
        {
            var bytes = Encoding.ASCII.GetBytes(datagram);
            _addon.Send(bytes, bytes.Length, new IPEndPoint(IPAddress.Loopback, _sut.Port));
        }

        public void Dispose()
        {
            _sut.Dispose();
            _addon.Dispose();
        }
    }
}
