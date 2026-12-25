using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FFXI.Memory;
using MemoryAPI;
using MemoryAPI.Memory;
using Xunit;

namespace EasyFarm.Tests.Memory
{
    public class GameInputTests
    {
        private readonly FakeChannel _sut = new FakeChannel { ReleaseTimeout = TimeSpan.FromMilliseconds(200) };

        [Fact]
        public void KeyUpWaitsForABusyChannel()
        {
            _sut.ReleaseTimeout = TimeSpan.FromSeconds(30);
            _sut.KeyDown(Keys.NUMPAD8);
            _sut.RejectedKeys = 3;

            _sut.KeyUp(Keys.NUMPAD8);

            AssertWritten("+NUMPAD8", "-NUMPAD8");
        }

        [Fact]
        public void KeyUpIsStillSentAfterTheTimeout()
        {
            _sut.KeyDown(Keys.NUMPAD8);
            _sut.RejectedKeys = int.MaxValue;

            var waited = Stopwatch.StartNew();
            _sut.KeyUp(Keys.NUMPAD8);
            Assert.InRange(waited.ElapsedMilliseconds, 150, 10000);
            AssertWritten("+NUMPAD8");

            _sut.RejectedKeys = 0;
            Assert.True(SpinWait.SpinUntil(() => _sut.Written.Count == 2, 5000));
            AssertWritten("+NUMPAD8", "-NUMPAD8");
        }

        [Fact]
        public void AnOverdueKeyUpIsReportedOnce()
        {
            var warnings = new ConcurrentQueue<string>();
            _sut.Warning += warnings.Enqueue;
            _sut.KeyDown(Keys.NUMPAD8);
            _sut.RejectedKeys = int.MaxValue;

            _sut.KeyUp(Keys.NUMPAD8);
            Assert.True(SpinWait.SpinUntil(() => !warnings.IsEmpty, 5000));
            Thread.Sleep(300);

            Assert.Single(warnings);
        }

        [Fact]
        public void CommandsAreNotSentBeforeTheKeyUp()
        {
            _sut.KeyDown(Keys.NUMPAD8);
            _sut.RejectedKeys = int.MaxValue;
            _sut.KeyUp(Keys.NUMPAD8);

            Assert.False(_sut.TrySendString("/heal on", out var error));
            Assert.Equal("busy", error);
            Assert.Throws<GameStateUnavailableException>(() => _sut.SendString("/heal on"));

            _sut.RejectedKeys = 0;
            _sut.SendString("/heal on");
            AssertWritten("+NUMPAD8", "-NUMPAD8", "/heal on");
        }

        [Fact]
        public void CommandsCanBeSentWhileAKeyIsHeld()
        {
            _sut.KeyDown(Keys.NUMPAD8);
            _sut.SendString("/attack off");

            AssertWritten("+NUMPAD8", "/attack off");
        }

        [Fact]
        public void PressingAKeyAgainReleasesItFirst()
        {
            _sut.KeyDown(Keys.NUMPAD8);
            _sut.RejectedKeys = int.MaxValue;
            _sut.KeyUp(Keys.NUMPAD8);

            _sut.RejectedKeys = 0;
            _sut.KeyDown(Keys.NUMPAD8);

            AssertWritten("+NUMPAD8", "-NUMPAD8", "+NUMPAD8");
        }

        [Theory]
        [InlineData(new[] { Keys.NUMPAD8 })]
        [InlineData(new[] { Keys.NUMPAD8, Keys.NUMPAD2 })]
        public void AFailedPressDoesNotCancelTheRelease(Keys[] held)
        {
            foreach (var key in held) _sut.KeyDown(key);
            _sut.RejectedKeys = int.MaxValue;
            _sut.ReleaseAll();

            _sut.KeyDown(Keys.NUMPAD8);
            _sut.KeyPress(Keys.NUMPAD8);

            _sut.RejectedKeys = 0;
            Assert.True(SpinWait.SpinUntil(() => _sut.Written.Count == 2 * held.Length, 5000));
            Assert.Equal(held.Length, _sut.Written.Count(x => x.StartsWith("-")));
        }

        [Fact]
        public void ReleaseAllReleasesHeldAndNamedKeys()
        {
            _sut.KeyDown(Keys.LEFT);
            _sut.ReleaseAll(Keys.NUMPAD8);

            Assert.Equal(new[] { "+LEFT", "-LEFT", "-NUMPAD8" }, _sut.Written);
        }

