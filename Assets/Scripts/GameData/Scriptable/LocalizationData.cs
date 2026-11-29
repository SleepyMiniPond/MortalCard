using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MortalGame.GameData
{
    /// <summary>Unity 本地化唯一編輯來源；不參與 Excel 自動匯入。</summary>
    [CreateAssetMenu(fileName = "LocalizationData", menuName = "MortalGame/本地化文字")]
    public sealed class LocalizationData : ScriptableObject
    {
        [Tooltip("每份資產代表一個語系，例如 zh-TW、en、ja；各語系使用相同分類與 ID。")]
        public string LocaleCode = "zh-TW";
        public List<LocalizationTitleEntry> LocalizeCard = new();
        public List<LocalizationTitleEntry> LocalizeCardBuff = new();
        public List<LocalizationTitleEntry> LocalizePlayerBuff = new();
        public List<LocalizationTitleEntry> LocalizePlayer = new();
        public List<LocalizationTitleEntry> LocalizeKeyWord = new();
        public List<LocalizationInfoEntry> LocalizeUI = new();

        public IReadOnlyDictionary<LocalizeTitleInfoType, IReadOnlyDictionary<string, LocalizeTitleInfoData>> TitleInfoSettings()
        {
            return new Dictionary<LocalizeTitleInfoType, IReadOnlyDictionary<string, LocalizeTitleInfoData>>
            {
                [LocalizeTitleInfoType.Card] = _Parse(LocalizeCard),
                [LocalizeTitleInfoType.CardBuff] = _Parse(LocalizeCardBuff),
                [LocalizeTitleInfoType.PlayerBuff] = _Parse(LocalizePlayerBuff),
                [LocalizeTitleInfoType.Player] = _Parse(LocalizePlayer),
                [LocalizeTitleInfoType.KeyWord] = _Parse(LocalizeKeyWord)
            };
        }

        public IReadOnlyDictionary<LocalizeInfoType, IReadOnlyDictionary<string, LocalizeInfoData>> InfoSettings()
            => new Dictionary<LocalizeInfoType, IReadOnlyDictionary<string, LocalizeInfoData>>
            {
                [LocalizeInfoType.UI] = LocalizeUI.ToDictionary(row => row.Id, row => new LocalizeInfoData(row.Info))
            };

        private static IReadOnlyDictionary<string, LocalizeTitleInfoData> _Parse(IEnumerable<LocalizationTitleEntry> rows)
            => rows.ToDictionary(row => row.Id, row => new LocalizeTitleInfoData(row.Title, row.Info));
    }

    [Serializable]
    public sealed class LocalizationTitleEntry
    {
        public string Id;
        public string Title;
        public string Info;
    }

    [Serializable]
    public sealed class LocalizationInfoEntry
    {
        public string Id;
        public string Info;
    }
}
