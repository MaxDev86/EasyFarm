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
using System.Collections.Generic;
using System.Linq;
using EasyFarm.Parsing;
using EasyFarm.UserSettings;
using EasyFarm.ViewModels;
using MemoryAPI;
using MemoryAPI.Chat;
using StatusEffect = MemoryAPI.StatusEffect;

namespace EasyFarm.Classes
{   
    public class Executor
    {
        /// <summary>How often a buff that keeps getting interrupted is tried before it is left for later.</summary>
        private const int MaximumAttempts = 3;

        /// <summary>How long other actions go first after a spell that could not be cast.</summary>
        private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);

        /// <summary>How long the addon may take to report the result of a spell.</summary>
        private static readonly TimeSpan ResultTimeout = TimeSpan.FromSeconds(1);

        private readonly IMemoryAPI _fface;

        public Executor(IMemoryAPI fface)
        {
            _fface = fface;
        }

        public void UseActions(IEnumerable<BattleAbility> actions)
        {
            if (actions == null) throw new ArgumentNullException(nameof(actions));

            foreach (var action in actions.ToList())
            {
                if (!ActionFilters.BuffingFilter(_fface, action))
                {
                    continue;
                }

                var chatId = ChatEntry.LatestId;
                if (CastSpell(action) != CastResult.Completed) continue;

                MarkUsed(action, chatId);

                TimeWaiter.Pause(Config.Instance.GlobalCooldown);
            }
        }

        /// <summary>
        /// Uses each action once. Interrupted spells are tried again a few times. One that still fails, or
        /// does not start at all, is left for later, so that it cannot hold up the bot.
        /// </summary>
        public void UseBuffingActions(IEnumerable<BattleAbility> actions)
        {
            if (actions == null) throw new ArgumentNullException(nameof(actions));

            var castables = actions.ToList();

            for (var attempt = 0; attempt < MaximumAttempts && castables.Count > 0; attempt++)
            {
                foreach (var action in castables.ToList())
                {
                    if (!ActionFilters.BuffingFilter(_fface, action))
                    {
                        castables.Remove(action);
                        continue;
                    }

                    var chatId = ChatEntry.LatestId;
                    var result = Use(action);
                    if (result == CastResult.Interrupted) continue;

                    castables.Remove(action);
                    if (result == CastResult.NotStarted)
                    {
                        DelayRetry(action, "did not start");
                        continue;
                    }

                    MarkUsed(action, chatId);

                    TimeWaiter.Pause(Config.Instance.GlobalCooldown);
                }
            }

            // The states call this again on every pass, which would start the attempts over.
            foreach (var action in castables) DelayRetry(action, "kept being interrupted");
        }   

        /// <param name="actions"></param>
        /// <param name="target"></param>
        /// <param name="isRetryDelayed">Whether other actions go first for a while after a spell that did not start.</param>
        public void UseTargetedActions(IEnumerable<BattleAbility> actions, IUnit target, bool isRetryDelayed = false)
        {
            if (actions == null) throw new ArgumentNullException(nameof(actions));
            if (target == null) throw new ArgumentNullException(nameof(target));

            // The actions take seconds, in which another monster can take over the target's id.
            var serverId = target.ServerId;

            foreach (var action in actions)
            {
                if (IsGone(target, serverId)) return;

                if (!MoveIntoActionRange(target, action) || IsGone(target, serverId)) return;

                _fface.Navigator.FaceHeading(target.Position);
                Player.SetTarget(_fface, target);

                _fface.Navigator.Reset();
                TimeWaiter.Pause(100);

                var chatId = ChatEntry.LatestId;
                var resultBefore = _fface.Chat.LastSpellResult;
                var result = Use(action, () => IsReady(action, target, serverId));

                // The states decide on the next pass whether to try again or to choose another monster.
                if (result == CastResult.TargetLost) continue;

                // An interrupted spell, or one that never started, stays available for another try.
                if (result == CastResult.Completed) MarkUsed(action, chatId);
                if (result == CastResult.NotStarted && isRetryDelayed) DelayRetry(action, "did not start");

                TimeWaiter.Pause(Config.Instance.GlobalCooldown);

                if (result == CastResult.Completed && action.IsCureOnTarget &&
                    IsWithoutDamage(target, resultBefore) && !IsGone(target, serverId))
                {
                    action.NoEffectOn = target;
                    LogViewModel.Write($"{action.Name} has no effect on {target.Name}; it is not used again in this fight");
                }
            }
        }

