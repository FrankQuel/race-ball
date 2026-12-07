using RaceBall.StageThree;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RaceBall.StageThree.Editor
{
    internal static class RaceBallEntry
    {
        private const string Title = "Assets/_RaceBall/Scenes/Menus/TitleScreen.unity";

        [MenuItem("Race Ball/Open Title Screen")]
        public static void OpenTitle()
        {
            if (EditorApplication.isPlaying || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Restore();
        }

        public static void Restore()
        {
            EditorPrefs.SetString("RaceBall.Environment", "production");
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(Title);
            EditorSceneManager.OpenScene(Title);
            Debug.Log("RACE BALL TITLE SCREEN READY");
        }
    }
}
