using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using MortalGame.Exceptions;
using MortalGame.GameData;
using MortalGame.GameModel;
using UnityEditor;
using UnityEngine;

namespace MortalGame.Editor
{
    public static partial class GameDataValidator
    {
        private static void _ValidateDisplayedLocalization(GameContentCatalog catalog, LocalizationData data, ICollection<ValidationIssue> errors)
        {
            var keywords = new HashSet<string>();
            foreach (var asset in catalog.CardAssets.Where(asset => asset != null && asset.CardData != null))
            {
                var card = asset.CardData;
                if (card.Type != CardType.None) keywords.Add(card.Type.ToString());
                foreach (var property in card.PropertyDatas ?? new())
                {
                    if (property == null) continue;
                    try { keywords.UnionWith(CardPropertyEntityFactory.CreateDefault().Create(property).Keywords); }
                    catch (UnregisteredDataTypeException) { errors.Add(new ValidationIssue.UnsupportedLocalizationProperty(card.ID, property.GetType())); }
                }
                _ValidateTemplateParameters(data.LocalizeCard, card.ID, new[] { "cost", "power" }, errors);
            }
            foreach (var asset in catalog.CardBuffAssets.Where(asset => asset != null && asset.Data != null))
            {
                var buff = asset.Data;
                foreach (var timing in (buff.Effects ?? new()).Keys.Where(timing => timing != CardTriggeredTiming.None))
                    keywords.Add(timing.ToString());
                foreach (var property in buff.PropertyDatas ?? new())
                {
                    if (property == null) continue;
                    try { keywords.UnionWith(CardBuffPropertyEntityFactory.CreateDefault().Create(property).Keywords); }
                    catch (UnregisteredDataTypeException) { errors.Add(new ValidationIssue.UnsupportedLocalizationProperty(buff.ID, property.GetType())); }
                }
                _ValidateTemplateParameters(data.LocalizeCardBuff, buff.ID, new[] { "level" }, errors);
            }
            foreach (var asset in catalog.PlayerBuffAssets.Where(asset => asset != null && asset.Data != null))
            {
                var buff = asset.Data;
                _ValidateTemplateParameters(data.LocalizePlayerBuff, buff.ID,
                    (buff.Sessions ?? new()).Where(pair => pair.Value is SessionInteger).Select(pair => pair.Key).Append("level"), errors);
            }
            var keys = (data.LocalizeKeyWord ?? new()).Where(row => row != null).Select(row => row.Id).ToHashSet();
            _ValidateLocalizationKeys(keywords.Select(key => (key, $"實際顯示關鍵字[{key}]")), keys,
                nameof(LocalizationData.LocalizeKeyWord), errors);
        }

        private static void _ValidateTemplateParameters(IEnumerable<LocalizationTitleEntry> rows, string id,
            IEnumerable<string> supported, ICollection<ValidationIssue> errors)
        {
            var allowed = supported.ToHashSet();
            foreach (var row in (rows ?? Enumerable.Empty<LocalizationTitleEntry>()).Where(row => row != null && row.Id == id))
                foreach (Match match in Regex.Matches(row.Info ?? "", @"\{:(\w+)\}"))
                    if (!allowed.Contains(match.Groups[1].Value))
                        errors.Add(new ValidationIssue.UnsupportedLocalizationParameter(id, match.Groups[1].Value));
        }

        public static IReadOnlyList<ValidationIssue> ValidateDispositionLocalization(LocalizationData data, DispositionSettings settings)
        {
            if (data == null) return new[] { new ValidationIssue.MissingLocalizationData() };
            if (settings == null) return new[] { new ValidationIssue.MissingDispositionSettings() };
            var errors = new List<ValidationIssue>();
            var entries = settings.Entries ?? new();
            if (entries.Count == 0) errors.Add(new ValidationIssue.EmptyDispositionSettings());
            var ids = new HashSet<string>();
            for (var index = 0; index < entries.Count; index++)
            {
                var entry = entries[index];
                if (entry == null || string.IsNullOrWhiteSpace(entry.Id))
                {
                    errors.Add(new ValidationIssue.InvalidDispositionId(index));
                    if (entry == null) continue;
                }
                else if (!ids.Add(entry.Id)) errors.Add(new ValidationIssue.DuplicateDispositionId(entry.Id));
                if (entry.Range <= 0 || entry.RecoverEnergyPoint < 0 || entry.DrawCardCount < 0)
                    errors.Add(new ValidationIssue.InvalidDispositionValues(index, entry.Id));
            }
            if (entries.Where(entry => entry != null).Sum(entry => (long)entry.Range) > int.MaxValue)
                errors.Add(new ValidationIssue.DispositionRangeOverflow());
            var keys = (data.LocalizeKeyWord ?? new()).Where(row => row != null).Select(row => row.Id).ToHashSet();
            _ValidateLocalizationKeys(entries.Where(row => row != null)
                .Select(row => (row.Id, $"Disposition[{row.Id}]")), keys, nameof(LocalizationData.LocalizeKeyWord), errors);
            return errors;
        }

