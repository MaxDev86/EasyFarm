// ///////////////////////////////////////////////////////////////////
// This file is a part of EasyFarm for Final Fantasy XI
// Copyright (C) 2013-2017 Mykezero
// 
// EasyFarm is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
// 
// EasyFarm is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.
// 
// You should have received a copy of the GNU General Public License
// If not, see <http://www.gnu.org/licenses/>.
// ///////////////////////////////////////////////////////////////////
using MemoryAPI;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using EasyFarm.UserSettings;

namespace EasyFarm.Classes
{
    /// <summary>
    /// Retrieves the zone's unit data.
    /// </summary>
    public class UnitService : IUnitService
    {
        /// <summary>
        /// One unit array per attached client: units hold no state of their own and are costly
        /// to rebuild, but must never outlive the client they read from.
        /// </summary>
        private static readonly ConditionalWeakTable<IMemoryAPI, ICollection<IUnit>> UnitsByClient =
            new ConditionalWeakTable<IMemoryAPI, ICollection<IUnit>>();

        private readonly IMemoryAPI _fface;
        private bool _hasAggro;
        private DateTime _hasAggroExpiry;

        public UnitService(IMemoryAPI fface)
        {
            _fface = fface;
            Units = UnitsByClient.GetValue(fface, CreateUnits);
        }

        private static ICollection<IUnit> CreateUnits(IMemoryAPI fface)
        {
            return Enumerable.Range(0, Constants.UnitArrayMax)
                .Select(x => new Unit(fface, x))
                .Cast<IUnit>().ToList();
        }

        /// <summary>
        /// The zone's unit array.
        /// </summary>
        public ICollection<IUnit> Units { get; }

        /// <summary>
        /// Does there exist a mob that has aggroed in general.
        /// </summary>
        public bool HasAggro
        {
            get
            {
                if (DateTime.Now < _hasAggroExpiry) return _hasAggro;

                _hasAggro = MobArray.Any(x => x.HasAggroed);
                _hasAggroExpiry = DateTime.Now.AddSeconds(Constants.UnitArrayCheckRate);
                return _hasAggro;
            }
        }

        /// <summary>
        /// Retrieves the list of MOBs.
        /// </summary>
        public ICollection<IUnit> MobArray
        {
            get
            {
                return Units.Where(x => x.NpcType.Equals(NpcType.Mob)).ToList();
            }
        }

        /// <inheritdoc />
        public IUnit GetUnitToFollow(string name)
        {
            name = name?.Trim();
            if (string.IsNullOrEmpty(name)) return null;

            // Entities that left may still be listed under their name, without a server ID or no longer rendered.
            return Units
                .Where(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase))
                .Where(x => x.ServerId != 0 && x.ServerId != _fface.Player.ID)
                .OrderByDescending(x => x.IsRendered)
                .ThenByDescending(x => x.NpcType == NpcType.PC)
                .FirstOrDefault();
        }
    }
}