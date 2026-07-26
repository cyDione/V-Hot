using VHot.Editor.Pipeline;
using UnityEditor;
using UnityEngine;

namespace VHot.Editor.GUI
{
    /// <summary>
    /// 为六个 Pipeline 领域扩展命令提供中文手动入口，不重复实现官方状态、Console、UPM 或测试面板。
    /// </summary>
    public sealed class VHotPipelineExtensionsWindow : EditorWindow
    {
        private Vector2 scroll;
        private string lastMessage = "就绪。通用 Unity 操作请使用 Unity CLI/Pipeline。";

        [MenuItem("Tools/V-Hot/领域扩展工具")]
        public static void Open()
        {
            GetWindow<VHotPipelineExtensionsWindow>("V-Hot");
        }

        private void OnGUI()
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.HelpBox(
                "这里只保留 VContainer、HybridCLR 和 YooAsset 领域能力。Editor 状态、Console、Package、场景和测试由官方 Pipeline 提供。",
                MessageType.Info);

            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("框架环境", EditorStyles.boldLabel);
            EditorGUILayout.BeginHorizontal();
            DrawButton("配置环境策略", () => VHotPipelineCommands.ConfigureEnvironment(false, false));
            DrawButton("初始化 HybridCLR", () => VHotPipelineCommands.ConfigureEnvironment(false, true));
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("VContainer 架构", EditorStyles.boldLabel);
            EditorGUILayout.BeginHorizontal();
            DrawButton("生成新架构", () => VHotPipelineCommands.SetupArchitecture());
            DrawButton("校验架构", () => VHotPipelineCommands.ValidateArchitecture());
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("热更新交付", EditorStyles.boldLabel);
            EditorGUILayout.BeginHorizontal();
            DrawButton("开始 HybridCLR 构建", () => VHotPipelineCommands.BuildHybridClr());
            DrawButton("开始 YooAsset 构建", () => VHotPipelineCommands.BuildYooAsset());
            DrawButton("查看任务状态", () => VHotPipelineCommands.JobStatus());
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("最近结果", EditorStyles.boldLabel);
            EditorGUILayout.TextArea(lastMessage, GUILayout.MinHeight(120));
            EditorGUILayout.EndScrollView();
        }

        private void DrawButton(string label, System.Func<VHotCommandResult> action)
        {
            if (!GUILayout.Button(label))
            {
                return;
            }

            VHotCommandResult result = action();
            lastMessage = (result.success ? "成功" : "失败")
                + "\n"
                + result.message
                + "\n"
                + (result.data?.ToString() ?? "{}");
            Repaint();
        }
    }
}
