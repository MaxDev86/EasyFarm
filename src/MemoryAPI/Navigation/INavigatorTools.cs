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
using System;
using MemoryAPI.Navigation;

namespace MemoryAPI
{
    public interface INavigatorTools
    {
        double DistanceTolerance { get; set; }
        void FaceHeading(Position position);

        /// <summary>Walks to a position.</summary>
        /// <param name="position"></param>
        /// <param name="useObjectAvoidance"></param>
        /// <param name="keepRunning">Whether the character runs on afterwards.</param>
        /// <param name="timeLimit">When to give up on getting there; by default after a few seconds.</param>
        void GotoWaypoint(Position position, bool useObjectAvoidance, bool keepRunning, TimeSpan? timeLimit = null);

        /// <summary>Walks to an entity, and backs away from it when it is too close.</summary>
        /// <param name="ID"></param>
        /// <param name="useObjectAvoidance"></param>
        /// <param name="timeLimit">When to give up on both together; by default each gets a few seconds.</param>
        /// <returns>
        /// False when the entity is gone. Its id may then belong to another one, so it must not be used any more.
        /// </returns>
        bool GotoNPC(int ID, bool useObjectAvoidance, TimeSpan? timeLimit = null);
        void Reset();
    }
}