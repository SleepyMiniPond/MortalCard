using System;
using System.Linq;
using MortalGame.GameData;
using UnityEditor;
using UnityEngine;

namespace MortalGame.Editor
{
    public sealed class LocalizationEditorWindow : EditorWindow
    {
        private static readonly string[] _tables = { "LocalizeCard", "LocalizeCardBuff", "LocalizePlayerBuff", "LocalizePlayer", "LocalizeKeyWord", "LocalizeUI" };
        private static readonly string[] _labels = { "卡牌", "卡牌 Buff", "玩家 Buff", "玩家", "關鍵字", "UI" };
        [SerializeField] private LocalizationData _data;
        [SerializeField] private int _category = 4;
        [SerializeField] private string _search = "";
        [SerializeField] private string _newId = "";
        private Vector2 _scroll;

        [MenuItem("MortalGame/本地化/文字編輯器")]
        public static void Open() => GetWindow<LocalizationEditorWindow>("本地化文字");

        public static void Locate(string table, string id)
        {
            var window = GetWindow<LocalizationEditorWindow>("本地化文字");
            window._data = AssetDatabase.LoadAssetAtPath<LocalizationData>(ProjectAssetPaths.GameContent.LocalizationData);
            window._category = Array.IndexOf(_tables, table);
            window._search = id ?? "";
            window._newId = id ?? "";
            window.Show();
        }

        private void OnEnable()
        {
            minSize = new Vector2(650, 450);
            Undo.undoRedoPerformed += Repaint;
        }
        private void OnDisable() => Undo.undoRedoPerformed -= Repaint;

