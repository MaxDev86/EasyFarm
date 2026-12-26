using MemoryAPI.Navigation;

namespace MemoryAPI.Memory
{
    /// <summary>
    /// The entity that was in a slot of the client's entity array at first.
    /// </summary>
    /// <remarks>
    /// When it leaves, its slot reads as zeros, belongs to another entity, or keeps the last position without being
    /// shown any more. Walking to that position would send the character towards the map's origin, after someone
    /// else, or to where nobody is.
    /// </remarks>
    public class TrackedEntity
    {
        private readonly EntityCache _entities;
        private readonly int _index;
        private readonly uint _serverId;

        public TrackedEntity(EntityCache entities, int index)
        {
            _entities = entities;
            _index = index;
            _serverId = entities.Get(index).ServerID;
        }

        /// <summary>Where the entity is now, or null when it is gone. Always reads it from the game.</summary>
        public Position FindPosition()
        {
            var entity = _entities.Refresh(_index);
            if (entity.ServerID == 0 || entity.ServerID != _serverId || !Helpers.IsRendered(entity)) return null;
            return Helpers.ToPosition(entity.X, entity.Y, entity.Z, entity.H);
        }
    }
}
