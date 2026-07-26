using System;
using System.Linq;
using VHot.Editor.Core;
using VHot.Editor.HybridCLR;
using VHot.Editor.Installer;
using VHot.Editor.VContainer;
using VHot.Editor.YooAsset;
using Newtonsoft.Json.Linq;
using Unity.Pipeline.Commands;
using UnityEditor;

namespace VHot.Editor.Pipeline
{
    /// <summary>
    /// 为官方 Unity Pipeline 提供六个高内聚领域命令，避免重复暴露通用 Editor、Console、UPM 和测试能力。
    /// </summary>
    public static class VHotPipelineCommands
    {
        [CliCommand("vhot_configure_environment", "Configure the framework policy and optionally queue HybridCLR local installer initialization.", MainThreadRequired = true)]
        public static VHotCommandResult ConfigureEnvironment(
            [CliArg("ensure_vcontainer_openupm", "Ensure the VContainer OpenUPM scoped registry when VContainer is not already installed.")] bool ensureVContainerOpenUpm = false,
            [CliArg("run_hybridclr_installer", "Queue HybridCLR Installer initialization after packages are resolved.")] bool runHybridClrInstaller = false)
        {
            BridgeResponse policy = FrameworkEnvironmentTool.ConfigurePolicy(ensureVContainerOpenUpm);
            if (!policy.success)
            {
                return VHotCommandResult.From(policy);
            }

            BridgeResponse status = FrameworkEnvironmentTool.GetStatus();
            if (!runHybridClrInstaller)
            {
                return VHotCommandResult.From(Combine(
                    "Framework environment policy configured.",
                    policy,
                    status));
            }

            BridgeResponse queued = VHotJobStore.Start(
                "hybridclr_installer",
                FrameworkEnvironmentTool.InstallHybridClrEnvironment);
            return VHotCommandResult.From(Combine(
                queued.success ? "Framework policy configured and HybridCLR Installer queued." : queued.message,
                policy,
                status,
                queued));
        }

        [CliCommand("vhot_setup_architecture", "Generate and configure AOT/Hotfix asmdefs and VContainer/UniTask architecture templates.", MainThreadRequired = true)]
        public static VHotCommandResult SetupArchitecture(
            [CliArg("root_folder", "Architecture root under Assets.")] string rootFolder = "Assets/Game",
            [CliArg("hotfix_assembly_name", "Hotfix assembly name.")] string hotfixAssemblyName = "Game.Hotfix",
            [CliArg("aot_assembly_name", "AOT assembly name.")] string aotAssemblyName = "Game.AOT",
            [CliArg("enable_unitask_integration", "Add VContainer UniTask integration version define.")] bool enableUniTaskIntegration = true,
            [CliArg("include_component_injection", "Generate a component injection example.")] bool includeComponentInjection = true,
            [CliArg("include_lifetime_examples", "Generate Singleton, Scoped and Transient examples.")] bool includeLifetimeExamples = true,
            [CliArg("confirm_overwrite", "Required to overwrite architecture files that already exist.")] bool confirmOverwrite = false)
        {
            BridgeResponse generated = VContainerScopeGenerator.Generate(
                rootFolder,
                hotfixAssemblyName,
                aotAssemblyName,
                enableUniTaskIntegration,
                includeComponentInjection,
                includeLifetimeExamples,
                confirmOverwrite);
            if (!generated.success)
            {
                return VHotCommandResult.From(generated);
            }

            BridgeResponse configured = VContainerProjectConfigurator.ConfigureProject(
                rootFolder,
                aotAssemblyName,
                hotfixAssemblyName,
                enableUniTaskIntegration,
                includeComponentInjection,
                false);
            return VHotCommandResult.From(Combine(
                configured.success ? "Architecture generated and configured." : configured.message,
                generated,
                configured));
        }

        [CliCommand("vhot_validate_architecture", "Validate VContainer lifetimes, AOT/Hotfix boundaries, UniTask integration and forbidden Editor APIs.", MainThreadRequired = true)]
        public static VHotCommandResult ValidateArchitecture(
            [CliArg("root_folder", "Architecture root under Assets.")] string rootFolder = "Assets/Game",
            [CliArg("aot_assembly_name", "AOT assembly name.")] string aotAssemblyName = "Game.AOT",
            [CliArg("hotfix_assembly_name", "Hotfix assembly name.")] string hotfixAssemblyName = "Game.Hotfix",
            [CliArg("fail_on_warnings", "Treat validation warnings as failures.")] bool failOnWarnings = true)
        {
            return VHotCommandResult.From(VContainerProjectConfigurator.ValidateArchitecture(
                rootFolder,
                aotAssemblyName,
                hotfixAssemblyName,
                failOnWarnings));
        }