        public static IReadOnlyList<ValidationIssue> ValidateInterfaceLocalization(LocalizationData data)
        {
            if (data == null) return new[] { new ValidationIssue.MissingLocalizationData() };
            var errors = new List<ValidationIssue>();
            var keys = (data.LocalizeUI ?? new()).Where(row => row != null).Select(row => row.Id).ToHashSet();
            // 這兩個 key 由 Presenter 直接使用，其餘介面 key 讀取正式 Prefab 的配置。
            _ValidateLocalizationKeys(new[] { "CardSelection_Rejected", "CardSelection_InsufficientCandidates" }
                .Select(key => (key, $"選取失敗提示[{key}]")), keys, nameof(LocalizationData.LocalizeUI), errors);
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefab" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                foreach (var panel in prefab.GetComponentsInChildren<MortalGame.GameView.CardSelectionPanel>(true))
                {
                    var serialized = new SerializedObject(panel);
                    foreach (var field in new[] { "_visibleButtonLocalizeKey", "_confirmButtonLocalizeKey",
                        "_textSettings.DefaultPromptKey", "_textSettings.StepFormatKey",
                        "_textSettings.OptionalCountFormatKey", "_textSettings.RequiredCountFormatKey" })
                    {
                        var key = serialized.FindProperty(field).stringValue;
                        _ValidateLocalizationKeys(new[] { (key, $"{path} / {field}[{key}]") }, keys, nameof(LocalizationData.LocalizeUI), errors);
                        if (!field.EndsWith("FormatKey")) continue;
                        foreach (var row in (data.LocalizeUI ?? new()).Where(row => row != null && row.Id == key))
                        {
                            try { string.Format(row.Info ?? "", 1, 2); }
                            catch (System.FormatException) { errors.Add(new ValidationIssue.InvalidLocalizationFormat(key)); }
                        }
                    }
                }
            }
            return errors;
        }
    }

    public abstract partial record ValidationIssue
    {
        public sealed record MissingLocalizationLocale : ValidationIssue
        {
            public override string Message => "LocalizationData.LocaleCode 不可為空，例如 zh-TW、en 或 ja";
        }

        public sealed record MissingDispositionSettings : ValidationIssue
        {
            public override string Message => "缺少 DispositionSettings 好感度設定資產";
        }

        public sealed record EmptyDispositionSettings : ValidationIssue
        {
            public override string Message => "DispositionSettings 至少需要一個好感度區間";
        }

        public sealed record InvalidDispositionId(int Index) : ValidationIssue
        {
            public override string Message => $"DispositionSettings.Entries[{Index}] 或其 ID 不可為空";
        }

        public sealed record DuplicateDispositionId(string Id) : ValidationIssue
        {
            public override string Message => $"DispositionSettings 的 ID 重複：{Id}";
        }

        public sealed record InvalidDispositionValues(int Index, string Id) : ValidationIssue
        {
            public override string Message => $"DispositionSettings.Entries[{Index}]（{Id}）的區間必須大於 0，恢復氣力與抽牌數不可小於 0";
        }

        public sealed record DispositionRangeOverflow : ValidationIssue
        {
            public override string Message => "DispositionSettings 的區間總和超出整數範圍";
        }

        public sealed record UnsupportedLocalizationProperty(string Id, System.Type PropertyType) : ValidationIssue
        {
            public override string Message => $"內容[{Id}] 的屬性尚無關鍵字契約：{PropertyType.Name}";
        }

        public sealed record UnsupportedLocalizationParameter(string Id, string Parameter) : ValidationIssue
        {
            public override string Message => $"本地化文字[{Id}] 包含顯示端未提供的描述參數：{Parameter}";
        }

        public sealed record InvalidLocalizationFormat(string Id) : ValidationIssue
        {
            public override string Message => $"UI 文字[{Id}] 的格式參數無效，只支援 {{0}} 與 {{1}}";
        }
    }
}
