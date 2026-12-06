using RaceBall.StageTwo;
using UnityEditor;
using UnityEngine;
namespace RaceBall.StageThree.Editor
{
    internal static class PhaseThreeSetup
    {
        [MenuItem("Race Ball/Environment/Development")]
        private static void Development() => EditorPrefs.SetString("RaceBall.Environment","development");
        [MenuItem("Race Ball/Environment/Production")]
        private static void Production() => EditorPrefs.SetString("RaceBall.Environment","production");
        [MenuItem("Race Ball/Environment/Development", true)]
        private static bool CheckDevelopment(){Menu.SetChecked("Race Ball/Environment/Development",EditorPrefs.GetString("RaceBall.Environment","production")=="development");return true;}
        [MenuItem("Race Ball/Environment/Production", true)]
        private static bool CheckProduction(){Menu.SetChecked("Race Ball/Environment/Production",EditorPrefs.GetString("RaceBall.Environment","production")=="production");return true;}
        public static void Configure()
        {
            var art=AssetDatabase.LoadAssetAtPath<RaceCatalog>("Assets/_RaceBall/Resources/RaceCatalog.asset");
            art.onlineBackground=Move("Online multiplayer menu.png");
            art.lobbyBackground=Move("loby.png");
            EditorUtility.SetDirty(art);
            AssetDatabase.SaveAssets();
            Debug.Log("RACEBALL ONLINE ART READY");
        }
        private static Texture2D Move(string filename)
        {
            string original="Assets/"+filename;
            string path="Assets/_RaceBall/UI/Backgrounds/"+filename;
            if(System.IO.File.Exists(original))
            {
                string issue=AssetDatabase.MoveAsset(original,path);
                if(!string.IsNullOrEmpty(issue))throw new System.IO.IOException(issue);
            }
            var importer=(TextureImporter)AssetImporter.GetAtPath(path);
            if(importer==null)throw new System.IO.FileNotFoundException(path);
            importer.npotScale=TextureImporterNPOTScale.None;
            importer.mipmapEnabled=false;
            importer.filterMode=FilterMode.Bilinear;
            importer.wrapMode=TextureWrapMode.Clamp;
            importer.maxTextureSize=2048;
            importer.textureCompression=TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
