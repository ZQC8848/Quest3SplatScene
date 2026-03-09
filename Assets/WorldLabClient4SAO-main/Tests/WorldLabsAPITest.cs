// TEST SCRIPT - Remove before production

using GaussianSplatting.Editor.WorldLabs;
using UnityEditor;
using UnityEngine;

namespace GaussianSplatting.Editor
{
    public static class WorldLabsAPITest
    {
        const string kApiToken   = "R9uWPlLN3UnTjD4N6hQvKdAPvFbZ6xG8";        // <-- paste your token
        const string kImagePath  = "Assets/WorldLabClient/ImageFiles/TestImage.jpg"; // <-- your image

        [MenuItem("Tools/WorldLabs/Test: Upload Image and Download SPZ")]
        public static async void TestDownloadSpz()
        {
            Debug.Log("[WorldLabsTest] Starting API test...");

            // Step 1: Upload image and kick off generation
            string operationUrl;
            try
            {
                operationUrl = await WorldLabsClient.GenerateWorldFromImage(
                    kImagePath,
                    kApiToken,
                    displayName: "APITest");

                Debug.Log($"[WorldLabsTest] Generation started. Operation URL: {operationUrl}");
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[WorldLabsTest] GenerateWorldFromImage failed: {e.Message}");
                return;
            }

            // Step 2: Poll until the world is ready and get the SPZ download URL
            string spzUrl;
            try
            {
                spzUrl = await WorldLabsPoller.PollUntilReady(operationUrl, kApiToken);
                Debug.Log($"[WorldLabsTest] SPZ URL received: {spzUrl}");
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[WorldLabsTest] PollUntilReady failed: {e.Message}");
                return;
            }

            // Step 3: Download the SPZ into Assets/WorldLabClient/SPZFiles/
            string spzPath;
            try
            {
                spzPath = await WorldLabsPoller.DownloadSpz(spzUrl, kApiToken);
                Debug.Log($"[WorldLabsTest] SPZ downloaded to: {spzPath}");
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[WorldLabsTest] DownloadSpz failed: {e.Message}");
                return;
            }

            Debug.Log($"[WorldLabsTest] Done. SPZ file is at: {spzPath}");
            EditorUtility.RevealInFinder(spzPath);
        }
    }
}