        [Fact]
        public void KeysLeftBehindByAnEarlierRunAreReleasedOnceAccepted()
        {
            _sut.RejectedKeys = int.MaxValue;
            _sut.ReleaseAll(Keys.NUMPAD8, Keys.NUMPAD2);
            Assert.Empty(_sut.Written);

            _sut.RejectedKeys = 0;
            Assert.True(SpinWait.SpinUntil(() => _sut.Written.Count == 2, 5000));
            Thread.Sleep(200);

            Assert.Equal(new[] { "-NUMPAD2", "-NUMPAD8" }, _sut.Written.OrderBy(x => x));
        }

        [Fact]
        public void AnInterruptedKeyPressStillReleasesTheKey()
        {
            var isInterrupted = false;
            var thread = new Thread(() =>
            {
                try
                {
                    _sut.KeyPress(Keys.TAB);
                }
                catch (ThreadInterruptedException)
                {
                    isInterrupted = true;
                }
            });
            _sut.OnWritten = () =>
            {
                // The channel becomes busy right after the key-down, and the bot is stopped.
                _sut.OnWritten = null;
                _sut.RejectedKeys = 3;
                thread.Interrupt();
            };

            thread.Start();
            Assert.True(thread.Join(5000));

            Assert.True(isInterrupted);
            Assert.True(SpinWait.SpinUntil(() => _sut.Written.Count == 2, 5000));
            AssertWritten("+TAB", "-TAB");
        }

        [Fact]
        public void NothingIsWrittenOnceDisposed()
        {
            string warning = null;
            _sut.KeyDown(Keys.NUMPAD8);
            _sut.RejectedKeys = int.MaxValue;
            _sut.Dispose();
            _sut.Warning += x => warning = x;
            var attempts = _sut.Attempts;

            _sut.RejectedKeys = 0;
            _sut.KeyDown(Keys.NUMPAD8);
            _sut.KeyUp(Keys.NUMPAD8);
            _sut.ReleaseAll(Keys.NUMPAD2);
            _sut.Dispose();
            Assert.False(_sut.TrySendString("/heal on", out var error));
            Thread.Sleep(300);

            Assert.NotNull(error);
            Assert.Null(warning);
            Assert.Equal(attempts, _sut.Attempts);
        }

        [Fact]
        public async Task NoKeyCanBePressedWhileDisposing()
        {
            _sut.ReleaseTimeout = TimeSpan.FromSeconds(30);
            _sut.KeyDown(Keys.NUMPAD8);
            _sut.RejectedKeys = int.MaxValue;
            var attempts = _sut.Attempts;
            var dispose = Task.Run(_sut.Dispose);
            Assert.True(SpinWait.SpinUntil(() => _sut.Attempts > attempts, 5000));

            _sut.RejectedKeys = 0;
            _sut.KeyDown(Keys.NUMPAD2);
            Assert.False(_sut.TrySendString("/heal on", out _));
            await dispose.WaitAsync(TimeSpan.FromSeconds(5));

            AssertWritten("+NUMPAD8", "-NUMPAD8");
        }

        [Fact]
        public void DisposeReleasesTheKeysOrReportsIt()
        {
            _sut.KeyDown(Keys.NUMPAD8);
            _sut.Dispose();
            AssertWritten("+NUMPAD8", "-NUMPAD8");

            var warnings = new ConcurrentQueue<string>();
            var other = new FakeChannel { ReleaseTimeout = TimeSpan.Zero };
            other.Warning += warnings.Enqueue;
            other.KeyDown(Keys.NUMPAD8);
            other.RejectedKeys = int.MaxValue;
            other.Dispose();
            Assert.Contains(warnings, x => x.Contains("may keep running"));
        }

        private void AssertWritten(params string[] expected)
        {
            Assert.Equal(expected, _sut.Written.ToArray());
        }

        private class FakeChannel : GameInput
        {
            private int _attempts;
            private int _rejectedKeys;

            public FakeChannel() : base(null)
            {
            }

            public ConcurrentQueue<string> Written { get; } = new ConcurrentQueue<string>();

            public Action OnWritten { get; set; }

            public int Attempts => Volatile.Read(ref _attempts);

            /// <summary>How many of the next key events are not accepted.</summary>
            public int RejectedKeys
            {
                set => Volatile.Write(ref _rejectedKeys, value);
            }

            protected override bool WriteString(string command, out string error)
            {
                Interlocked.Increment(ref _attempts);
                error = null;
                Written.Enqueue(command);
                return true;
            }

            protected override bool WriteKey(Keys key, bool isDown, out string error)
            {
                Interlocked.Increment(ref _attempts);
                error = null;
                if (Volatile.Read(ref _rejectedKeys) > 0)
                {
                    Interlocked.Decrement(ref _rejectedKeys);
                    error = "busy";
                    return false;
                }

                Written.Enqueue((isDown ? "+" : "-") + key);
                OnWritten?.Invoke();
                return true;
            }
        }
    }
}
