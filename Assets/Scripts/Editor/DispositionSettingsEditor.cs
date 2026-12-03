using MortalGame.GameData;
using UnityEditor;

namespace MortalGame.Editor
{
    public static class DispositionSettingsEditor
    {
        [MenuItem("MortalGame/遊戲設定/好感度設定")]
        public static void Open()
        {
            var settings = AssetDatabase.LoadAssetAtPath<DispositionSettings>(ProjectAssetPaths.GameContent.DispositionSettings);
            Selection.activeObject = settings;
            if (settings != null) EditorGUIUtility.PingObject(settings);
        }

    }
}
