// TEST SCRIPT - Remove before production

using System.IO;
using UnityEditor;
using UnityEngine;

namespace GaussianSplatting.Editor
{
    public static class SpzConverterTest
    {
        // ---------------------------------------------------------------
        // Default paths – override in the MenuItem body if needed
        // ---------------------------------------------------------------
        private const string DefaultSpzAssetPath = "Assets/WorldLabClient/SPZFiles/30d90fc53b6c44dc8aca15dc7a47ff25.spz";
        private const string OutputPlyAssetPath  = "Assets/WorldLabClient/PLYFiles/TestSPZ_converted.ply";

        // ---------------------------------------------------------------
        // SPZ → PLY
        // ---------------------------------------------------------------
        [MenuItem("Tools/Gaussian Splats/Test: Convert SPZ → PLY")]
        public static void TestSpzToPly()
        {
            string spzAbs = Path.GetFullPath(DefaultSpzAssetPath);
            string plyAbs = Path.GetFullPath(OutputPlyAssetPath);

            Debug.Log($"[SpzConverterTest] Input  SPZ : {spzAbs}");
            Debug.Log($"[SpzConverterTest] Output PLY : {plyAbs}");

            if (!File.Exists(spzAbs))
            {
                Debug.LogError($"[SpzConverterTest] SPZ file not found: {spzAbs}\n" +
                               "Please place a .spz file at the path above, or change DefaultSpzAssetPath.");
                return;
            }

            // Make sure the output directory exists
            string outDir = Path.GetDirectoryName(plyAbs);
            if (!Directory.Exists(outDir))
            {
                Directory.CreateDirectory(outDir);
                Debug.Log($"[SpzConverterTest] Created output directory: {outDir}");
            }

            // Delete stale output so we can detect a fresh write
            if (File.Exists(plyAbs))
            {
                File.Delete(plyAbs);
                Debug.Log("[SpzConverterTest] Deleted previous output PLY.");
            }

            Debug.Log("[SpzConverterTest] Calling SpzConverter.ConvertToPly …");
            bool success = SpzConverter.ConvertToPly(spzAbs, plyAbs);

            if (success && File.Exists(plyAbs))
            {
                long bytes = new FileInfo(plyAbs).Length;
                Debug.Log($"[SpzConverterTest] ✅ Conversion SUCCEEDED. Output size: {bytes:N0} bytes\n  → {plyAbs}");

                // Refresh so the file appears in the Project window
                AssetDatabase.Refresh();
            }
            else if (success)
            {
                Debug.LogWarning("[SpzConverterTest] ⚠️  ConvertToPly returned true, but the output file was NOT created.\n" +
                                 "Check that the native spz_capi library is present in Assets/Plugins.");
            }
            else
            {
                Debug.LogError("[SpzConverterTest] ❌ ConvertToPly returned false. Conversion FAILED.\n" +
                               "Possible causes:\n" +
                               "  • Native library (spz_capi.dll / libspz_capi.so / libspz_capi.dylib) missing from Assets/Plugins.\n" +
                               "  • The SPZ file is corrupt or in an unsupported format.");
            }
        }

        // ---------------------------------------------------------------
        // PLY → SPZ (bonus round-trip test)
        // ---------------------------------------------------------------
        [MenuItem("Tools/Gaussian Splats/Test: Convert PLY → SPZ")]
        public static void TestPlyToSpz()
        {
            const string plyAssetPath = "Assets/WorldLabClient/PLYFiles/TestPLY.ply";
            const string outSpzAssetPath = "Assets/WorldLabClient/SPZFiles/TestPLY_converted.spz";

            string plyAbs    = Path.GetFullPath(plyAssetPath);
            string spzAbs    = Path.GetFullPath(outSpzAssetPath);

            Debug.Log($"[SpzConverterTest] Input  PLY : {plyAbs}");
            Debug.Log($"[SpzConverterTest] Output SPZ : {spzAbs}");

            if (!File.Exists(plyAbs))
            {
                Debug.LogError($"[SpzConverterTest] PLY file not found: {plyAbs}");
                return;
            }

            if (File.Exists(spzAbs))
            {
                File.Delete(spzAbs);
                Debug.Log("[SpzConverterTest] Deleted previous output SPZ.");
            }

            Debug.Log("[SpzConverterTest] Calling SpzConverter.ConvertToSpz …");
            bool success = SpzConverter.ConvertToSpz(plyAbs, spzAbs);

            if (success && File.Exists(spzAbs))
            {
                long bytes = new FileInfo(spzAbs).Length;
                Debug.Log($"[SpzConverterTest] ✅ Conversion SUCCEEDED. Output size: {bytes:N0} bytes\n  → {spzAbs}");
                AssetDatabase.Refresh();
            }
            else if (success)
            {
                Debug.LogWarning("[SpzConverterTest] ⚠️  ConvertToSpz returned true, but the output file was NOT created.");
            }
            else
            {
                Debug.LogError("[SpzConverterTest] ❌ ConvertToSpz returned false. Conversion FAILED.");
            }
        }

        // ---------------------------------------------------------------
        // Full round-trip: SPZ → PLY → SPZ
        // ---------------------------------------------------------------
        [MenuItem("Tools/Gaussian Splats/Test: Full Round-Trip SPZ → PLY → SPZ")]
        public static void TestRoundTrip()
        {
            string spzAbs      = Path.GetFullPath(DefaultSpzAssetPath);
            string plyAbs      = Path.GetFullPath("Assets/WorldLabClient/PLYFiles/RoundTrip_temp.ply");
            string spzOutAbs   = Path.GetFullPath("Assets/WorldLabClient/SPZFiles/RoundTrip_output.spz");

            Debug.Log("[SpzConverterTest] ── Round-Trip Test ──────────────────────────────");
            Debug.Log($"[SpzConverterTest] Step 1  SPZ → PLY : {spzAbs}  →  {plyAbs}");

            if (!File.Exists(spzAbs))
            {
                Debug.LogError($"[SpzConverterTest] Source SPZ not found: {spzAbs}");
                return;
            }

            // Step 1: SPZ → PLY
            bool step1 = SpzConverter.ConvertToPly(spzAbs, plyAbs);
            if (!step1 || !File.Exists(plyAbs))
            {
                Debug.LogError("[SpzConverterTest] ❌ Step 1 (SPZ→PLY) FAILED. Aborting round-trip.");
                return;
            }
            long plyBytes = new FileInfo(plyAbs).Length;
            Debug.Log($"[SpzConverterTest] ✅ Step 1 OK – PLY size: {plyBytes:N0} bytes");

            // Step 2: PLY → SPZ
            Debug.Log($"[SpzConverterTest] Step 2  PLY → SPZ : {plyAbs}  →  {spzOutAbs}");
            bool step2 = SpzConverter.ConvertToSpz(plyAbs, spzOutAbs);
            if (!step2 || !File.Exists(spzOutAbs))
            {
                Debug.LogError("[SpzConverterTest] ❌ Step 2 (PLY→SPZ) FAILED.");
                return;
            }
            long spzBytes  = new FileInfo(spzAbs).Length;
            long spzOutBytes = new FileInfo(spzOutAbs).Length;
            Debug.Log($"[SpzConverterTest] ✅ Step 2 OK – SPZ size: {spzOutBytes:N0} bytes  (original: {spzBytes:N0} bytes)");

            Debug.Log("[SpzConverterTest] ✅ Full round-trip SUCCEEDED.");
            AssetDatabase.Refresh();
        }
    }
}

