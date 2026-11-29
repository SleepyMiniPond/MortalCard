using MortalGame.Presentation.Abstractions;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using MortalGame.GameData;

namespace MortalGame.Presenter
{

    public class ScriptableDataLoader : MonoBehaviour
    {
        [SerializeField]
        private GameContentCatalog _gameContentCatalog;

        [SerializeField]
        private AllPlayerScriptable _allPlayerScriptable;

        [SerializeField]
        private DispositionSettings _dispositionSettings;

        [SerializeField]
        private LocalizationData _localizationData;

        public CardData[] AllCards => _gameContentCatalog.CardAssets
            .Select(asset => asset.CardData)
            .ToArray();
        public CardBuffData[] AllCardBuffs => _gameContentCatalog.CardBuffAssets
            .Select(asset => asset.Data)
            .ToArray();
        public PlayerBuffData[] AllPlayerBuffs => _gameContentCatalog.PlayerBuffAssets
            .Select(asset => asset.Data)
            .ToArray();
        public CharacterBuffData[] AllCharacterBuffs => _gameContentCatalog.CharacterBuffAssets
            .Select(asset => asset.Data)
            .ToArray();
        public AllyData Ally => _allPlayerScriptable.AllyObject.Ally;
        public EnemyData[] AllEnemies => _allPlayerScriptable.EnemyObjects.Select(p => p.Enemy).ToArray();

        public DispositionData[] DispositionSettings()
            => _dispositionSettings.ToData();

        public IReadOnlyDictionary<LocalizeTitleInfoType, IReadOnlyDictionary<string, LocalizeTitleInfoData>> LocalizeTitleInfoSetting()
            => _localizationData.TitleInfoSettings();

        public IReadOnlyDictionary<LocalizeInfoType, IReadOnlyDictionary<string, LocalizeInfoData>> LocalizeInfoSetting()
            => _localizationData.InfoSettings();
    }
}
