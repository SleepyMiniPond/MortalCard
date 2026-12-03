using System;
using System.Collections.Generic;
using System.Linq;
using MortalGame.Editor;
using MortalGame.GameData;
using MortalGame.GameModel;
using MortalGame.Presenter;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace MortalGame.Tests
{
    public sealed class LocalizationWorkflowTests
    {
        private readonly List<UnityEngine.Object> _objects = new();

        private T _Create<T>() where T : ScriptableObject
        {
            var value = ScriptableObject.CreateInstance<T>();
            _objects.Add(value);
            return value;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var value in _objects) UnityEngine.Object.DestroyImmediate(value);
            _objects.Clear();
        }

        [Test]
        public void Loader_UsesUnityTextAndDispositionWithoutExcel()
        {
            var go = new GameObject("本地化載入測試");
            _objects.Add(go);
            var loader = go.AddComponent<ScriptableDataLoader>();
            var data = _Create<LocalizationData>();
            data.LocalizeUI.Add(new() { Id = "ui", Info = "Unity" });
            var serialized = new SerializedObject(loader);
            var settings = _Create<DispositionSettings>();
            settings.Entries.Add(new() { Id = "range", Range = 7 });
            serialized.FindProperty("_dispositionSettings").objectReferenceValue = settings;
            serialized.FindProperty("_localizationData").objectReferenceValue = data;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            Assert.That(loader.LocalizeInfoSetting()[LocalizeInfoType.UI]["ui"].Info, Is.EqualTo("Unity"));
            Assert.That(loader.DispositionSettings()[0].Range, Is.EqualTo(7));
        }

        [Test]
        public void KeywordValidation_RequiresConfiguredBuffTimingWithoutRequiringUnusedTimings()
        {
            var catalog = _Create<GameContentCatalog>();
            var buff = _Create<CardBuffScriptable>();
            buff.Data.ID = "buff";
            buff.Data.Effects[CardTriggeredTiming.FormChanged] = Array.Empty<ConditionalCardBuffEffect>();
            _SetCatalog(catalog, "_cardBuffAssets", buff);
            var data = _Create<LocalizationData>();
            data.LocalizeCardBuff.Add(new() { Id = "buff", Title = "效果", Info = "{:level}" });
            Assert.That(_Issues(catalog, data).OfType<ValidationIssue.MissingLocalizationKey>()
                .Any(issue => issue.Context.Contains("FormChanged")), Is.True);
            data.LocalizeKeyWord.Add(new() { Id = "FormChanged", Title = "形態變更", Info = "" });
            Assert.That(_Issues(catalog, data), Is.Empty);
        }

        [Test]
        public void DescriptionValidation_ReportsUnknownCardParameterAndAcceptsPower()
        {
            var catalog = _Create<GameContentCatalog>();
            var card = _Create<StandardCardDataScriptable>();
            card.Data.ID = "card";
            _SetCatalog(catalog, "_cardAssets", card);
            var data = _Create<LocalizationData>();
            data.LocalizeCard.Add(new() { Id = "card", Title = "卡牌", Info = "傷害 {:typo}" });
            Assert.That(_Issues(catalog, data).OfType<ValidationIssue.UnsupportedLocalizationParameter>()
                .Single().Parameter, Is.EqualTo("typo"));
            data.LocalizeCard[0].Info = "傷害 {:power}，費用 {:cost}";
            Assert.That(_Issues(catalog, data), Is.Empty);
        }

        [Test]
        public void DescriptionValidation_PlayerBuffOnlyProvidesIntegerSessions()
        {
            var catalog = _Create<GameContentCatalog>();
            var buff = _Create<PlayerBuffDataScriptable>();
            buff.Data.ID = "status";
            buff.Data.Sessions["count"] = new SessionInteger();
            buff.Data.Sessions["flag"] = new SessionBoolean();
            _SetCatalog(catalog, "_playerBuffAssets", buff);
            var data = _Create<LocalizationData>();
            data.LocalizePlayerBuff.Add(new() { Id = "status", Title = "狀態", Info = "{:level} {:count}" });
            Assert.That(_Issues(catalog, data), Is.Empty);
            data.LocalizePlayerBuff[0].Info += " {:flag}";
            Assert.That(_Issues(catalog, data).OfType<ValidationIssue.UnsupportedLocalizationParameter>()
                .Single().Parameter, Is.EqualTo("flag"));
        }

        [Test]
        public void DispositionValidation_RequiresConfiguredIdsOnly()
        {
            var data = _Create<LocalizationData>();
            var settings = _Create<DispositionSettings>();
            settings.Entries = new() { new() { Id = "custom", Range = 1 } };
            Assert.That(GameDataValidator.ValidateDispositionLocalization(data, settings), Has.Count.EqualTo(1));
            data.LocalizeKeyWord.Add(new() { Id = "custom", Title = "自訂", Info = "說明" });
            Assert.That(GameDataValidator.ValidateDispositionLocalization(data, settings), Is.Empty);
        }

        [Test]
        public void DispositionSettings_PreservesConfiguredOrderAndBoundaries()
        {
            var settings = _Create<DispositionSettings>();
            settings.Entries = new()
            {
                new() { Id = "low", Range = 2, RecoverEnergyPoint = 3, DrawCardCount = 4 },
                new() { Id = "high", Range = 3, RecoverEnergyPoint = 6, DrawCardCount = 7 }
            };
            var library = new DispositionLibrary(settings.ToData());
            Assert.That(settings.Entries.Select(row => row.Id), Is.EqualTo(new[] { "low", "high" }));
            Assert.That(library.MaxDisposition, Is.EqualTo(4));
            Assert.That(library.GetDispositionId(1), Is.EqualTo("low"));
            Assert.That(library.GetDispositionId(2), Is.EqualTo("high"));
            Assert.That(library.GetRecoverEnergyPoint(0), Is.EqualTo(3));
            Assert.That(library.GetDrawCardCount(4), Is.EqualTo(7));
        }

        [TestCase(0, 1, 1)]
        [TestCase(1, -1, 1)]
        [TestCase(1, 1, -1)]
        public void DispositionValidation_RejectsInvalidNumericRules(int range, int energy, int draw)
        {
            var data = _Create<LocalizationData>();
            data.LocalizeKeyWord.Add(new() { Id = "value", Title = "數值", Info = "說明" });
            var settings = _Create<DispositionSettings>();
            settings.Entries.Add(new() { Id = "value", Range = range, RecoverEnergyPoint = energy, DrawCardCount = draw });
            Assert.That(GameDataValidator.ValidateDispositionLocalization(data, settings)
                .OfType<ValidationIssue.InvalidDispositionValues>().Count(), Is.EqualTo(1));
        }

        [Test]
        public void DispositionValidation_RejectsMissingEmptyDuplicateAndOverflowSettings()
        {
            var data = _Create<LocalizationData>();
            data.LocalizeKeyWord.Add(new() { Id = "same", Title = "數值", Info = "說明" });
            Assert.That(GameDataValidator.ValidateDispositionLocalization(data, null)
                .OfType<ValidationIssue.MissingDispositionSettings>().Count(), Is.EqualTo(1));
            var settings = _Create<DispositionSettings>();
            Assert.That(GameDataValidator.ValidateDispositionLocalization(data, settings)
                .OfType<ValidationIssue.EmptyDispositionSettings>().Count(), Is.EqualTo(1));
            settings.Entries.Add(new() { Id = "same", Range = int.MaxValue });
            settings.Entries.Add(new() { Id = "same", Range = 1 });
            var issues = GameDataValidator.ValidateDispositionLocalization(data, settings);
            Assert.That(issues.OfType<ValidationIssue.DuplicateDispositionId>().Count(), Is.EqualTo(1));
            Assert.That(issues.OfType<ValidationIssue.DispositionRangeOverflow>().Count(), Is.EqualTo(1));
        }

        [Test]
        public void Localization_UsesSameKeyAcrossLocaleAssetsAndRejectsMissingLocaleCode()
        {
            var catalog = _Create<GameContentCatalog>();
            var chinese = _Create<LocalizationData>();
            var english = _Create<LocalizationData>();
            chinese.LocalizeUI.Add(new() { Id = "Confirm", Info = "確認" });
            english.LocaleCode = "en";
            english.LocalizeUI.Add(new() { Id = "Confirm", Info = "Confirm" });
            var chineseLibrary = new LocalizeLibrary(chinese.TitleInfoSettings(), chinese.InfoSettings());
            var englishLibrary = new LocalizeLibrary(english.TitleInfoSettings(), english.InfoSettings());
            Assert.That(chinese.LocaleCode, Is.EqualTo("zh-TW"));
            Assert.That(chineseLibrary.Get(LocalizeInfoType.UI, "Confirm").Info, Is.EqualTo("確認"));
            Assert.That(englishLibrary.Get(LocalizeInfoType.UI, "Confirm").Info, Is.EqualTo("Confirm"));
            Assert.That(_Issues(catalog, english), Is.Empty);
            english.LocaleCode = "";
            Assert.That(_Issues(catalog, english).OfType<ValidationIssue.MissingLocalizationLocale>().Count(), Is.EqualTo(1));
        }

        private static IReadOnlyList<ValidationIssue> _Issues(GameContentCatalog catalog, LocalizationData data)
            => GameDataValidator.ValidateLocalization(catalog, data, Array.Empty<PlayerData>());

        private static void _SetCatalog(GameContentCatalog catalog, string field, UnityEngine.Object asset)
        {
            var serialized = new SerializedObject(catalog);
            var array = serialized.FindProperty(field);
            array.arraySize = 1;
            array.GetArrayElementAtIndex(0).objectReferenceValue = asset;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
