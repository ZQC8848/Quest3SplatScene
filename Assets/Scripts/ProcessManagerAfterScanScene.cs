using System;
using System.IO;
using System.Threading.Tasks;
using GaussianSplatting.Editor;
using GaussianSplatting.Editor.WorldLabs;
using GaussianSplatting.Runtime;
using Unity.Collections;
using UnityEngine;

public class ProcessManagerAfterScanScene : MonoBehaviour
{
    // ── 依赖组件（在 Inspector 中拖入） ──────────────────────────────────────
    [Header("依赖组件")]
    [Tooltip("负责拍摄 360 全景图的脚本")]
    public My360ScreenShotCapture screenShotCapture;

    [Tooltip("负责将 MRUK 房间导出为点云 PLY 的脚本")]
    public MeshToPointCloudExporter meshToPointCloudExporter;

    // ── 虚拟场景 ─────────────────────────────────────────────────────────────
    [Header("虚拟场景")]
    [Tooltip("虚拟房间根节点 Transform，对齐完成后变换（位置/旋转/缩放）会写入此节点")]
    public Transform virtualRoomTransform;

    [Tooltip("用于显示 Gaussian Splat 的 Renderer，GaussianSplatAsset 生成后会挂载到此组件")]
    public GaussianSplatRenderer gaussianSplatRenderer;

    [Tooltip("GaussianSplatAsset 生成后保存到此 Unity 相对路径文件夹")]
    public string gaussianAssetOutputFolder = "Assets/GaussianAssets";

    // ── WorldLabs API 设置 ───────────────────────────────────────────────────
    [Header("WorldLabs API 设置")]
    public string apiToken = "R9uWPlLN3UnTjD4N6hQvKdAPvFbZ6xG8";

    [Tooltip("发送给 WorldLabs 的文字提示词；disableRecaption=true 时此字段必填")]
    public string textPrompt = "A medieval dungeon-style room with rough stone walls, iron-barred cells, dim torchlight, mossy floors, rusty chains hanging from the ceiling, and a dark oppressive atmosphere.";

    // disableRecaption=true 时的保底提示词（与 WorldLabsFullPipelineTest.kTextPrompt 一致）
    const string kFallbackTextPrompt = "A medieval dungeon-style room with rough stone walls, iron-barred cells, dim torchlight, mossy floors, rusty chains hanging from the ceiling, and a dark oppressive atmosphere.";

    [Tooltip("上传图像是否为全景图（等距柱状投影）")]
    public bool isPano = true;

    [Tooltip("是否禁用重新描述，设为 true 时 textPrompt 会原样使用")]
    public bool disableRecaption = true;

    // ── 文件路径 ─────────────────────────────────────────────────────────────
    [Header("文件路径（留空使用默认）")]
    [Tooltip("Generated.ply 的绝对路径。留空时自动存到 StreamingAssets；也作为 RunFromExistingPly 的默认虚拟场景 PLY 路径")]
    public string generatedPlyPath = "";

    [Tooltip("OriginalRoom.ply 的绝对路径。留空时自动存到 StreamingAssets；也作为 RunFromExistingPly 的默认真实房间 PLY 路径")]
    public string originalRoomPlyPath = "";

    // ── 运行时状态（只读展示） ───────────────────────────────────────────────
    [Header("运行时状态（只读）")]
    [ReadOnly] public string currentStep  = "未开始";
    [ReadOnly] public bool   isRunning    = false;

    // ── 内部记录 ─────────────────────────────────────────────────────────────
    // 第一步截图完成后，通过回调拿到文件路径，再继续后续异步流程
    private TaskCompletionSource<string> _screenshotTcs;

    // ─────────────────────────────────────────────────────────────────────────
    //  公开入口：依次执行四步流程
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// 启动完整流程（可挂载到 UI 按钮 OnClick 或其他事件上）
    /// </summary>
    public async void RunFullPipeline()
    {
        if (isRunning)
        {
            Debug.LogWarning("[ProcessManager] 流程已在运行中，请勿重复触发。");
            return;
        }
        isRunning = true;
        try   { await ExecutePipeline(); }
        catch (Exception e) { Debug.LogError($"[ProcessManager] 流程异常终止：{e.Message}"); }
        finally { isRunning = false; }
    }

