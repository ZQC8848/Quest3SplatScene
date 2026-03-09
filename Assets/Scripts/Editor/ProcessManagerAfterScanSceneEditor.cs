// Editor-only — 仅在 Unity 编辑器中编译，打包时不包含
// 参照 WorldLabsFullPipelineTest 的 [MenuItem] 格式

using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 为 ProcessManagerAfterScanScene 提供编辑器菜单入口。
/// 菜单位置：Tools / ProcessManager / Test Step5: Align Only
/// 点击后自动在场景中找到 ProcessManagerAfterScanScene 实例并调用 TestStep5AlignOnly()。
/// </summary>
[CustomEditor(typeof(ProcessManagerAfterScanScene))]
public class ProcessManagerAfterScanSceneEditor : Editor
{
    // ── Inspector 按钮（选中组件时显示在 Inspector 面板底部）─────────────────
    public override void OnInspectorGUI()
    {
        // 绘制默认 Inspector 字段
        DrawDefaultInspector();

        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("── 测试入口 ──", EditorStyles.boldLabel);

        var manager = (ProcessManagerAfterScanScene)target;

        // 运行中时禁用按钮，防止重复触发
        GUI.enabled = !manager.isRunning;

        if (GUILayout.Button("▶ 仅执行第五步：计算对齐变换矩阵 (TestStep5AlignOnly)", GUILayout.Height(30)))
        {
            manager.TestStep5AlignOnly();
        }

        if (GUILayout.Button("▶ 从已有 PLY 执行第四 + 五步 (RunFromExistingPly)", GUILayout.Height(30)))
        {
            manager.RunFromExistingPly();
        }

        GUI.enabled = true;

        // 若正在运行，显示当前步骤
        if (manager.isRunning)
        {
            EditorGUILayout.HelpBox($"正在运行：{manager.currentStep}", MessageType.Info);
        }
    }
}

/// <summary>
/// 全局菜单入口（无需选中对象，直接从 Tools 菜单触发）。
/// 参照 WorldLabsFullPipelineTest 的 [MenuItem] 静态方法格式。
/// </summary>
public static class ProcessManagerMenuItems
{
    [MenuItem("Tools/ProcessManager/Test Step5: Align Only （需场景中有 ProcessManagerAfterScanScene）")]
    public static void MenuTestStep5()
    {
        var manager = Object.FindFirstObjectByType<ProcessManagerAfterScanScene>();
        if (manager == null)
        {
            Debug.LogError("[ProcessManager Menu] 场景中未找到 ProcessManagerAfterScanScene，请先添加并配置该组件。");
            return;
        }

        // 校验路径，给出友好提示
        if (string.IsNullOrEmpty(manager.generatedPlyPath) || !File.Exists(manager.generatedPlyPath))
        {
            Debug.LogError($"[ProcessManager Menu] generatedPlyPath 无效：\"{manager.generatedPlyPath}\"，请在 Inspector 中填写正确路径。");
            return;
        }
        if (string.IsNullOrEmpty(manager.originalRoomPlyPath) || !File.Exists(manager.originalRoomPlyPath))
        {
            Debug.LogError($"[ProcessManager Menu] originalRoomPlyPath 无效：\"{manager.originalRoomPlyPath}\"，请在 Inspector 中填写正确路径。");
            return;
        }

        manager.TestStep5AlignOnly();
    }

    [MenuItem("Tools/ProcessManager/Run From Existing PLY（第四+五步）")]
    public static void MenuRunFromExistingPly()
    {
        var manager = Object.FindFirstObjectByType<ProcessManagerAfterScanScene>();
        if (manager == null)
        {
            Debug.LogError("[ProcessManager Menu] 场景中未找到 ProcessManagerAfterScanScene，请先添加并配置该组件。");
            return;
        }
        manager.RunFromExistingPly();
    }
}