        [CliCommand("vhot_build_hybridclr", "Queue HybridCLR configuration, Generate/All, compilation, .bytes distribution and missing-metadata validation.", MainThreadRequired = true)]
        public static VHotCommandResult BuildHybridClr(
            [CliArg("hot_update_assemblies", "Comma-separated hot-update assembly names.")] string hotUpdateAssemblies = "Game.Hotfix",
            [CliArg("patch_aot_assemblies", "Comma-separated supplemental metadata AOT assemblies.")] string patchAotAssemblies = "mscorlib,System,System.Core,UnityEngine.CoreModule",
            [CliArg("preserve_hot_update_assemblies", "Comma-separated preserved hot-update assemblies.")] string preserveHotUpdateAssemblies = "",
            [CliArg("external_hot_update_dirs", "Semicolon-separated external hot-update DLL directories.")] string externalHotUpdateDirs = "",
            [CliArg("output_root", "YooAsset hot-update output root.")] string outputRoot = "Assets/YooAssetBytes/HotUpdateDlls",
            [CliArg("ensure_player_settings", "Set PlayerSettings required by HybridCLR.")] bool ensurePlayerSettings = true,
            [CliArg("use_global_il2cpp", "Use the globally installed IL2CPP toolchain.")] bool useGlobalIl2Cpp = false,
            [CliArg("fail_on_missing_metadata", "Fail the job when missing AOT metadata is detected.")] bool failOnMissingMetadata = true)
        {
            return VHotCommandResult.From(VHotJobStore.Start("hybridclr_build", () =>
            {
                BridgeResponse configured = HybridCLRCompileTool.ConfigureProject(
                    SplitList(hotUpdateAssemblies, ','),
                    SplitList(patchAotAssemblies, ','),
                    SplitList(preserveHotUpdateAssemblies, ','),
                    SplitList(externalHotUpdateDirs, ';'),
                    ensurePlayerSettings,
                    useGlobalIl2Cpp);
                if (!configured.success)
                {
                    return Combine(configured.message, configured);
                }

                BridgeResponse compiled = HybridCLRCompileTool.CompileActiveBuildTargetAndCopyBytes(
                    outputRoot,
                    true,
                    SplitList(hotUpdateAssemblies, ','),
                    SplitList(patchAotAssemblies, ','),
                    SplitList(preserveHotUpdateAssemblies, ','),
                    SplitList(externalHotUpdateDirs, ';'),
                    false,
                    ensurePlayerSettings,
                    useGlobalIl2Cpp,
                    true,
                    false);
                if (!compiled.success)
                {
                    return Combine(compiled.message, configured, compiled);
                }

                BridgeResponse validated = HybridCLRCompileTool.ValidateHotfixAgainstAotMetadata(
                    string.Empty,
                    string.Empty,
                    failOnMissingMetadata);
                return Combine(
                    validated.success ? "HybridCLR build and validation completed." : validated.message,
                    configured,
                    compiled,
                    validated);
            }));
        }

        [CliCommand("vhot_build_yooasset", "Queue Collector configuration, validation and an incremental YooAsset SBP patch build.", MainThreadRequired = true)]
        public static VHotCommandResult BuildYooAsset(
            [CliArg("package_name", "YooAsset package name.")] string packageName = "DefaultPackage",
            [CliArg("package_version", "Patch version; UTC timestamp is used when empty.")] string packageVersion = "",
            [CliArg("build_mode", "YooAsset build mode.")] string buildMode = "IncrementalBuild",
            [CliArg("build_output_root", "Optional build output root.")] string buildOutputRoot = "",
            [CliArg("streaming_assets_root", "Optional StreamingAssets deployment root.")] string streamingAssetsRoot = "",
            [CliArg("file_name_style", "YooAsset file naming style.")] string fileNameStyle = "HashName",
            [CliArg("clear_build_cache", "Clear build cache files before building.")] bool clearBuildCache = false,
            [CliArg("require_manifest_hash", "Fail when no manifest hash is produced.")] bool requireManifestHash = true)
        {
            return VHotCommandResult.From(VHotJobStore.Start(
                "yooasset_build",
                () => YooAssetBuildTool.BuildPatch(
                    packageName,
                    packageVersion,
                    buildMode,
                    buildOutputRoot,
                    streamingAssetsRoot,
                    "ScriptableBuildPipeline",
                    fileNameStyle,
                    true,
                    clearBuildCache,
                    true,
                    true,
                    requireManifestHash)));
        }

        [CliCommand("vhot_job_status", "Get the active or latest V-Hot long-running job status and evidence.", MainThreadRequired = true)]
        public static VHotCommandResult JobStatus(
            [CliArg("job_name", "Optional expected job name: hybridclr_installer, hybridclr_build or yooasset_build.")] string jobName = "")
        {
            VHotJobStore.ExecuteQueuedOnMainThread();
            return VHotCommandResult.From(VHotJobStore.GetStatus(jobName));
        }