    /// <summary>
    /// 跳过截图 / 导出 / WorldLabs 生成步骤，
    /// 直接使用已有的两个 PLY 文件执行第四步（创建 Asset + 挂载）和第五步（对齐）。
    /// </summary>
    /// <param name="existingGeneratedPly">Generated.ply 的绝对路径（WorldLabs 生成的虚拟场景）</param>
    /// <param name="existingRealRoomPly">OriginalRoom.ply 的绝对路径（MRUK 扫描导出的真实房间）</param>
    public async void RunFromExistingPly(string existingGeneratedPly = "", string existingRealRoomPly = "")
    {
        // 参数为空时使用 Inspector 中设置的公开字段
        if (string.IsNullOrEmpty(existingGeneratedPly))
            existingGeneratedPly = generatedPlyPath;
        if (string.IsNullOrEmpty(existingRealRoomPly))
            existingRealRoomPly = originalRoomPlyPath;

        if (isRunning)
        {
            Debug.LogWarning("[ProcessManager] 流程已在运行中，请勿重复触发。");
            return;
        }
        if (!File.Exists(existingGeneratedPly))
        {
            Debug.LogError($"[ProcessManager] Generated PLY 不存在：{existingGeneratedPly}");
            return;
        }
        if (!File.Exists(existingRealRoomPly))
        {
            Debug.LogError($"[ProcessManager] Real Room PLY 不存在：{existingRealRoomPly}");
            return;
        }
        isRunning = true;
        try   { await ExecuteFromStep4(existingGeneratedPly, existingRealRoomPly); }
        catch (Exception e) { Debug.LogError($"[ProcessManager] 流程异常终止：{e.Message}"); }
        finally { isRunning = false; }
    }