        private void OnGUI()
        {
            _category = GUILayout.Toolbar(Mathf.Clamp(_category, 0, _labels.Length - 1), _labels);
            if (_data == null)
                _data = AssetDatabase.LoadAssetAtPath<LocalizationData>(ProjectAssetPaths.GameContent.LocalizationData);
            _data = (LocalizationData)EditorGUILayout.ObjectField("文字資產", _data, typeof(LocalizationData), false);
            if (_data == null)
            {
                EditorGUILayout.HelpBox("尚未指定文字資產。可由 Assets → Create → MortalGame → 本地化文字 建立，再拖入上方欄位。", MessageType.Info);
                return;
            }
            _search = EditorGUILayout.TextField("搜尋 ID／標題／說明", _search);
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            {
                var serialized = new SerializedObject(_data);
                serialized.Update();
                EditorGUILayout.PropertyField(serialized.FindProperty("LocaleCode"), new GUIContent("語系代碼"));
                var rows = serialized.FindProperty(_tables[_category]);
                _DrawTable(rows);
                serialized.ApplyModifiedProperties();
                _newId = EditorGUILayout.TextField("新增 ID", _newId);
                var exists = Enumerable.Range(0, rows.arraySize)
                    .Any(i => rows.GetArrayElementAtIndex(i).FindPropertyRelative("Id").stringValue == _newId);
                using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(_newId) || exists))
                    if (GUILayout.Button("建立缺漏文字"))
                    {
                        var index = rows.arraySize;
                        rows.arraySize++;
                        var row = rows.GetArrayElementAtIndex(index);
                        row.FindPropertyRelative("Id").stringValue = _newId;
                        var title = row.FindPropertyRelative("Title");
                        if (title != null) title.stringValue = "";
                        row.FindPropertyRelative("Info").stringValue = "";
                        serialized.ApplyModifiedProperties();
                        _search = _newId;
                    }
                if (exists) EditorGUILayout.HelpBox("此分類已有相同 ID，可直接搜尋並編輯。", MessageType.Info);
                if (GUILayout.Button("儲存文字資產")) AssetDatabase.SaveAssetIfDirty(_data);
            }
            EditorGUILayout.HelpBox("每份文字資產代表一個語系，各語系共用分類與 ID。變更支援 Undo；儲存後請驗證遊戲資料。下次進入戰鬥時載入新文字。", MessageType.None);
        }

        private void _DrawTable(SerializedProperty rows)
        {
            var area = GUILayoutUtility.GetRect(0, 100000, 0, 100000,
                GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            var width = Mathf.Max(minSize.x - 20, area.width - 16);
            var fields = _category == 5 ? new[] { "Id", "Info" } : new[] { "Id", "Title", "Info" };
            var labels = _category == 5 ? new[] { "ID", "Info" } : new[] { "ID", "Title", "Info" };
            var idWidth = Mathf.Clamp(width * 0.24f, 150, 240);
            var widths = _category == 5 ? new[] { idWidth, width - idWidth }
                : new[] { idWidth, Mathf.Clamp(width * 0.18f, 100, 180), width - idWidth - Mathf.Clamp(width * 0.18f, 100, 180) };
            var headerHeight = EditorGUIUtility.singleLineHeight + 4;
            GUI.Box(new Rect(area.x, area.y, width, headerHeight), GUIContent.none, EditorStyles.toolbar);
            var headerX = area.x;
            for (var column = 0; column < fields.Length; column++)
            {
                GUI.Label(new Rect(headerX + 4, area.y, widths[column] - 4, headerHeight), labels[column], EditorStyles.boldLabel);
                headerX += widths[column];
            }

            var textStyle = new GUIStyle(EditorStyles.textField) { alignment = TextAnchor.UpperLeft };
            var infoStyle = new GUIStyle(EditorStyles.textArea) { wordWrap = true };
            var visibleRows = Enumerable.Range(0, rows.arraySize).Where(index =>
            {
                var row = rows.GetArrayElementAtIndex(index);
                return string.IsNullOrEmpty(_search) || fields.Select(field =>
                {
                    var property = row.FindPropertyRelative(field);
                    return property.stringValue;
                }).Any(value => value?.IndexOf(_search, StringComparison.OrdinalIgnoreCase) >= 0);
            }).ToArray();
            var heights = visibleRows.Select(index => Mathf.Clamp(infoStyle.CalcHeight(
                new GUIContent(rows.GetArrayElementAtIndex(index).FindPropertyRelative("Info").stringValue), widths[widths.Length - 1]),
                headerHeight, headerHeight * 3)).ToArray();
            var viewport = new Rect(area.x, area.y + headerHeight, area.width, Mathf.Max(1, area.height - headerHeight));
            _scroll = GUI.BeginScrollView(viewport, _scroll, new Rect(0, 0, width, heights.Sum()), false, true);
            var y = 0f;
            for (var i = 0; i < visibleRows.Length; i++)
            {
                var row = rows.GetArrayElementAtIndex(visibleRows[i]);
                var height = heights[i];
                var x = 0f;
                for (var column = 0; column < fields.Length; column++)
                {
                    var property = row.FindPropertyRelative(fields[column]);
                    var cell = new Rect(x, y, widths[column], height);
                    if (fields[column] == "Info")
                        property.stringValue = EditorGUI.TextArea(cell, property.stringValue, infoStyle);
                    else
                        property.stringValue = EditorGUI.TextField(cell, property.stringValue, textStyle);
                    x += widths[column];
                }
                y += height;
            }
            GUI.EndScrollView();
        }
    }

    [InitializeOnLoad]
    internal static class LocalizationInspectorEntry
    {
        static LocalizationInspectorEntry() => UnityEditor.Editor.finishedDefaultHeaderGUI += _Draw;

        private static void _Draw(UnityEditor.Editor editor)
        {
            string table;
            string id;
            switch (editor.target)
            {
                case CardDataScriptableBase card: table = "LocalizeCard"; id = card.CardData?.ID; break;
                case CardBuffScriptable buff: table = "LocalizeCardBuff"; id = buff.Data?.ID; break;
                case PlayerBuffDataScriptable buff: table = "LocalizePlayerBuff"; id = buff.Data?.ID; break;
                default: return;
            }
            using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(id)))
                if (GUILayout.Button("編輯／建立對應本地化文字")) LocalizationEditorWindow.Locate(table, id);
        }
    }

}
