// SPDX-License-Identifier: MIT

using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace GaussianSplatting.Editor.WorldLabs
{
    /// <summary>
    /// 变换矩阵分解结果，可直接应用到 Unity Transform。
    /// 由 align_ply.py 计算得出，表示将虚拟场景（source）对齐到真实房间（target）所需的变换。
    /// </summary>
    [Serializable]
    public struct TransformResult
    {
        /// <summary>世界空间平移 (x, y, z)</summary>
        public Vector3    translate;

        /// <summary>旋转四元数（xyzw，与 Unity Quaternion 内部顺序一致）</summary>
        public Quaternion rotation;

        /// <summary>每轴缩放 (sx, sy, sz)，刚性配准时接近 (1,1,1)</summary>
        public Vector3    scale;

        /// <summary>配准质量：内点比例 [0,1]，越高越好</summary>
        public float      fitness;

        /// <summary>配准质量：内点 RMSE，越低越好</summary>
        public float      inlierRmse;

        /// <summary>
        /// 将此变换应用到指定 Transform（覆盖 localPosition / localRotation / localScale）。
        /// </summary>
        public void ApplyTo(Transform t)
        {
            t.localPosition = translate;
            t.localRotation = rotation;
            t.localScale    = scale;
        }

        public override string ToString() =>
            $"translate={translate}  rotation={rotation}  scale={scale}  fitness={fitness:F4}  rmse={inlierRmse:F6}";
    }

    /// <summary>
    /// 调用 align_ply.py（Open3D）计算将 source PLY（虚拟场景/Gaussian Splat）
    /// 对齐到 target PLY（MRUK 真实房间点云）所需的变换矩阵，返回 <see cref="TransformResult"/>。
    ///
    /// 两个 PLY 的初始状态：
    ///   - source（Generated.ply）  : WorldLabs AI 生成，坐标系任意，与真实世界无关。
    ///   - target（OriginalRoom.ply）: MRUK 扫描导出，坐标系与 Unity 世界空间对齐。
    /// 目标：求变换 T，使 source 在 Unity 中与 target（真实房间）重合。
    ///
    /// 需要 Python 3 并安装：open3d plyfile scipy numpy
    /// </summary>
    public static class PlyAligner
    {
        // align_ply.py 相对于 Unity 项目根目录的路径
        const string kScriptUnityPath = "Assets/WorldLabClient4SAO-main/Tools/Aligner/align_ply.py";

        /// <summary>Python 可执行文件名，若 python3 不在 PATH 可在此覆盖（如 "py" / "/usr/bin/python3"）</summary>
        public static string PythonExecutable { get; set; } = "py";

        /// <summary>
        /// 计算将 <paramref name="virtualRoomPlyPath"/> 对齐到 <paramref name="realRoomPlyPath"/> 的变换矩阵。
        /// 接受 Unity 相对路径（如 "Assets/.../Generated.ply"）或绝对路径。
        /// </summary>
        /// <param name="realRoomPlyPath">target PLY — 真实房间点云（OriginalRoom.ply），由外部传入，不会被修改</param>
        /// <param name="virtualRoomPlyPath">source PLY — 虚拟场景（Generated.ply），由外部传入</param>
        /// <param name="outputJsonPath">JSON 输出路径；为 null 时自动在 virtualRoomPly 同目录生成 transform.json</param>
        /// <param name="voxelSize">体素大小，0 = 自动估算</param>
        /// <param name="ransacRuns">RANSAC 重复次数，建议 1-5</param>
        /// <param name="icpDistance">ICP 对应距离倍数（相对 voxelSize）</param>
        /// <returns>包含 translate / rotation / scale 的 <see cref="TransformResult"/></returns>
        public static async Task<TransformResult> GetTransformMatrix(
            string realRoomPlyPath,
            string virtualRoomPlyPath,
            string outputJsonPath = null,
            float  voxelSize      = 0f,
            int    ransacRuns     = 1,
            float  icpDistance    = 0.4f,
            CancellationToken ct  = default)
        {
            string projectRoot = Application.dataPath.Substring(
                0, Application.dataPath.Length - "Assets".Length);

            string scriptPath = Path.GetFullPath(Path.Combine(projectRoot, kScriptUnityPath));
            string absSource  = ResolveToAbsolutePath(virtualRoomPlyPath, projectRoot);
            string absRef     = ResolveToAbsolutePath(realRoomPlyPath,    projectRoot);

            // 确定 JSON 输出路径
            string absJson;
            if (!string.IsNullOrEmpty(outputJsonPath))
            {
                absJson = ResolveToAbsolutePath(outputJsonPath, projectRoot);
                if (!absJson.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                    absJson = Path.ChangeExtension(absJson, ".json");
            }
            else
            {
                absJson = Path.Combine(
                    Path.GetDirectoryName(absSource) ?? projectRoot,
                    "transform.json");
            }

            if (!File.Exists(scriptPath))
                throw new FileNotFoundException(
                    $"[PlyAligner] align_ply.py not found at: {scriptPath}");
            if (!File.Exists(absSource))
                throw new FileNotFoundException($"[PlyAligner] Virtual room PLY not found: {absSource}");
            if (!File.Exists(absRef))
                throw new FileNotFoundException($"[PlyAligner] Real room PLY not found: {absRef}");

            // 构建命令行参数
            var args = new StringBuilder();
            args.Append($"\"{scriptPath}\" \"{absSource}\" \"{absRef}\" -o \"{absJson}\"");
            if (voxelSize > 0f)
                args.Append($" --voxel-size {voxelSize.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
            if (ransacRuns > 1)
                args.Append($" --ransac-runs {ransacRuns}");
            args.Append($" --icp-distance {icpDistance.ToString(System.Globalization.CultureInfo.InvariantCulture)}");

            Debug.Log($"[PlyAligner] {PythonExecutable} {args}");

            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName               = PythonExecutable,
                Arguments              = args.ToString(),
                UseShellExecute        = false,
                RedirectStandardOutput = true,
                RedirectStandardError  = true,
                CreateNoWindow         = true,
            };

            using var process = new System.Diagnostics.Process { StartInfo = psi };
            var stderr = new StringBuilder();

            process.OutputDataReceived += (_, e) =>
            {
                if (e.Data != null) Debug.Log($"[PlyAligner] {e.Data}");
            };
            process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data != null) stderr.AppendLine(e.Data);
            };

            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            await Task.Run(() => process.WaitForExit(), ct);

            if (process.ExitCode != 0)
                throw new Exception(
                    $"[PlyAligner] align_ply.py 执行失败 (exit code {process.ExitCode}):\n{stderr}");

            string stderrStr = stderr.ToString().Trim();
            if (!string.IsNullOrEmpty(stderrStr))
                Debug.LogWarning($"[PlyAligner] stderr:\n{stderrStr}");

            // 读取并解析 JSON，转换为 TransformResult
            if (!File.Exists(absJson))
                throw new FileNotFoundException(
                    $"[PlyAligner] 未找到输出 JSON: {absJson}");

            string jsonText = File.ReadAllText(absJson);
            TransformResult result = ParseTransformJson(jsonText);

            Debug.Log($"[PlyAligner] 对齐完成 → {result}");
            Debug.Log($"[PlyAligner] JSON 路径: {absJson}");
            Debug.Log($"[PlyAligner] JSON 内容:\n{jsonText}");
            return result;
        }

        // ---------------------------------------------------------------------------
        // JSON 解析 — 使用 Unity 内置 JsonUtility（避免额外依赖）
        // ---------------------------------------------------------------------------

        [Serializable]
        private class TransformJson
        {
            public float[] translate  = new float[3];
            public float[] rotation   = new float[4]; // xyzw
            public float[] scale      = new float[3];
            public float   fitness;
            public float   inlier_rmse;
        }

        private static TransformResult ParseTransformJson(string json)
        {
            var data = JsonUtility.FromJson<TransformJson>(json);

            return new TransformResult
            {
                translate  = new Vector3(data.translate[0], data.translate[1], data.translate[2]),
                // Unity Quaternion(x,y,z,w) — 与 Python 输出的 xyzw 顺序一致
                rotation   = new Quaternion(data.rotation[0], data.rotation[1],
                                            data.rotation[2], data.rotation[3]),
                scale      = new Vector3(data.scale[0], data.scale[1], data.scale[2]),
                fitness    = data.fitness,
                inlierRmse = data.inlier_rmse,
            };
        }

        // 绝对路径直接返回，相对路径拼接项目根目录
        static string ResolveToAbsolutePath(string path, string projectRoot)
        {
            if (Path.IsPathRooted(path)) return path;
            return Path.GetFullPath(Path.Combine(projectRoot, path));
        }
    }
}
