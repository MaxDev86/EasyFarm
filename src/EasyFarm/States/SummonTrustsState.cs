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

using System.Collections.Generic;
using System.Linq;
using EasyFarm.Classes;
using EasyFarm.UserSettings;
using MemoryAPI;

namespace EasyFarm.States
{
    public class SummonTrustsState : AgentState
    {
        public SummonTrustsState(StateMemory memory) : base(memory)
        {
        }

        /// <summary>Anything else never joins the party, and would be cast again and again.</summary>
        private IEnumerable<BattleAbility> FindTrusts()
        {
            return Config.BattleLists["Trusts"].UsableActions.Where(x => x.IsEnabled);
        }

        /// <param name="pending">How many summoned trusts have not joined yet, and still need a place.</param>
        private bool PartyHasSpace(int pending = 0)
        {
            var slots = 0;
            for (var i = 1; i < 6; i++)
                if (!EliteApi.PartyMember[(byte) i].UnitPresent)
                    slots++;
            return slots > pending;
        }

        private IPartyMemberTools FindPartyMember(BattleAbility trust)
        {
            if (string.IsNullOrEmpty(trust.Name)) return null;

            for (var i = 1; i < 6; i++)
            {
                var p = EliteApi.PartyMember[(byte) i];
                var comp = trust.Name;
                if (comp.Contains("(UC)") || comp.Contains("II") || comp.Contains("AA"))
                {
                    comp = comp.Replace(" (UC)", "");
                    comp = comp.Replace(" II", "");
                    comp = comp.Replace("AA", "Ark");
                }

                comp = comp.Replace(" ", "");

                if (p.UnitPresent && p.Name == comp) return p;
            }

            return null;
        }

        private bool TrustInParty(BattleAbility trust)
        {
            var t = FindPartyMember(trust);
            return t != null;
        }

        private bool TrustNeedsSummoning(BattleAbility trust, int pending)
        {
            if (TrustInParty(trust) && TrustNeedsDismissal(trust)) ReleaseTrust(trust);
            return !TrustInParty(trust) && PartyHasSpace(pending);
        }

        private bool TrustNeedsDismissal(BattleAbility trust)
        {
            var t = FindPartyMember(trust);
            if (t == null) return false;

            // If the trust is set to be resummonable, respect the MP.
            if (trust.ResummonOnLowMP)
                if (t.MPPCurrent <= trust.ResummonMPHigh && t.MPPCurrent >= trust.ResummonMPLow)
                    return true;

            // If the trust is set to be resummonable, respect the HP 
            if (trust.ResummonOnLowHP)
                if (t.HPPCurrent <= trust.ResummonHPHigh && t.HPPCurrent >= trust.ResummonHPLow)
                    return true;

            return false;
        }

        private void ReleaseTrust(BattleAbility trust)
        {
            var comp = trust.Name;
            if (comp.Contains("(UC)") || comp.Contains("II") || comp.Contains("AA"))
            {
                comp = comp.Replace(" (UC)", "");
                comp = comp.Replace(" II", "");
                comp = comp.Replace("AA", "Ark");
            }

            comp = comp.Replace(" ", "");

            var command = string.Format("/refa {0}", comp);
            EliteApi.Windower.SendString(command);
        }

        public override bool Check()
        {
            if (new RestState(Memory).Check()) return false;
            if (!EliteApi.Player.Status.Equals(Status.Standing)) return false;

            var trusts = FindTrusts()
                .Where(t => ActionFilters.BuffingFilter(EliteApi, t))
                .ToList();

            var maxTrustPartySize = Config.TrustPartySize;

            foreach (var trust in trusts)
                if (TrustNeedsDismissal(trust) ||
                    !TrustInParty(trust) && PartyHasSpace() && !MaxTrustsReached(maxTrustPartySize))
                    return true;

            return false;
        }

        private bool MaxTrustsReached(int maxTrustPartySize)
        {
            return EliteApi.PartyMember.Values
                       .Where(x => x.UnitPresent)
                       .Count(x => x.NpcType == NpcType.NPC) >= maxTrustPartySize;
        }

        public override void Run()
        {
            if (EliteApi.Player.Status.Equals(Status.Fighting)) return;

            // Those that were just summoned but did not join the party yet count too.
            var summoned = new List<BattleAbility>();

            foreach (var trust in FindTrusts())
            {
                var pending = summoned.Count(x => !TrustInParty(x));
                if (!TrustNeedsSummoning(trust, pending) || !AbilityUtils.IsRecastable(EliteApi, trust)) continue;
                if (MaxTrustsReached(Config.TrustPartySize - pending)) continue;

                var usages = trust.Usages;
                Executor.UseActions(new[] {trust});
                if (trust.Usages > usages) summoned.Add(trust);
            }
        }
    }
}