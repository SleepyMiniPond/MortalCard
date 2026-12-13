using System;
using MortalGame.Exceptions;
using System.Collections.Generic;
using System.Linq;
using Optional;
using UnityEngine;

namespace MortalGame.GameModel
{
    public sealed record CharacterBuffUpdateResult(
        IReadOnlyList<ICharacterBuffEntity> Updated,
        IReadOnlyList<ICharacterBuffEntity> Removed);

    public interface ICharacterBuffManager
    {
        IReadOnlyCollection<ICharacterBuffEntity> Buffs { get; }

        ModifyCharacterBuffResult ModifyBuffLevel(
            string buffId,
            int level);
        AddCharacterBuffResult AddBuff(ICharacterBuffEntity newBuff);
        RemoveCharacterBuffResult RemoveBuff(ICharacterBuffEntity existBuff);

        CharacterBuffUpdateResult Update(
            TriggerContext triggerContext,
            ICharacterEntity character);
    }

    public class CharacterBuffManager : ICharacterBuffManager
    {
        private List<ICharacterBuffEntity> _buffs;

        public IReadOnlyCollection<ICharacterBuffEntity> Buffs => _buffs;

        public CharacterBuffManager()
        {
            _buffs = new List<ICharacterBuffEntity>();
        }

        public ModifyCharacterBuffResult ModifyBuffLevel(
            string buffId,
            int level)
        {
            foreach (var existBuff in _buffs)
            {
                if (existBuff.CharacterBuffDataId == buffId)
                {
                    existBuff.AddLevel(level);
                    return new ModifyCharacterBuffResult(
                        CharacterBuff: existBuff,
                        DeltaLevel: level,
                        NewLevel: existBuff.Level
                    );
                }
            }

            throw new BuffNotFoundException(typeof(CharacterBuffManager), buffId);
        }

        public AddCharacterBuffResult AddBuff(ICharacterBuffEntity newBuff)
        {
            if (_buffs.Any(buff => buff.CharacterBuffDataId == newBuff.CharacterBuffDataId))
            {
                throw new BuffAlreadyExistsException(typeof(CharacterBuffManager), newBuff.CharacterBuffDataId);
            }

            _buffs.Add(newBuff);
            return new AddCharacterBuffResult(newBuff);
        }

        public RemoveCharacterBuffResult RemoveBuff(ICharacterBuffEntity existBuff)
        {
            _buffs.Remove(existBuff);

            return new RemoveCharacterBuffResult(existBuff);
        }

        public CharacterBuffUpdateResult Update(
            TriggerContext triggerContext,
            ICharacterEntity character)
        {
            var updated = new List<ICharacterBuffEntity>();
            var removed = new List<ICharacterBuffEntity>();
            foreach (var buff in _buffs.ToList())
            {
                var isUpdated = false;
                var triggeredBuff = new CharacterBuffTrigger(character, buff);
                var updateCharacterBuffContext = triggerContext with { Triggered = triggeredBuff };
                foreach (var session in buff.ReactionSessions.Values)
                {
                    isUpdated |= session.Update(updateCharacterBuffContext);
                }

                isUpdated |= buff.LifeTime.Update(updateCharacterBuffContext);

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
            return new CharacterBuffUpdateResult(updated.ToArray(), removed.ToArray());
        }
    }

}
