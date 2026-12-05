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

    [Serializable]
    public class MaxEnergyPropertyCharacterBuffData : ICharacterBuffPropertyData
    {
        // 僅保留舊資產相容性；能量屬於 Player，此屬性沒有作用。
    }

}
