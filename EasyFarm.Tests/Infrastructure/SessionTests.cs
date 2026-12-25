using System;
using System.Collections.Generic;
using System.Threading;
using EasyFarm.Infrastructure;
using EasyFarm.Parsing;
using EasyFarm.States;
using EasyFarm.Tests.TestTypes.Mocks;
using FFXI.Memory;
using MemoryAPI.Resources;
using Xunit;

namespace EasyFarm.Tests.Infrastructure
{
    [Collection("Session")]
    public class SessionTests
    {
        [Fact]
        public void ReplacementConnectsAfterTheOldSessionIsClosed()
        {
            var calls = new List<string>();

            try
            {
                // Both are attached before the old one is closed, as when reselecting a client.
                var first = new RecordingMemory("first", calls);
                var second = new RecordingMemory("second", calls);
                Assert.True(ViewModelBase.SetSession(first));
                Assert.True(ViewModelBase.SetSession(second));

                Assert.Equal(new[] { "first connects", "first closes", "second connects" }, calls);
            }
            finally
            {
                ViewModelBase.CloseSession();
                ViewModelBase.AbilityService = new AbilityService(null);
            }
        }

        [Fact]
        public void SessionIsNotReplacedWhileItsThreadIsRunning()
        {
            var calls = new List<string>();
            var state = new StuckState();

            try
            {
                var first = new RecordingMemory("first", calls);
                var second = new RecordingMemory("second", calls);
                Assert.True(ViewModelBase.SetSession(first));
                var machine = new FiniteStateMachine(first, new[] { state }) { StopTimeout = TimeSpan.FromMilliseconds(600) };
                var engine = new GameEngine(first, machine);
                Session.Engine = engine;
                Assert.True(engine.Start());
                Assert.True(state.Entered.Wait(5000));

                // The old engine stays, and with it the guard against a second run.
                Assert.False(ViewModelBase.SetSession(second));
                Assert.Same(first, ViewModelBase.FFACE);
                Assert.Same(engine, Session.Engine);
                Assert.False(Session.Engine.Start());
                Assert.Equal(new[] { "first connects" }, calls);

                state.Release();
                Assert.True(ViewModelBase.SetSession(second));
                Assert.Same(second, ViewModelBase.FFACE);
                Assert.NotSame(engine, Session.Engine);
                Assert.Equal(new[] { "first connects", "first closes", "second connects" }, calls);
            }
            finally
            {
                state.Release();
                SpinWait.SpinUntil(ViewModelBase.CloseSession, 5000);
                ViewModelBase.AbilityService = new AbilityService(null);
            }
        }

        private class Session : ViewModelBase
        {
            public static GameEngine Engine
            {
                get { return GameEngine; }
                set { GameEngine = value; }
            }
        }

        /// <summary>Ignores interrupts until it is released.</summary>
        private class StuckState : BaseState
        {
            private volatile bool _isReleased;

            public StuckState()
            {
                Enabled = true;
            }

            public ManualResetEventSlim Entered { get; } = new ManualResetEventSlim();

            public void Release()
            {
                _isReleased = true;
            }

            public override bool Check()
            {
                Entered.Set();
                while (!_isReleased) Thread.SpinWait(1000);
                return false;
            }
        }

        private class RecordingMemory : MockEliteAPIAdapter, IDisposable
        {
            private readonly string _name;
            private readonly List<string> _calls;

            public RecordingMemory(string name, List<string> calls) : base(MockEliteAPI.Create())
            {
                // Without a character name no profile is read or written.
                Player = new MockPlayerTools { Name = null };
                Resource = new EmptyResources();
                _name = name;
                _calls = calls;
            }

            public override void Connect()
            {
                _calls.Add(_name + " connects");
            }

            public void Dispose()
            {
                _calls.Add(_name + " closes");
            }
        }

        private class EmptyResources : IResourcesTools
        {
            public EliteAPI.ISpell GetSpell(int index) => null;

            public EliteAPI.IAbility GetAbility(int index) => null;

            public EliteAPI.IItem GetItem(int index) => null;
        }
    }
}
