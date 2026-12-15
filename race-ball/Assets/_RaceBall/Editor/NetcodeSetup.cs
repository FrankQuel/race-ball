using System;
using System.IO;
using System.Reflection;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RaceBall.StageThree.Editor
{
    /// <summary>
    /// Creates Resources/RaceBallSessionChannel.prefab, the network prefab that carries the session RPCs.
    /// Batch mode: Unity.exe -batchmode -quit -projectPath race-ball -executeMethod RaceBall.StageThree.Editor.NetcodeSetup.CreateChannel
    /// </summary>
    internal static class NetcodeSetup
    {
        internal const string ChannelPath = "Assets/_RaceBall/Resources/RaceBallSessionChannel.prefab";

        [MenuItem("Race Ball/Netcode/Rebuild session channel prefab")]
        public static void CreateChannel()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ChannelPath)!);
            var root = new GameObject("RaceBallSessionChannel");
            try
            {
                var networkObject = root.AddComponent<NetworkObject>();
                networkObject.SynchronizeTransform = false;
                networkObject.ActiveSceneSynchronization = false;
                networkObject.SceneMigrationSynchronization = false;
                root.AddComponent<RaceSessionChannel>();
                PrefabUtility.SaveAsPrefabAsset(root, ChannelPath);
            }
            finally { Object.DestroyImmediate(root); }

            AssetDatabase.ImportAsset(ChannelPath, ImportAssetOptions.ForceUpdate);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ChannelPath);
            var channel = prefab.GetComponent<NetworkObject>();
            if (channel.PrefabIdHash == 0)
                typeof(NetworkObject).GetMethod("OnValidate", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(channel, null);
            EditorUtility.SetDirty(prefab);
            AssetDatabase.SaveAssets();
            if (channel.PrefabIdHash == 0) throw new InvalidOperationException("The session channel prefab has no GlobalObjectIdHash.");
            Debug.Log("RACEBALL NETCODE channel prefab ready, GlobalObjectIdHash " + channel.PrefabIdHash);
        }

        /// <summary>Batch-mode checks that need no play mode: authority rules, tracks, server settings and Netcode payloads.</summary>
        public static void Verify()
        {
            try
            {
                Environment.SetEnvironmentVariable("RACE_BALL_ENV", "development");
                typeof(PhaseThreeVerification).GetMethod("CoreAndScenes", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null);
                PhaseFiveVerification.CheckAuthority();
                PhaseSixVerification.CheckEntryAndServer();
                Debug.Log("RACEBALL NETCODE VERIFY PASSED");
                EditorApplication.Exit(0);
            }
            catch (Exception error)
            {
                Debug.LogError("RACEBALL NETCODE VERIFY FAILED: " + (error.InnerException ?? error));
                EditorApplication.Exit(1);
            }
        }
    }
}
