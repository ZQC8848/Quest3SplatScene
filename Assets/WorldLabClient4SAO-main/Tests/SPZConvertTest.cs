// 测试脚本 — 仅用于测试 SPZ → PLY 转换，生产环境请移除

using System.IO;
using UnityEditor;
using UnityEngine;

namespace GaussianSplatting.Editor
{
    public static class SPZConvertTest
    {
        // ── 配置区域：修改这两个路径后执行菜单项 ──────────────────────────────
        // SPZ 输入文件（Unity 相对路径或绝对路径均可）
        const string kInputSpzPath  = "Assets/StreamingAssets/input.spz";

        // PLY 输出文件夹（Unity 相对路径）
        const string kOutputPlyFolder = "Assets/WorldLabClient/PLYFiles";
        // ───────────────────────────────────────────────────────────────────────

        [MenuItem("Tools/WorldLabs/Test: SPZ → PLY Convert")]
        public static void RunConvertTest()
        {
            Debug.Log("[SPZConvertTest] 开始 SPZ → PLY 转换测试…");

            string projectRoot = Application.dataPath.Substring(
                0, Application.dataPath.Length - "Assets".Length);

            // 解析输入路径为绝对路径
            string absSpz = Path.IsPathRooted(kInputSpzPath)
                ? kInputSpzPath
                : Path.GetFullPath(Path.Combine(projectRoot, kInputSpzPath));

            // 检查输入文件是否存在
            if (!File.Exists(absSpz))
            {
                Debug.LogError($"[SPZConvertTest] 输入 SPZ 文件不存在：{absSpz}");
                return;
            }
            Debug.Log($"[SPZConvertTest] 输入文件：{absSpz}  ({new FileInfo(absSpz).Length / 1024} KB)");

            // 准备输出目录和路径
            string absPlyDir = Path.GetFullPath(Path.Combine(projectRoot, kOutputPlyFolder));
            Directory.CreateDirectory(absPlyDir);

            string plyFileName = Path.ChangeExtension(Path.GetFileName(absSpz), ".ply");
            string absPly      = Path.Combine(absPlyDir, plyFileName);

            Debug.Log($"[SPZConvertTest] 输出文件：{absPly}");

            // 执行转换
            bool success = SpzConverter.ConvertToPly(absSpz, absPly);

            if (!success)
            {
                Debug.LogError("[SPZConvertTest] SpzConverter.ConvertToPly 返回 false，转换失败。");
                return;
            }

            // 验证输出文件
            if (!File.Exists(absPly))
            {
                Debug.LogError($"[SPZConvertTest] 转换报告成功，但输出文件未找到：{absPly}");
                return;
            }

            long plySize = new FileInfo(absPly).Length;
            Debug.Log($"[SPZConvertTest] 转换成功！输出文件大小：{plySize / 1024} KB，路径：{absPly}");

            // 刷新 AssetDatabase，让 Unity 识别新生成的 PLY
            AssetDatabase.Refresh(ImportAssetOptions.ForceUncompressedImport);

            string unityRelativePly = $"{kOutputPlyFolder}/{plyFileName}";
            Debug.Log($"[SPZConvertTest] Unity 相对路径：{unityRelativePly}");
            Debug.Log("[SPZConvertTest] 测试完成。");
        }
    }
}

