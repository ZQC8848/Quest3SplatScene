// TEST SCRIPT - Remove before production

using GaussianSplatting.Runtime;
using UnityEditor;
using UnityEngine;

namespace GaussianSplatting.Editor
{
    public static class GaussianSplatServiceTest
    {
        [MenuItem("Tools/Gaussian Splats/Test: Create And Mount")]
        public static void Test()
        {
            string plyPath = "Assets/WorldLabClient/SPZFiles/946828a4a34544fa9736ae99f8bb13e6.spz";       // <-- replace with your PLY path
            string outputFolder = "Assets/GaussianAssets";     // <-- output folder

            Debug.Log($"[TEST] Creating asset from: {plyPath}");
            GaussianSplatAsset asset = GaussianSplatService.CreateAsset(plyPath, outputFolder);

            Debug.Log($"[TEST] Asset created: {asset.name}, splats: {asset.splatCount}");

            var go = GameObject.Find("GaussianSplats");
            if (go == null)
            {
                Debug.LogError("[TEST] Could not find GameObject named 'GaussianSplats' in the scene");
                return;
            }

            GaussianSplatService.MountToGameObject(asset, go);
            Debug.Log($"[TEST] Mounted to GaussianSplatRenderer.m_Asset on '{go.name}'");
        }
    }
}
