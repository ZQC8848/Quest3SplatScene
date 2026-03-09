// TEST SCRIPT - Remove before production

using System.IO;
using GaussianSplatting.Editor.WorldLabs;
using GaussianSplatting.Runtime;
using UnityEditor;
using UnityEngine;

namespace GaussianSplatting.Editor
{
    public static class WorldLabsFullPipelineTest
    {
        const string kApiToken       = "R9uWPlLN3UnTjD4N6hQvKdAPvFbZ6xG8";
        const string kImagePath      = "Assets/StreamingAssets/Panorama_20260308_111416.jpg";
        const string kOutputFolder   = "Assets/GaussianAssets";
        const string kGameObjectName = "GaussianSplats";

        // Optional: leave kTextPrompt empty to let WorldLabs auto-generate a caption.
        // Set kIsPano = true if your image is already a panorama (equirectangular).
        // Set kDisableRecaption = true to use kTextPrompt exactly as written (required for text guidance to work).
        const string kTextPrompt       = "A medieval dungeon-style room with rough stone walls, iron-barred cells, dim torchlight, mossy floors, rusty chains hanging from the ceiling, and a dark oppressive atmosphere.";
        const bool   kIsPano           = true;
        const bool   kDisableRecaption = true;

        [MenuItem("Tools/WorldLabs/Test: Full Pipeline (Image → Splat)")]
        public static async void RunFullPipeline()
        {
            Debug.Log("[Pipeline] Starting full pipeline...");

            // Step 1: Upload image and start world generation
            string operationUrl;
            try
            {
                operationUrl = await WorldLabsClient.GenerateWorldFromImage(
                    kImagePath, kApiToken,
                    displayName: "FullPipelineTest",
                    textPrompt: kTextPrompt,
                    isPano: kIsPano,
                    disableRecaption: kDisableRecaption);
                Debug.Log($"[Pipeline] Generation started: {operationUrl}");
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[Pipeline] GenerateWorldFromImage failed: {e.Message}");
                return;
            }

            // Step 2: Poll until the SPZ download URL is ready
            string spzUrl;
            try
            {
                spzUrl = await WorldLabsPoller.PollUntilReady(operationUrl, kApiToken);
                Debug.Log($"[Pipeline] SPZ URL ready: {spzUrl}");
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[Pipeline] PollUntilReady failed: {e.Message}");
                return;
            }

            // Step 3: Download SPZ to Assets/WorldLabClient/SPZFiles/
            string spzPath;
            try
            {
                spzPath = await WorldLabsPoller.DownloadSpz(spzUrl, kApiToken);
                Debug.Log($"[Pipeline] SPZ downloaded: {spzPath}");
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[Pipeline] DownloadSpz failed: {e.Message}");
                return;
            }

            // Step 4: Convert SPZ → PLY
            string plyPath = ConvertSpzToPly(spzPath);
            if (plyPath == null) return;
            Debug.Log($"[Pipeline] PLY ready: {plyPath}");

            // Step 5: Create GaussianSplatAsset from the PLY
            Debug.Log("[Pipeline] Creating GaussianSplatAsset...");
            GaussianSplatAsset asset = GaussianSplatService.CreateAsset(plyPath, kOutputFolder);
            if (asset == null)
            {
                Debug.LogError("[Pipeline] GaussianSplatService.CreateAsset returned null");
                return;
            }
            Debug.Log($"[Pipeline] Asset created: {asset.name}, splats: {asset.splatCount}");

            // Step 6: Mount to GaussianSplats GameObject in the open scene
            var go = GameObject.Find(kGameObjectName);
            if (go == null)
            {
                Debug.LogError($"[Pipeline] Could not find GameObject '{kGameObjectName}' in the scene. Create one first.");
                return;
            }

            GaussianSplatService.MountToGameObject(asset, go);
            Debug.Log($"[Pipeline] Mounted to '{go.name}'. Done!");
        }

        // Converts a Unity-relative SPZ path to PLY, writing into PLYFiles/.
        // Returns the Unity-relative PLY path, or null on failure.
        static string ConvertSpzToPly(string spzUnityPath)
        {
            const string kPlyFolder = "Assets/WorldLabClient/PLYFiles";
            string projectRoot = Application.dataPath.Substring(0, Application.dataPath.Length - "Assets".Length);
            string absSpz      = Path.GetFullPath(Path.Combine(projectRoot, spzUnityPath));
            string absPlyDir   = Path.GetFullPath(Path.Combine(projectRoot, kPlyFolder));
            string absPly      = Path.Combine(absPlyDir, Path.ChangeExtension(Path.GetFileName(absSpz), ".ply"));

            Directory.CreateDirectory(absPlyDir);
            Debug.Log($"[Pipeline] Converting SPZ → PLY: {Path.GetFileName(absSpz)}");

            if (!SpzConverter.ConvertToPly(absSpz, absPly))
            {
                Debug.LogError($"[Pipeline] SpzConverter.ConvertToPly failed for: {absSpz}");
                return null;
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceUncompressedImport);
            return $"{kPlyFolder}/{Path.GetFileName(absPly)}";
        }
    }
}