        /// <summary>Whether the addon reports that the spell did not damage the monster. False without the addon.</summary>
        private bool IsWithoutDamage(IUnit target, SpellResult resultBefore)
        {
            var deadline = DateTime.Now + ResultTimeout;
            while (true)
            {
                var result = _fface.Chat.LastSpellResult;
                if (result != resultBefore && result?.TargetId == target.Id) return result.IsWithoutDamage;
                if (!_fface.Chat.IsConnected || DateTime.Now >= deadline) return false;
                TimeWaiter.Pause(50);
            }
        }

        /// <param name="action">The action that was used.</param>
        /// <param name="chatId">
        /// The newest chat line before it was used. Later ones may trigger the action again.
        /// </param>
        private static void MarkUsed(BattleAbility action, long chatId)
        {
            action.Usages++;
            action.LastCast = DateTime.Now.AddSeconds(action.Recast);
            action.HandledChatId = chatId;
            action.RetryAt = default(DateTime);
        }

        private static void DelayRetry(BattleAbility action, string reason)
        {
            // Once, not every few seconds, when the spell can never be cast.
            if (action.RetryAt == default(DateTime))
                LogViewModel.Write($"{action.Name} {reason}; it is tried again every {RetryDelay.TotalSeconds:0} seconds");

            action.RetryAt = DateTime.Now + RetryDelay;
        }

        /// <param name="action"></param>
        /// <param name="isReady">Checked right before each time the command is sent. None: always.</param>
        private CastResult Use(BattleAbility action, Func<bool> isReady = null)
        {
            return ResourceHelper.IsSpell(action.AbilityType) ? CastSpell(action, isReady) : CastAbility(action, isReady);
        }

        /// <param name="target"></param>
        /// <param name="serverId">The target's own, from when it was chosen.</param>
        private static bool IsGone(IUnit target, int serverId)
        {
            return target.IsDead || !target.IsActive || target.ServerId != serverId;
        }

        /// <summary>
        /// Whether the action would reach the monster. Selects it again when it is no longer selected; the game
        /// refuses that while the monster cannot be targeted.
        /// </summary>
        private bool IsReady(BattleAbility action, IUnit target, int serverId)
        {
            if (IsGone(target, serverId)) return false;
            if (!action.IsUsedOnTarget || _fface.Target.ID == target.Id) return true;

            Player.SetTarget(_fface, target);
            TimeWaiter.Pause(100);
            return !IsGone(target, serverId) && _fface.Target.ID == target.Id;
        }

        /// <returns>False when the monster is gone and its id may belong to another one.</returns>
        private bool MoveIntoActionRange(IUnit target, BattleAbility action)
        {
            if (target.Distance <= action.Distance) return true;

            _fface.Navigator.DistanceTolerance = action.Distance;
            return _fface.Navigator.GotoNPC(target.Id, Config.Instance.IsObjectAvoidanceEnabled);
        }

        private CastResult CastAbility(BattleAbility ability, Func<bool> isReady)
        {
            if (isReady != null && !isReady()) return CastResult.TargetLost;

            _fface.Windower.SendString(ability.Command);
            TimeWaiter.Pause(100);
            return CastResult.Completed;
        }

        /// <summary>
        /// Casts a spell, repeating the command until the cast bar starts to fill.
        /// </summary>
        private CastResult CastSpell(BattleAbility ability, Func<bool> isReady = null)
        {
            var castMonitor = new CastMonitor(() => _fface.Player.CastPercentEx);
            var deadline = DateTime.Now.AddSeconds(3);

            while (DateTime.Now < deadline)
            {
                while (Player.Instance.IsMoving && DateTime.Now < deadline)
                {
                    Player.StopRunning(_fface);
                }

                if (_fface.Player.Status == Status.Healing)
                {
                    Player.Stand(_fface);
                }

                // The monster may die between two tries, which leaves nothing selected.
                if (isReady != null && !isReady()) return CastResult.TargetLost;

                // Chainspell casts are instant and never show on the cast bar.
                if (_fface.Player.StatusEffects.Contains(StatusEffect.Chainspell))
                {
                    _fface.Windower.SendString(ability.Command);
                    TimeWaiter.Pause(2000);
                    return CastResult.Completed;
                }

                var previous = _fface.Player.CastPercentEx;
                _fface.Windower.SendString(ability.Command);
                if (castMonitor.WaitForStart(previous, TimeSpan.FromMilliseconds(500)))
                {
                    return castMonitor.WaitForEnd() ? CastResult.Completed : CastResult.Interrupted;
                }
            }

            return CastResult.NotStarted;
        }

        private enum CastResult
        {
            NotStarted,
            TargetLost,
            Interrupted,
            Completed
        }
    }
}
