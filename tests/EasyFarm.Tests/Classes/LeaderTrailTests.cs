using System;
using System.Linq;
using EasyFarm.Classes;
using EasyFarm.Tests.TestTypes.Mocks;
using MemoryAPI;
using MemoryAPI.Navigation;
using Xunit;

namespace EasyFarm.Tests.Classes
{
    public class LeaderTrailTests
    {
        private const int Slot = 1100;

        private readonly MockEliteAPI _client = MockEliteAPI.Create();
        private readonly MockNPC _leader = new MockNPC
        {
            Name = "Somebody", ServerID = 2, IsRendered = true, NPCType = NpcType.PC
        };

        private readonly LeaderTrail _sut;
        private string _name = "somebody ";
        private long _time;
        private Action _onClock;

        public LeaderTrailTests()
        {
            _client.NPC.AddOrUpdateEntity(Slot, _leader);
            _sut = new LeaderTrail(_client.AsMemoryApi(), () => _name, () =>
            {
                _onClock?.Invoke();
                return _time;
            });
        }

        [Fact]
        public void ThePathIsWalkedInTheOrderItWasTaken()
        {
            Record((10, 0), (12, 0), (12, 2), (14, 2));

            Assert.Equal((10, 0), Next(8, 0));
            Assert.Equal((12, 0), Next(10.5f, 0));
            Assert.Equal((12, 2), Next(12, 0.5f));
            Assert.Equal((14, 2), Next(12, 1.5f));
            Assert.Null(Next(14, 2));
            Assert.Equal(0, _sut.Count);
        }

        [Fact]
        public void SmallMovesAndStandingStillAddNothing()
        {
            Record((10, 0), (10, 0), (10.5f, 0), (10.9f, 0), (11, 0));

            Assert.Equal(2, _sut.Count);
        }

        [Fact]
        public void ADetourThatLeadsBackIsLeftOut()
        {
            Record((2, 0), (4, 0), (6, 0), (6, 2), (4, 2), (2, 2), (0, 2), (0, 0.5f), (0, -2));

            Assert.Equal((0, -2), Next(0, 0));
        }

        [Fact]
        public void ACharacterWhoWasLedAwayJoinsAtTheClosestPoint()
        {
            Record((0, 0), (5, 0), (10, 0), (15, 0), (20, 0));

            Assert.Equal((10, 0), Next(11, 6));
        }

        [Fact]
        public void ThePointsOfAnotherFloorAreNotReachedFromBelow()
        {
            RecordAt(2, 0, 0);
            RecordAt(4, 0, 0);
            RecordAt(4, 5, 2);
            RecordAt(0, 5, 0); // Right above the character.
            RecordAt(-3, 5, 0);

            Assert.Equal((2, 0), Next(0, 0));
        }

        [Fact]
        public void TheNextPointIsReachedWhateverItsHeight()
        {
            RecordAt(1, 5, 0);
            RecordAt(3, 5, 0);

            Assert.Equal((3, 0), Next(0.5f, 0));
        }

        [Fact]
        public void ThePathStaysWhenTheLeaderIsOutOfSight()
        {
            Record((5, 0), (7, 0));
            _leader.IsRendered = false;
            _time += 2001;
            Record((50, 0));

            Assert.Equal(2, _sut.Count);

            // They come back close to where they left.
            _leader.IsRendered = true;
            _time += 1000;
            Record((9, 0));
            Assert.Equal(3, _sut.Count);
        }

        [Fact]
        public void ThePathGoesOnWhenTheLeaderDisappearsWhileRunning()
        {
            Record((1, 0), (3, 0), (5, 0), (5, 2), (5, 4));
            Disappear(after: 2000);

            Assert.Equal(15, _sut.Count);
            Assert.False(_sut.IsRunningOn);
            Assert.Equal((5, 6), Next(5, 4.5f));
            Assert.True(_sut.IsRunningOn);
            Assert.Equal((5, 14), Next(5, 12.5f));
            Assert.Null(Next(5, 14));
            Assert.False(_sut.IsRunningOn);

            // Only once.
            _sut.Record();
            Assert.Equal(0, _sut.Count);
        }

        [Fact]
        public void ThePathGoesOnInTheDirectionOfTheLastStepAfterASharpTurn()
        {
            Record((1, 0), (9, 0), (9, 9));
            Disappear(after: 100);

            Assert.Equal((9, 11), Next(9, 9.5f));
            Assert.Equal((9, 19), Next(9, 17.5f));
        }

        [Fact]
        public void ThePathGoesOnWhenTheLastStepIsOnASlope()
        {
            RecordAt(1, 0, 0);
            RecordAt(1.75f, 0.75f, 0);
            Disappear(after: 100);

            Assert.Equal(12, _sut.Count);
        }

        [Fact]
        public void ThePathEndsWhereTheLeaderFell()
        {
            RecordAt(1, 0, 0);
            RecordAt(1.25f, 5, 0);
            Disappear(after: 100);

            Assert.Equal(2, _sut.Count);
        }

        [Fact]
        public void ThePathGoesOnEvenWhenTheCharacterHasAlreadyWalkedIt()
        {
            Record((1, 0), (3, 0));
            Assert.Null(Next(3, 0));
            Disappear(after: 100);

            Assert.Equal((5, 0), Next(3, 0));
        }

        [Fact]
        public void ThePathGoesOnOnlyOnceWhenTheLeaderFlickers()
        {
            Record((1, 0), (3, 0));
            Disappear(after: 100);
            _leader.IsRendered = true;
            _time += 1000;
            Record((0, 0));
            Disappear(after: 100);

            Assert.Equal(12, _sut.Count);
        }

