using System.Collections.Generic;
using FFXI.Memory;
using MemoryAPI.Memory;
using Xunit;

namespace EasyFarm.Tests.Memory
{
    public class TrackedEntityTests
    {
        private readonly Dictionary<int, EliteAPI.EntityEntry> _slots = new Dictionary<int, EliteAPI.EntityEntry>();
        private long _now;

        [Fact]
        public void AnEntityIsFollowedWhileItMoves()
        {
            _slots[5] = new EliteAPI.EntityEntry { ServerID = 100, X = 1, Z = 2 };
            var sut = CreateSut();
            Assert.Equal(1, sut.FindPosition().X);

            Replace(new EliteAPI.EntityEntry { ServerID = 100, X = 3, Z = 2 });

            Assert.Equal(3, sut.FindPosition().X);
        }

        [Theory]
        [InlineData(0u)]
        [InlineData(200u)] // Another one took the slot.
        public void AnEntityThatLeftHasNoPosition(uint serverId)
        {
            _slots[5] = new EliteAPI.EntityEntry { ServerID = 100, X = 1, Z = 2 };
            var sut = CreateSut();

            Replace(new EliteAPI.EntityEntry { ServerID = serverId });

            Assert.Null(sut.FindPosition());
        }

        [Fact]
        public void AnEmptySlotHasNoPosition()
        {
            _slots[5] = new EliteAPI.EntityEntry();

            Assert.Null(CreateSut().FindPosition());
        }

        private void Replace(EliteAPI.EntityEntry entity)
        {
            _slots[5] = entity;
            _now += 1000;
        }

        private TrackedEntity CreateSut()
        {
            return new TrackedEntity(new EntityCache(x => _slots[x], () => _now), 5);
        }
    }
}
