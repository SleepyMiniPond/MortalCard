using System;
using MortalGame.Exceptions;
using System.Collections.Generic;
using System.Linq;
using Optional;
using UnityEngine;

namespace MortalGame.GameModel
{
    public sealed record PlayerBuffUpdateResult(
        IReadOnlyList<IPlayerBuffEntity> Updated,
        IReadOnlyList<IPlayerBuffEntity> Removed,
        bool HasChanges);

    public interface IPlayerBuffManager
    {
        IReadOnlyCollection<IPlayerBuffEntity> Buffs { get; }
        ModifyPlayerBuffResult ModifyBuffLevel(
            string buffId,
            int level);
        AddPlayerBuffResult AddBuff(
            IPlayerBuffEntity newBuff);
        RemovePlayerBuffResult RemoveBuff(
            IPlayerBuffEntity existBuff);

        PlayerBuffUpdateResult Update(
            TriggerContext triggerContext,
            IPlayerEntity player);
    }

    public class PlayerBuffManager : IPlayerBuffManager
    {
        private List<IPlayerBuffEntity> _buffs;
        private bool _hasChanges;

        public IReadOnlyCollection<IPlayerBuffEntity> Buffs => _buffs;

        public PlayerBuffManager()
        {
            _buffs = new List<IPlayerBuffEntity>();
        }

        public ModifyPlayerBuffResult ModifyBuffLevel(
            string buffId,
            int level)
        {
            foreach (var existBuff in _buffs)
            {
                if (existBuff.PlayerBuffDataId == buffId)
                {
                    existBuff.AddLevel(level);
                    _hasChanges = true;
                    return new ModifyPlayerBuffResult(
                        PlayerBuff: existBuff,
                        DeltaLevel: level,
                        NewLevel: existBuff.Level
                    );
                }
            }

            throw new BuffNotFoundException(typeof(PlayerBuffManager), buffId);
        }

        public AddPlayerBuffResult AddBuff(IPlayerBuffEntity newBuff)
        {
            if (_buffs.Any(buff => buff.PlayerBuffDataId == newBuff.PlayerBuffDataId))
            {
                throw new BuffAlreadyExistsException(typeof(PlayerBuffManager), newBuff.PlayerBuffDataId);
            }

            _buffs.Add(newBuff);
            _hasChanges = true;
            return new AddPlayerBuffResult(newBuff);
        }

        public RemovePlayerBuffResult RemoveBuff(IPlayerBuffEntity existBuff)
        {
            _hasChanges |= _buffs.Remove(existBuff);

            return new RemovePlayerBuffResult(existBuff);
        }

        public PlayerBuffUpdateResult Update(
            TriggerContext triggerContext,
            IPlayerEntity player)
        {
            var updated = new List<IPlayerBuffEntity>();
            var removed = new List<IPlayerBuffEntity>();
            foreach (var buff in _buffs.ToList())
            {
                var isUpdated = false;
                var triggerBuff = new PlayerBuffTrigger(player, buff);
                var updateBuffTriggerContext = triggerContext with { Triggered = triggerBuff };

                foreach (var session in buff.ReactionSessions.Values)
                {
                    isUpdated |= session.Update(updateBuffTriggerContext);
                }

                isUpdated |= buff.LifeTime.Update(updateBuffTriggerContext);

                if (buff.IsExpired())
                {
                    _buffs.Remove(buff);
                    removed.Add(buff);
                }
                else if (isUpdated)
                {
                    updated.Add(buff);
                }
            }
            var hasChanges = _hasChanges || updated.Count > 0 || removed.Count > 0;
            _hasChanges = false;
            return new PlayerBuffUpdateResult(updated.ToArray(), removed.ToArray(), hasChanges);
        }
    }

}