        [Fact]
        public void ThePathEndsWhereTheLeaderStoodBeforeTheyDisappeared()
        {
            Record((1, 0), (3, 0));
            Disappear(after: 2001);

            Assert.Equal(2, _sut.Count);
        }

        [Fact]
        public void TheRealPathReplacesTheAssumedOne()
        {
            Record((1, 0), (3, 0));
            Disappear(after: 100);
            Assert.Equal((5, 0), Next(3, 0));

            _leader.IsRendered = true;
            _time += 1000;
            Record((3, 3), (3, 5));

            Assert.Equal(2, _sut.Count);
            Assert.Equal((3, 3), Next(3, 0));
        }

        [Theory]
        [InlineData("teleport")]
        [InlineData("zone")]
        [InlineData("name")]
        [InlineData("nobody")]
        public void AnOldPathIsForgotten(string reason)
        {
            Record((5, 0), (7, 0));
            var expected = 1;

            if (reason == "zone") _client.Player.Zone = (Zone)5;
            if (reason == "name")
            {
                _name = "Another";
                expected = 0;
            }

            if (reason == "nobody")
            {
                _name = "";
                expected = 0;
            }

            Record(reason == "teleport" ? (30, 0) : (9, 0));

            Assert.Equal(expected, _sut.Count);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AnOldPathIsNotWalkedBeforeTheNextReading(bool isZoneChanged)
        {
            Record((5, 0), (7, 0));

            if (isZoneChanged) _client.Player.Zone = (Zone)5;
            else _name = "Another";

            Assert.Null(Next(0, 0));
        }

        [Fact]
        public void AReadingDuringAChangeIsNotAdded()
        {
            Record((5, 0), (7, 0));
            _onClock = () =>
            {
                _onClock = null;
                _name = "Another";
                Assert.Null(Next(0, 0));
            };

            Record((9, 0));

            Assert.Null(_onClock);
            Assert.Equal(0, _sut.Count);
        }

        [Fact]
        public void AMissingLeaderIsNotSearchedForOnEveryReading()
        {
            _leader.IsRendered = false;
            Record((5, 0));
            _leader.IsRendered = true;
            Record((5, 0));
            Assert.Equal(0, _sut.Count);

            _time += 1000;
            Record((5, 0));
            Assert.Equal(1, _sut.Count);
        }

        [Fact]
        public void ALeaderWhoIsNotOnTheMapYetIsNotRecorded()
        {
            Record((0, 0));

            Assert.Equal(0, _sut.Count);
        }

        [Theory]
        [InlineData(5, 0, 7, 0, true)]
        [InlineData(3, 0, 3, 3, false)] // Turns within reach.
        [InlineData(1.5f, 0, 3, 0, false)] // Ends within reach.
        public void ItIsKnownWhetherTheWayAheadIsStraight(float x1, float z1, float x2, float z2, bool expected)
        {
            Record((x1, z1), (x2, z2));

            Assert.Equal(expected, _sut.IsStraightAhead(new Position()));
        }

        [Fact]
        public void PointsCanBeSkipped()
        {
            Record((5, 0), (7, 0), (9, 0));

            _sut.Skip(2);
            Assert.Equal((9, 0), Next(8, 5));
            _sut.Skip(2);
            Assert.Equal(0, _sut.Count);
        }

        [Fact]
        public void AWayAroundThatEndsWhereItBeganIsNotWalked()
        {
            Record((5, 0), (7, 0), (9, 0), (9, 2), (7, 2), (7, 0.5f), (7, -2));

            Assert.Equal(3, _sut.Count);
            Assert.Equal((5, 0), Next(3, 0));
            Assert.Equal((7, 0), Next(5, 0));
            Assert.Equal((7, -2), Next(7, 0));
        }

        [Fact]
        public void WhatTheCharacterPassedDuringAPauseIsForgotten()
        {
            // Through the same corridor twice, and then on.
            Record((0, 0), (5, 0), (10, 0), (10, 5), (5, 2), (0, 2), (-5, 2), (-10, 2));
            _client.Player.Position = new Position { X = 0, Z = 1 };

            _sut.Trim(5);

            Assert.Equal(3, _sut.Count);
            Assert.Equal((-5, 2), Next(0, 1.5f));
        }

        [Fact]
        public void ALongWayToSomebodyCloseByIsForgottenDuringAPause()
        {
            for (var x = 0; x < 20; x++) Record((x, 5));
            for (var x = 19; x >= 0; x--) Record((x, 9));
            _client.Player.Position = new Position { Z = 13 };

            _sut.Trim(3);
            Assert.Equal(40, _sut.Count);

            _sut.Trim(5);
            Assert.Equal(0, _sut.Count);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)] // Still listed, but without a position.
        public void ThePathOfSomebodyWhoIsLongGoneIsForgottenDuringAPause(bool isListed)
        {
            _client.Player.Position = new Position { X = -20 };
            _time = 100000;
            Record((5, 0), (7, 0));
            _leader.IsRendered = isListed;
            _leader.Position = new Position();

            _time += 60000;
            _sut.Record();
            _sut.Trim(5);
            Assert.Equal(2, _sut.Count);

            _time += 1;
            _sut.Record();
            _sut.Trim(5);
            Assert.Equal(0, _sut.Count);
        }

        private void Disappear(int after)
        {
            _time += after;
            _leader.IsRendered = false;
            _sut.Record();
        }

        private (float, float)? Next(float x, float z)
        {
            var next = _sut.GetNextPosition(new Position { X = x, Z = z });
            return next == null ? null : (next.X, next.Z);
        }

        private void Record(params (float X, float Z)[] positions)
        {
            foreach (var position in positions) RecordAt(position.X, 0, position.Z);
        }

        private void RecordAt(float x, float y, float z)
        {
            _leader.Position = new Position { X = x, Y = y, Z = z };
            _sut.Record();
        }
    }
}
