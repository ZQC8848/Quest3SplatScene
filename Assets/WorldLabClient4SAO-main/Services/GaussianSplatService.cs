using System.IO;
using System.Reflection;
using GaussianSplatting.Editor.Utils;
using GaussianSplatting.Runtime;
using UnityEditor;
using UnityEngine;

namespace GaussianSplatting.Editor
{
    public static class GaussianSplatService
    {
        /// <summary>
        /// Creates a GaussianSplatAsset from a PLY or SPZ file using Medium quality settings.
        /// If the input is an SPZ, it is first converted to PLY (written alongside the SPZ),
        /// then the PLY is used to build the asset.
        /// </summary>
        public static GaussianSplatAsset CreateAsset(string inputPath, string outputFolder)
        {
            // Auto-convert SPZ → PLY before handing off to the asset creator
            if (inputPath.EndsWith(".spz", System.StringComparison.OrdinalIgnoreCase))
            {
                inputPath = ConvertSpzToPly(inputPath);
                if (inputPath == null)
                    return null;
            }

            var creator = ScriptableObject.CreateInstance<GaussianSplatAssetCreator>();

            var type = typeof(GaussianSplatAssetCreator);
            type.GetField("m_InputFile", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.SetValue(creator, inputPath);
            type.GetField("m_OutputFolder", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.SetValue(creator, outputFolder);

            // Force Medium quality (enum value 2) regardless of saved EditorPrefs
            type.GetField("m_Quality", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.SetValue(creator, 2);
            type.GetMethod("ApplyQualityLevel", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.Invoke(creator, null);

            type.GetMethod("CreateAsset", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.Invoke(creator, null);

            ScriptableObject.DestroyImmediate(creator);

            // Determine the saved asset path the same way GaussianSplatAssetCreator does
            string displayName = FilePickerControl.PathToDisplayString(inputPath);
            string baseName = Path.GetFileNameWithoutExtension(displayName);
            string assetPath = $"{outputFolder}/{baseName}.asset";

            return AssetDatabase.LoadAssetAtPath<GaussianSplatAsset>(assetPath);
        }

        /// <summary>
        /// Assigns the asset to a GaussianSplatRenderer on the given GameObject,
        /// adding the component if it is not already present.
        /// </summary>
        public static void MountToGameObject(GaussianSplatAsset asset, GameObject go)
        {
            var renderer = go.GetComponent<GaussianSplatRenderer>();
            if (renderer == null)
                renderer = go.AddComponent<GaussianSplatRenderer>();
            renderer.m_Asset = asset;
        }

        private const string PlyOutputFolder = "Assets/WorldLabClient/PLYFiles";

        // Converts a Unity-relative SPZ path (e.g. "Assets/foo.spz") to PLY.
        // SpzConverter requires absolute paths, so we resolve against the project root.
        // The PLY is written to PlyOutputFolder. Returns the Unity-relative PLY path, or null on failure.
        private static string ConvertSpzToPly(string spzUnityPath)
        {
            // Application.dataPath ends with "/Assets"; remove it to get the project root (with trailing slash)
            string projectRoot = Application.dataPath.Substring(0, Application.dataPath.Length - "Assets".Length);
            string absSpz = Path.GetFullPath(Path.Combine(projectRoot, spzUnityPath));

            string plyFileName = Path.ChangeExtension(Path.GetFileName(absSpz), ".ply");
            string absPlyFolder = Path.GetFullPath(Path.Combine(projectRoot, PlyOutputFolder));
            Directory.CreateDirectory(absPlyFolder);
            string absPly = Path.Combine(absPlyFolder, plyFileName);

            Debug.Log($"[GaussianSplatService] Converting SPZ → PLY: {absSpz}");

            bool ok = SpzConverter.ConvertToPly(absSpz, absPly);
            if (!ok)
            {
                Debug.LogError($"[GaussianSplatService] SpzConverter.ConvertToPly failed for: {absSpz}");
                return null;
            }

            // Tell Unity about the newly written PLY before CreateAsset tries to read it
            AssetDatabase.Refresh(ImportAssetOptions.ForceUncompressedImport);

            // Convert the absolute PLY path back to a Unity-relative path
            return absPly.Substring(projectRoot.Length).Replace('\\', '/');
        }
    }
}
