using Rayark.Mast;
using Optional;
using MortalGame.GameData;
using UnityEngine;

namespace MortalGame.GameModel
{

    public interface ICharacterBuffPropertyEntity
    {
        CharacterBuffProperty Property { get; }

        Option<int> Eval(TriggerContext triggerContext);
    }

    public class MaxHealthPropertyCharacterBuffEntity : ICharacterBuffPropertyEntity
    {
        public CharacterBuffProperty Property => CharacterBuffProperty.MaxHealth;

        private readonly IIntegerValue _value;

        public MaxHealthPropertyCharacterBuffEntity(IIntegerValue value) => _value = value;

        public Option<int> Eval(TriggerContext triggerContext)
            => _value.Eval(triggerContext with { Action = new CharacterBuffPropertyLookAction(this) });
    }

    public class MaxEnergyPropertyCharacterBuffEntity : ICharacterBuffPropertyEntity
    {
        public CharacterBuffProperty Property => CharacterBuffProperty.MaxEnergy;

        public MaxEnergyPropertyCharacterBuffEntity() { }
        // 舊資產的相容占位，不參與任何資源公式。
        public Option<int> Eval(TriggerContext triggerContext) => 0.Some();
    }

}
