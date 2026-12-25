using System.Threading;
using EasyFarm.States;
using EasyFarm.Tests.TestTypes;
using MemoryAPI;
using MemoryAPI.Memory;
using MemoryAPI.Windower;
using Xunit;

namespace EasyFarm.Tests.Memory
{
    public class WindowerToolsTests : AbstractTestBase
    {
        [Fact]
        public void UnsentCommandIsReported()
        {
            var sut = new GameMemoryWrapper.WindowerTools(new BusyInput(failures: 1));

            var ex = Assert.Throws<GameStateUnavailableException>(() => sut.SendString("/heal on"));
            Assert.Equal("busy", ex.Message);
            sut.SendString("/heal on");
        }

        [Fact]
        public void BotKeepsRunningUntilCommandsCanBeSentAgain()
        {
            var input = new BusyInput(failures: 30);
            var state = new SendingState(new GameMemoryWrapper.WindowerTools(input));
            var machine = new FiniteStateMachine(MockEliteAPI.AsMemoryApi(), new[] { state });

            machine.Start();
            Assert.True(state.HasSent.Wait(5000));
            Assert.True(machine.Stop());
        }

        private class BusyInput : GameInput
        {
            private int _failures;

            public BusyInput(int failures) : base(null)
            {
                _failures = failures;
            }

            protected override bool WriteString(string command, out string error)
            {
                var isBusy = _failures-- > 0;
                error = isBusy ? "busy" : null;
                return !isBusy;
            }
        }

        private class SendingState : BaseState
        {
            private readonly IWindowerTools _windower;

            public SendingState(IWindowerTools windower)
            {
                _windower = windower;
                Enabled = true;
            }

            public ManualResetEventSlim HasSent { get; } = new ManualResetEventSlim();

            public override bool Check()
            {
                _windower.SendString("/heal on");
                HasSent.Set();
                return false;
            }
        }
    }
}
