using System;
using MortalGame.GameModel;
using Sirenix.OdinInspector;

namespace MortalGame.GameData
{

    public interface ICharacterBuffPropertyData
    {
    }

    [Serializable]
    public class MaxHealthPropertyCharacterBuffData : ICharacterBuffPropertyData
    {
        public IIntegerValue Value = new ConstInteger { Value = 0 };
    }

}