    /// <summary>
    /// 单独测试第五步：使用已有的两个 PLY 文件计算对齐变换矩阵，并应用到 virtualRoomTransform。
    /// 路径从 Inspector 字段 generatedPlyPath / originalRoomPlyPath 读取；
    /// 不执行第四步（不创建/挂载 GaussianSplatAsset）。
    /// 参照 WorldLabsFullPipelineTest 的测试函数格式。
    /// </summary>
    public async void TestStep5AlignOnly()
    {
        // ── 路径校验 ──────────────────────────────────────────────────────────
        string genPly  = generatedPlyPath;
        string realPly = originalRoomPlyPath;

        if (string.IsNullOrEmpty(genPly) || !File.Exists(genPly))
        {
            Debug.LogError($"[TestStep5] Generated PLY 不存在，请在 Inspector 中填写 generatedPlyPath。当前值：\"{genPly}\"");
            return;
        }
        if (string.IsNullOrEmpty(realPly) || !File.Exists(realPly))
        {
            Debug.LogError($"[TestStep5] Real Room PLY 不存在，请在 Inspector 中填写 originalRoomPlyPath。当前值：\"{realPly}\"");
            return;
        }
        if (virtualRoomTransform == null)
        {
            Debug.LogError("[TestStep5] virtualRoomTransform 未赋值，请在 Inspector 中拖入。");
            return;
        }

        if (isRunning)
        {
            Debug.LogWarning("[TestStep5] 流程已在运行中，请稍后再试。");
            return;
        }

        isRunning = true;
        SetStep("第五步（测试）：计算对齐变换矩阵…");

        try
        {
            Debug.Log($"[TestStep5] source（虚拟）：{genPly}");
            Debug.Log($"[TestStep5] target（真实）：{realPly}");

            TransformResult result = await PlyAligner.GetTransformMatrix(
                realRoomPlyPath:    realPly,
                virtualRoomPlyPath: genPly);

            Debug.Log($"[TestStep5] 对齐结果：{result}");
            result.ApplyTo(virtualRoomTransform);

            SetStep("第五步（测试）完成！变换已应用到 virtualRoomTransform。");
        }
        catch (Exception e)
        {
            Debug.LogError($"[TestStep5] PlyAligner.GetTransformMatrix 失败：{e.Message}");
            SetStep("第五步（测试）失败。");
        }
        finally
        {
            isRunning = false;
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  流程主体
    // ─────────────────────────────────────────────────────────────────────────

    private async Task ExecutePipeline()
    {
        // ── 第一步：拍摄 360 全景图 ──────────────────────────────────────────
        SetStep("第一步：拍摄 360 全景图…");

        if (screenShotCapture == null)
        {
            Debug.LogError("[ProcessManager] screenShotCapture 未赋值，请在 Inspector 中拖入。");
            return;
        }

        // My360ScreenShotCapture 使用回调完成通知，这里用 TCS 桥接为 await
        string panoramaPath = await CaptureScreenshotAsync();
        if (string.IsNullOrEmpty(panoramaPath))
        {
            Debug.LogError("[ProcessManager] 全景图拍摄失败，流程终止。");
            return;
        }
        Debug.Log($"[ProcessManager] 全景图已保存：{panoramaPath}");

        // ── 第二步：将 MRUK 房间转换为点云 OriginalRoom.ply ──────────────────
        SetStep("第二步：导出真实房间点云 OriginalRoom.ply…");

        if (meshToPointCloudExporter == null)
        {
            Debug.LogError("[ProcessManager] meshToPointCloudExporter 未赋值，请在 Inspector 中拖入。");
            return;
        }

        // 若外部指定了路径，先覆写导出器的设置
        if (!string.IsNullOrEmpty(originalRoomPlyPath))
        {
            meshToPointCloudExporter.exportPath = Path.GetDirectoryName(originalRoomPlyPath);
            meshToPointCloudExporter.fileName   = Path.GetFileName(originalRoomPlyPath);
        }
        else
        {
            // 默认：StreamingAssets/OriginalRoom.ply
            meshToPointCloudExporter.exportPath = Application.streamingAssetsPath;
            meshToPointCloudExporter.fileName   = "OriginalRoom.ply";
        }

        // 收集房间数据（BoxCollider / MeshCollider）并导出点云
        meshToPointCloudExporter.CollectRoomDataAndExport();

        // 等待最多 10 秒，轮询检测 PLY 文件是否已写入磁盘
        string realRoomPly = Path.Combine(meshToPointCloudExporter.exportPath,
                                          meshToPointCloudExporter.fileName);
        {
            float waited  = 0f;
            float timeout = 10f;
            float interval = 0.5f;
            while (!File.Exists(realRoomPly) && waited < timeout)
            {
                await Task.Delay(TimeSpan.FromSeconds(interval));
                waited += interval;
            }
        }

        if (!File.Exists(realRoomPly))
        {
            Debug.LogError($"[ProcessManager] OriginalRoom.ply 未生成，流程终止。路径：{realRoomPly}");
            return;
        }
        Debug.Log($"[ProcessManager] OriginalRoom.ply 已保存：{realRoomPly}");

        // ── 第三步：上传全景图，生成 PLY 和 GaussianAssets ──────────────────
        SetStep("第三步：上传全景图 → WorldLabs 生成 PLY…");

        string generatedPly = await GenerateVirtualRoomPlyAsync(panoramaPath);
        if (string.IsNullOrEmpty(generatedPly))
        {
            Debug.LogError("[ProcessManager] WorldLabs 生成 PLY 失败，流程终止。");
            return;
        }
        Debug.Log($"[ProcessManager] Generated.ply 已保存：{generatedPly}");

        // ── 第四、五步：复用独立方法 ─────────────────────────────────────────
        await ExecuteFromStep4(generatedPly, realRoomPly);
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  第四步 + 第五步（由 RunFromExistingPly 和 ExecutePipeline 共同调用）
    // ─────────────────────────────────────────────────────────────────────────

    private async Task ExecuteFromStep4(string generatedPly, string realRoomPly)
    {
        // ── 第四步：创建 GaussianSplatAsset 并挂载到 GaussianSplatRenderer ─────
        SetStep("第四步：创建 GaussianSplatAsset 并挂载到 GaussianSplatRenderer…");

        if (gaussianSplatRenderer == null)
        {
            Debug.LogError("[ProcessManager] gaussianSplatRenderer 未赋值，请在 Inspector 中拖入。");
            return;
        }

        string generatedPlyUnityPath = ToUnityRelativePath(generatedPly);
        GaussianSplatAsset splatAsset = GaussianSplatService.CreateAsset(
            generatedPlyUnityPath, gaussianAssetOutputFolder);

        if (splatAsset == null)
        {
            Debug.LogError("[ProcessManager] GaussianSplatService.CreateAsset 返回 null，流程终止。");
            return;
        }
        Debug.Log($"[ProcessManager] GaussianSplatAsset 已创建：{splatAsset.name}，Splat 数量：{splatAsset.splatCount}");

        gaussianSplatRenderer.m_Asset = splatAsset;
        Debug.Log($"[ProcessManager] GaussianSplatAsset 已挂载到 GaussianSplatRenderer：{gaussianSplatRenderer.name}");

        // 关闭挂载了 MRUKRoom 的 GameObject
        var mrukRoom = FindFirstObjectByType<Meta.XR.MRUtilityKit.MRUKRoom>();
        if (mrukRoom != null)
        {
            mrukRoom.gameObject.SetActive(false);
            Debug.Log($"[ProcessManager] MRUKRoom GameObject 已关闭：{mrukRoom.gameObject.name}");
        }
        else
        {
            Debug.LogWarning("[ProcessManager] 未找到 MRUKRoom，跳过关闭操作。");
        }

        // ── 第五步：计算变换矩阵并应用到 VirtualRoom ────────────────────────
        SetStep("第五步：计算对齐变换矩阵…");

        if (virtualRoomTransform == null)
        {
            Debug.LogError("[ProcessManager] virtualRoomTransform 未赋值，请在 Inspector 中拖入。");
            return;
        }

        TransformResult result;
        try
        {
            result = await PlyAligner.GetTransformMatrix(
                realRoomPlyPath:    realRoomPly,
                virtualRoomPlyPath: generatedPly);
        }
        catch (Exception e)
        {
            Debug.LogError($"[ProcessManager] PlyAligner.GetTransformMatrix 失败：{e.Message}");
            return;
        }

        Debug.Log($"[ProcessManager] 对齐结果：{result}");
        result.ApplyTo(virtualRoomTransform);

        SetStep("完成！虚拟房间已与真实房间对齐。");
        Debug.Log("[ProcessManager] 全部流程执行完毕。");
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  第一步辅助：将 My360ScreenShotCapture 的回调桥接为 Task<string>
    //  返回保存后的绝对路径；失败返回 null
    // ─────────────────────────────────────────────────────────────────────────

    private Task<string> CaptureScreenshotAsync()
    {
        _screenshotTcs = new TaskCompletionSource<string>();

        // 通过反射或事件拿到文件路径：
        // My360ScreenShotCapture 没有公开路径回调，
        // 这里在调用前先记录 StreamingAssets 中最新文件，调用后对比差异即可得到新文件。
        string folder       = Application.streamingAssetsPath;
        DateTime beforeTime = DateTime.Now;

        screenShotCapture.CaptureAndSave();

        // 轮询等待新文件出现（最多 30 秒）
        _ = WaitForNewFileAsync(folder, beforeTime, new[] { ".jpg", ".jpeg", ".png" }, 30f);

        return _screenshotTcs.Task;
    }

    private async Task WaitForNewFileAsync(string folder, DateTime afterTime, string[] extensions, float timeoutSeconds)
    {
        float elapsed = 0f;
        float interval = 0.5f;

        while (elapsed < timeoutSeconds)
        {
            await Task.Delay(TimeSpan.FromSeconds(interval));
            elapsed += interval;

            if (!Directory.Exists(folder)) continue;

            foreach (string ext in extensions)
            {
                foreach (string file in Directory.GetFiles(folder, "*" + ext))
                {
                    if (File.GetCreationTime(file) >= afterTime)
                    {
                        _screenshotTcs.TrySetResult(file);
                        return;
                    }
                }
            }
        }

        // 超时
        _screenshotTcs.TrySetResult(null);
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  第二步辅助：调用 WorldLabs 流程，返回 Generated.ply 的绝对路径
    // ─────────────────────────────────────────────────────────────────────────

    private async Task<string> GenerateVirtualRoomPlyAsync(string panoramaAbsPath)
    {
        // ── 步骤一：上传图片，启动 WorldLabs 世界生成任务 ──────────────────

        // disableRecaption=true 时 API 强制要求 text_prompt 非空，
        // 若 Inspector 中留空则使用保底提示词，与 WorldLabsFullPipelineTest.kTextPrompt 行为一致
        string resolvedTextPrompt = textPrompt;
        if (disableRecaption && string.IsNullOrEmpty(resolvedTextPrompt))
        {
            resolvedTextPrompt = kFallbackTextPrompt;
            Debug.LogWarning("[ProcessManager] textPrompt 为空但 disableRecaption=true，已自动使用保底提示词。");
        }
        Debug.Log($"[ProcessManager] textPrompt = \"{resolvedTextPrompt}\", isPano = {isPano}, disableRecaption = {disableRecaption}");

        string operationUrl;
        try
        {
            operationUrl = await WorldLabsClient.GenerateWorldFromImage(
                panoramaAbsPath, apiToken,
                displayName:      "VRSplatScene",
                textPrompt:       resolvedTextPrompt,
                isPano:           isPano,
                disableRecaption: disableRecaption);
            Debug.Log($"[ProcessManager] WorldLabs 任务已提交：{operationUrl}");
        }
        catch (Exception e)
        {
            Debug.LogError($"[ProcessManager] GenerateWorldFromImage 失败：{e.Message}");
            return null;
        }

        // ── 步骤二：轮询直到 SPZ 下载链接就绪 ────────────────────────────
        string spzUrl;
        try
        {
            spzUrl = await WorldLabsPoller.PollUntilReady(operationUrl, apiToken);
            Debug.Log($"[ProcessManager] SPZ 链接就绪：{spzUrl}");
        }
        catch (Exception e)
        {
            Debug.LogError($"[ProcessManager] PollUntilReady 失败：{e.Message}");
            return null;
        }

        // ── 步骤三：下载 SPZ 文件到本地 ──────────────────────────────────
        string spzUnityPath;
        try
        {
            spzUnityPath = await WorldLabsPoller.DownloadSpz(spzUrl, apiToken);
            Debug.Log($"[ProcessManager] SPZ 已下载：{spzUnityPath}");
        }
        catch (Exception e)
        {
            Debug.LogError($"[ProcessManager] DownloadSpz 失败：{e.Message}");
            return null;
        }

        // ── 步骤四：将 SPZ 转换为 PLY ────────────────────────────────────
        string absPly = ConvertSpzToPly(spzUnityPath);
        if (absPly == null)
        {
            Debug.LogError("[ProcessManager] SPZ → PLY 转换失败，流程终止。");
            return null;
        }

        Debug.Log($"[ProcessManager] PLY 转换完成：{absPly}");
        return absPly;
    }

    /// <summary>
    /// 将 Unity 相对路径的 SPZ 文件转换为 PLY，返回 PLY 的绝对路径；失败返回 null。
    /// 参照 WorldLabsFullPipelineTest.ConvertSpzToPly 的格式实现。
    /// </summary>
    private string ConvertSpzToPly(string spzUnityPath)
    {
        // 将 Unity 相对路径转换为绝对路径
        string projectRoot = Application.dataPath.Substring(
            0, Application.dataPath.Length - "Assets".Length);
        string absSpz = Path.GetFullPath(Path.Combine(projectRoot, spzUnityPath));

        // 确定 PLY 输出目录与文件名
        string plyDir  = string.IsNullOrEmpty(generatedPlyPath)
            ? Application.streamingAssetsPath
            : Path.GetDirectoryName(generatedPlyPath);
        string plyName = string.IsNullOrEmpty(generatedPlyPath)
            ? Path.ChangeExtension(Path.GetFileName(absSpz), ".ply")
            : Path.GetFileName(generatedPlyPath);

        if (!Directory.Exists(plyDir))
            Directory.CreateDirectory(plyDir);

        string absPly = Path.Combine(plyDir, plyName);

        Debug.Log($"[ProcessManager] 正在转换 SPZ → PLY：{Path.GetFileName(absSpz)}");

        if (!SpzConverter.ConvertToPly(absSpz, absPly))
        {
            Debug.LogError($"[ProcessManager] SpzConverter.ConvertToPly 失败：{absSpz}");
            return null;
        }

#if UNITY_EDITOR
        // 刷新 AssetDatabase，使 Unity 编辑器识别新生成的 PLY 文件
        UnityEditor.AssetDatabase.Refresh(UnityEditor.ImportAssetOptions.ForceUncompressedImport);
#endif

        return absPly;
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  工具方法
    // ─────────────────────────────────────────────────────────────────────────

    private void SetStep(string step)
    {
        currentStep = step;
        Debug.Log($"[ProcessManager] {step}");
    }

    /// <summary>
    /// 将绝对路径转换为 Unity 相对路径（以 "Assets/" 开头）。
    /// GaussianSplatService.CreateAsset 需要 Unity 相对路径。
    /// </summary>
    private static string ToUnityRelativePath(string absPath)
    {
        string projectRoot = Application.dataPath.Substring(
            0, Application.dataPath.Length - "Assets".Length);
        // 统一路径分隔符后截取
        string normalized = absPath.Replace('\\', '/');
        string root       = projectRoot.Replace('\\', '/');
        return normalized.StartsWith(root)
            ? normalized.Substring(root.Length)
            : absPath;
    }
}
