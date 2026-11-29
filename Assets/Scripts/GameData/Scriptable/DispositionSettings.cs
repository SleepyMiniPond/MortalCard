using System;
using System.Collections.Generic;
using System.Linq;
using Sirenix.OdinInspector;
using UnityEngine;

namespace MortalGame.GameData
{
    /// <summary>各語系共用的好感度規則；依清單順序累加區間。</summary>
    [CreateAssetMenu(fileName = "DispositionSettings", menuName = "MortalGame/好感度設定")]
    public sealed class DispositionSettings : ScriptableObject
    {
        [LabelText("好感度區間")]
        [ListDrawerSettings(ShowIndexLabels = true)]
        [Tooltip("由上到下累加區間長度；拖曳清單項目可調整順序。名稱與說明在本地化關鍵字中以相同 ID 編輯。")]
        public List<DispositionEntry> Entries = new();

        public DispositionData[] ToData()
            => Entries.Select(row => new DispositionData(row.Id, row.Range, row.RecoverEnergyPoint, row.DrawCardCount)).ToArray();
    }

    [Serializable]
    public sealed class DispositionEntry
    {
        [LabelText("ID")]
        public string Id;
        [LabelText("區間長度")]
        public int Range = 1;
        [LabelText("恢復氣力")]
        public int RecoverEnergyPoint;
        [LabelText("抽牌數")]
        public int DrawCardCount;
    }
}