        private static string[] SplitList(string value, char separator)
        {
            return string.IsNullOrWhiteSpace(value)
                ? Array.Empty<string>()
                : value.Split(new[] { separator }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(item => item.Trim())
                    .Where(item => item.Length > 0)
                    .ToArray();
        }

        private static BridgeResponse Combine(string message, params BridgeResponse[] stages)
        {
            var items = new JArray();
            bool success = true;
            foreach (BridgeResponse stage in stages.Where(item => item != null))
            {
                success &= stage.success;
                JToken data;
                try
                {
                    data = string.IsNullOrWhiteSpace(stage.dataJson)
                        ? new JObject()
                        : JToken.Parse(stage.dataJson);
                }
                catch
                {
                    data = new JObject { ["rawData"] = stage.dataJson ?? string.Empty };
                }

                items.Add(new JObject
                {
                    ["success"] = stage.success,
                    ["message"] = stage.message ?? string.Empty,
                    ["data"] = data
                });
            }

            string json = new JObject { ["stages"] = items }.ToString();
            return success ? BridgeResponse.Ok(message, json) : BridgeResponse.Fail(message, json);
        }
    }

    /// <summary>
    /// Pipeline 命令统一返回结构，确保 data 是 JSON 对象而不是转义后的字符串。
    /// </summary>
    public sealed class VHotCommandResult
    {
        public bool success;
        public string message;
        public JToken data;

        public static VHotCommandResult From(BridgeResponse response)
        {
            BridgeResponse source = response ?? BridgeResponse.Fail("No result was produced.");
            JToken parsed;
            try
            {
                parsed = string.IsNullOrWhiteSpace(source.dataJson)
                    ? new JObject()
                    : JToken.Parse(source.dataJson);
            }
            catch (Exception ex)
            {
                parsed = new JObject
                {
                    ["rawData"] = source.dataJson ?? string.Empty,
                    ["parseError"] = ex.Message
                };
            }

            return new VHotCommandResult
            {
                success = source.success,
                message = source.message ?? string.Empty,
                data = parsed
            };
        }
    }

    /// <summary>
    /// 将长时间领域任务转换为立即返回的 start/job-status 状态机，避开 Pipeline 主线程等待上限。
    /// </summary>
    internal static class VHotJobStore
    {
        private static readonly object SyncRoot = new object();
        private static Func<BridgeResponse> pendingOperation;
        private static string jobName = string.Empty;
        private static string state = "idle";
        private static BridgeResponse result;

        public static BridgeResponse Start(string name, Func<BridgeResponse> operation)
        {
            lock (SyncRoot)
            {
                if (state == "queued" || state == "running")
                {
                    return BridgeResponse.Fail(
                        "Another V-Hot job is already active.",
                        "{\"jobName\":" + BridgeJson.String(jobName) + ",\"state\":" + BridgeJson.String(state) + "}");
                }

                jobName = name;
                state = "queued";
                result = null;
                pendingOperation = operation;
                EditorApplication.delayCall += ExecutePending;
                return BridgeResponse.Ok(
                    "V-Hot job queued.",
                    "{\"jobName\":" + BridgeJson.String(name) + ",\"state\":\"queued\"}");
            }
        }

        public static BridgeResponse GetStatus(string expectedName)
        {
            lock (SyncRoot)
            {
                string data = "{"
                    + BridgeJson.Property("jobName", BridgeJson.String(jobName))
                    + "," + BridgeJson.Property("state", BridgeJson.String(state));
                if (result != null)
                {
                    data += "," + BridgeJson.Property("result", "{"
                        + BridgeJson.Property("success", result.success ? "true" : "false")
                        + "," + BridgeJson.Property("message", BridgeJson.String(result.message))
                        + "," + BridgeJson.Property("data", string.IsNullOrWhiteSpace(result.dataJson) ? "{}" : result.dataJson)
                        + "}");
                }
                data += "}";

                if (!string.IsNullOrWhiteSpace(expectedName)
                    && !string.IsNullOrEmpty(jobName)
                    && !string.Equals(jobName, expectedName, StringComparison.Ordinal))
                {
                    return BridgeResponse.Fail("The latest result belongs to another job.", data);
                }

                return state == "failed"
                    ? BridgeResponse.Fail("V-Hot job failed.", data)
                    : BridgeResponse.Ok("V-Hot job status collected.", data);
            }
        }

        public static void ExecuteQueuedOnMainThread()
        {
            Func<BridgeResponse> operation;
            lock (SyncRoot)
            {
                if (state != "queued" || pendingOperation == null)
                {
                    return;
                }

                EditorApplication.delayCall -= ExecutePending;
                operation = pendingOperation;
                pendingOperation = null;
                state = "running";
            }

            ExecuteOperation(operation);
        }

        private static void ExecutePending()
        {
            Func<BridgeResponse> operation;
            lock (SyncRoot)
            {
                EditorApplication.delayCall -= ExecutePending;
                operation = pendingOperation;
                pendingOperation = null;
                state = "running";
            }

            ExecuteOperation(operation);
        }

        private static void ExecuteOperation(Func<BridgeResponse> operation)
        {
            BridgeResponse completed;
            try
            {
                completed = operation?.Invoke() ?? BridgeResponse.Fail("V-Hot job delegate was lost.");
            }
            catch (Exception ex)
            {
                completed = BridgeResponse.Fail("V-Hot job threw an exception: " + ex.Message);
            }

            lock (SyncRoot)
            {
                result = completed;
                state = completed.success ? "completed" : "failed";
            }
        }
    }
}
