using UnityEditor;
using UnityEditor.SceneManagement;

namespace GuildManager.Editor
{
    [InitializeOnLoad]
    internal static class MenuEntry
    {
        static MenuEntry() => EditorApplication.delayCall += () =>
        {
            var menu = AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/Scenes/Menu.unity");
            if (menu != null) EditorSceneManager.playModeStartScene = menu;
        };
    }
}
