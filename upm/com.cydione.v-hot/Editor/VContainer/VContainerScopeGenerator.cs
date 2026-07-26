using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using VHot.Editor.Core;
using UnityEditor;

namespace VHot.Editor.VContainer
{
    /// <summary>
    /// 生成基于 UniTask 和 VContainer Plain C# 注入的 AOT/Hotfix 分层代码模板。
    /// </summary>
    public static class VContainerScopeGenerator
    {
        public static BridgeResponse Generate(
            string rootFolder,
            string hotfixAssemblyName,
            string aotAssemblyName,
            bool enableVContainerUniTaskIntegration = true,
            bool includeVContainerComponentInjectionExample = true,
            bool includeVContainerLifetimeExamples = true,
            bool confirmOverwrite = false)
        {
            try
            {
                string root = NormalizeAssetPath(string.IsNullOrWhiteSpace(rootFolder) ? "Assets/Game" : rootFolder);
                string aotAssembly = string.IsNullOrWhiteSpace(aotAssemblyName) ? "Game.AOT" : aotAssemblyName;
                string hotfixAssembly = string.IsNullOrWhiteSpace(hotfixAssemblyName) ? "Game.Hotfix" : hotfixAssemblyName;

                string aotRoot = Path.Combine(root, "AOT").Replace('\\', '/');
                string hotfixRoot = Path.Combine(root, "Hotfix").Replace('\\', '/');
                string sharedRoot = Path.Combine(root, "Shared").Replace('\\', '/');

                var targetFiles = new List<string>
                {
                    Path.Combine(sharedRoot, "Game.Shared.asmdef"),
                    Path.Combine(aotRoot, aotAssembly + ".asmdef"),
                    Path.Combine(hotfixRoot, hotfixAssembly + ".asmdef"),
                    Path.Combine(sharedRoot, "IGameBootstrapper.cs"),
                    Path.Combine(aotRoot, "AOTGlobalScope.cs"),
                    Path.Combine(aotRoot, "AOTStartupEntryPoint.cs"),
                    Path.Combine(aotRoot, "HotUpdateAssemblyLoader.cs"),
                    Path.Combine(aotRoot, "YooAssetRuntimeBootstrap.cs"),
                    Path.Combine(aotRoot, "VContainerInstallerContract.cs"),
                    Path.Combine(hotfixRoot, "HotfixScope.cs"),
                    Path.Combine(hotfixRoot, "HotfixBootstrapper.cs")
                };
                if (includeVContainerComponentInjectionExample)
                {
                    targetFiles.Add(Path.Combine(aotRoot, "VContainerBootstrapView.cs"));
                }
                if (includeVContainerLifetimeExamples)
                {
                    targetFiles.Add(Path.Combine(hotfixRoot, "HotfixExampleServices.cs"));
                }

                string[] existingFiles = targetFiles
                    .Select(path => path.Replace('\\', '/'))
                    .Where(File.Exists)
                    .ToArray();
                if (existingFiles.Length > 0 && !confirmOverwrite)
                {
                    return BridgeResponse.Fail(
                        "Architecture files already exist. Review them and retry with confirm_overwrite=true.",
                        "{\"existingFiles\":[" + string.Join(",", existingFiles.Select(BridgeJson.String)) + "]}");
                }

                Directory.CreateDirectory(aotRoot);
                Directory.CreateDirectory(hotfixRoot);
                Directory.CreateDirectory(sharedRoot);

                WriteText(Path.Combine(sharedRoot, "Game.Shared.asmdef"), SharedAsmdef());
                WriteText(Path.Combine(aotRoot, aotAssembly + ".asmdef"), AotAsmdef(aotAssembly, enableVContainerUniTaskIntegration));
                WriteText(Path.Combine(hotfixRoot, hotfixAssembly + ".asmdef"), HotfixAsmdef(hotfixAssembly, aotAssembly, enableVContainerUniTaskIntegration));
                WriteText(Path.Combine(sharedRoot, "IGameBootstrapper.cs"), SharedBootstrapper());
                WriteText(Path.Combine(aotRoot, "AOTGlobalScope.cs"), AotGlobalScope(includeVContainerComponentInjectionExample));
                WriteText(Path.Combine(aotRoot, "AOTStartupEntryPoint.cs"), AotStartupEntryPoint());
                WriteText(Path.Combine(aotRoot, "HotUpdateAssemblyLoader.cs"), HotUpdateAssemblyLoader());
                WriteText(Path.Combine(aotRoot, "YooAssetRuntimeBootstrap.cs"), YooAssetRuntimeBootstrap());
                WriteText(Path.Combine(aotRoot, "VContainerInstallerContract.cs"), VContainerInstallerContract());
                if (includeVContainerComponentInjectionExample)
                {
                    WriteText(Path.Combine(aotRoot, "VContainerBootstrapView.cs"), VContainerBootstrapView());
                }

                WriteText(Path.Combine(hotfixRoot, "HotfixScope.cs"), HotfixScope(includeVContainerLifetimeExamples));
                if (includeVContainerLifetimeExamples)
                {
                    WriteText(Path.Combine(hotfixRoot, "HotfixExampleServices.cs"), HotfixExampleServices());
                }

                WriteText(Path.Combine(hotfixRoot, "HotfixBootstrapper.cs"), HotfixBootstrapper());

                AssetDatabase.Refresh();

                string data = "{"
                    + BridgeJson.Property("rootFolder", BridgeJson.String(root))
                    + "," + BridgeJson.Property("aotAssemblyName", BridgeJson.String(aotAssembly))
                    + "," + BridgeJson.Property("hotfixAssemblyName", BridgeJson.String(hotfixAssembly))
                    + "," + BridgeJson.Property("enableVContainerUniTaskIntegration", enableVContainerUniTaskIntegration ? "true" : "false")
                    + "," + BridgeJson.Property("includeVContainerComponentInjectionExample", includeVContainerComponentInjectionExample ? "true" : "false")
                    + "," + BridgeJson.Property("includeVContainerLifetimeExamples", includeVContainerLifetimeExamples ? "true" : "false")
                    + "," + BridgeJson.Property("overwrittenFileCount", existingFiles.Length.ToString())
                    + "}";

                return BridgeResponse.Ok("VContainer architecture scaffold generated.", data);
            }
            catch (Exception ex)
            {
                return BridgeResponse.Fail("Architecture generation failed: " + ex.Message);
            }
        }

        private static string NormalizeAssetPath(string path)
        {
            return path.Replace('\\', '/').TrimEnd('/');
        }

        private static void WriteText(string path, string content)
        {
            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(path, content);
        }

        private static string SharedAsmdef()
        {
            return "{\n"
                + "  \"name\": \"Game.Shared\",\n"
                + "  \"rootNamespace\": \"Game.Shared\",\n"
                + "  \"references\": [\n"
                + "    \"UniTask\"\n"
                + "  ],\n"
                + "  \"includePlatforms\": [],\n"
                + "  \"excludePlatforms\": [],\n"
                + "  \"allowUnsafeCode\": false,\n"
                + "  \"overrideReferences\": false,\n"
                + "  \"precompiledReferences\": [],\n"
                + "  \"autoReferenced\": true,\n"
                + "  \"defineConstraints\": [],\n"
                + "  \"versionDefines\": [],\n"
                + "  \"noEngineReferences\": false\n"
                + "}\n";
        }

        private static string AotAsmdef(string assemblyName, bool enableVContainerUniTaskIntegration)
        {
            return "{\n"
                + "  \"name\": \"" + assemblyName + "\",\n"
                + "  \"rootNamespace\": \"Game.AOT\",\n"
                + "  \"references\": [\n"
                + "    \"Game.Shared\",\n"
                + "    \"VContainer\",\n"
                + "    \"VContainer.Unity\",\n"
                + "    \"HybridCLR.Runtime\",\n"
                + "    \"YooAsset\",\n"
                + "    \"UniTask\"\n"
                + "  ],\n"
                + "  \"includePlatforms\": [],\n"
                + "  \"excludePlatforms\": [],\n"
                + "  \"allowUnsafeCode\": false,\n"
                + "  \"overrideReferences\": false,\n"
                + "  \"precompiledReferences\": [],\n"
                + "  \"autoReferenced\": true,\n"
                + "  \"defineConstraints\": [],\n"
                + "  \"versionDefines\": " + VersionDefines(enableVContainerUniTaskIntegration) + ",\n"
                + "  \"noEngineReferences\": false\n"
                + "}\n";
        }

        private static string HotfixAsmdef(string assemblyName, string aotAssemblyName, bool enableVContainerUniTaskIntegration)
        {
            return "{\n"
                + "  \"name\": \"" + assemblyName + "\",\n"
                + "  \"rootNamespace\": \"Game.Hotfix\",\n"
                + "  \"references\": [\n"
                + "    \"Game.Shared\",\n"
                + "    \"" + aotAssemblyName + "\",\n"
                + "    \"VContainer\",\n"
                + "    \"VContainer.Unity\",\n"
                + "    \"UniTask\"\n"
                + "  ],\n"
                + "  \"includePlatforms\": [],\n"
                + "  \"excludePlatforms\": [],\n"
                + "  \"allowUnsafeCode\": false,\n"
                + "  \"overrideReferences\": false,\n"
                + "  \"precompiledReferences\": [],\n"
                + "  \"autoReferenced\": true,\n"
                + "  \"defineConstraints\": [],\n"
                + "  \"versionDefines\": " + VersionDefines(enableVContainerUniTaskIntegration) + ",\n"
                + "  \"noEngineReferences\": false\n"
                + "}\n";
        }

        private static string VersionDefines(bool enableVContainerUniTaskIntegration)
        {
            if (!enableVContainerUniTaskIntegration)
            {
                return "[]";
            }

            return "[\n"
                + "    {\n"
                + "      \"name\": \"jp.hadashikick.vcontainer\",\n"
                + "      \"expression\": \"1.15.0\",\n"
                + "      \"define\": \"VCONTAINER_UNITASK_INTEGRATION\"\n"
                + "    }\n"
                + "  ]";
        }

        private static string SharedBootstrapper()
        {
            return "using System.Threading;\n"
                + "using Cysharp.Threading.Tasks;\n\n"
                + "namespace Game.Shared\n"
                + "{\n"
                + "    /// <summary>\n"
                + "    /// 定义游戏启动器的异步生命周期接口，由 AOT 层和 Hotfix 层通过 VContainer 解耦调用。\n"
                + "    /// </summary>\n"
                + "    public interface IGameBootstrapper\n"
                + "    {\n"
                + "        UniTask InitializeAsync(CancellationToken cancellationToken);\n"
                + "        UniTask ShutdownAsync(CancellationToken cancellationToken);\n"
                + "    }\n"
                + "}\n";
        }

        private static string AotGlobalScope(bool includeComponentInjectionExample)
        {
            return "using Game.Shared;\n"
                + "using UnityEngine;\n"
                + "using VContainer;\n"
                + "using VContainer.Unity;\n\n"
                + "namespace Game.AOT\n"
                + "{\n"
                + "    /// <summary>\n"
                + "    /// AOT 全局作用域，负责注册常驻服务并按需创建独立的 Hotfix 子作用域。\n"
                + "    /// </summary>\n"
                + "    public sealed class AOTGlobalScope : LifetimeScope\n"
                + "    {\n"
                + "        [SerializeField] private LifetimeScope hotfixScopePrefab;\n\n"
                + (includeComponentInjectionExample ? "        [SerializeField] private VContainerBootstrapView bootstrapView;\n\n" : string.Empty)
                + "        protected override void Configure(IContainerBuilder builder)\n"
                + "        {\n"
                + (includeComponentInjectionExample ? "            if (bootstrapView != null)\n            {\n                builder.RegisterComponent(bootstrapView);\n            }\n" : string.Empty)
                + "            builder.RegisterEntryPoint<AOTStartupEntryPoint>();\n"
                + "        }\n\n"
                + "        public LifetimeScope CreateHotfixScope()\n"
                + "        {\n"
                + "            return hotfixScopePrefab == null ? null : CreateChildFromPrefab(hotfixScopePrefab);\n"
                + "        }\n"
                + "    }\n"
                + "}\n";
        }

        private static string HotfixScope(bool includeLifetimeExamples)
        {
            return "using UnityEngine;\n"
                + "using VContainer;\n"
                + "using VContainer.Unity;\n\n"
                + "namespace Game.Hotfix\n"
                + "{\n"
                + "    /// <summary>\n"
                + "    /// Hotfix 热更作用域，负责注册热更层服务和入口点，避免与 AOT 全局容器强耦合。\n"
                + "    /// </summary>\n"
                + "    public sealed class HotfixScope : LifetimeScope\n"
                + "    {\n"
                + "        protected override void Configure(IContainerBuilder builder)\n"
                + "        {\n"
                + "            builder.Register<HotfixBootstrapper>(Lifetime.Singleton).AsImplementedInterfaces();\n"
                + (includeLifetimeExamples ? "            builder.Register<IHotfixSessionService, HotfixSessionService>(Lifetime.Scoped);\n" : string.Empty)
                + (includeLifetimeExamples ? "            builder.Register<IHotfixCommandFactory, HotfixCommandFactory>(Lifetime.Transient);\n" : string.Empty)
                + "            builder.RegisterEntryPoint<HotfixStartupEntryPoint>();\n"
                + "        }\n"
                + "    }\n"
                + "}\n";
        }

        private static string VContainerInstallerContract()
        {
            return "using VContainer;\n\n"
                + "namespace Game.AOT\n"
                + "{\n"
                + "    /// <summary>\n"
                + "    /// VContainer 安装契约，用于约束 AOT 与 Hotfix 层按官方生命周期注册服务。\n"
                + "    /// </summary>\n"
                + "    public interface IVContainerInstallerContract\n"
                + "    {\n"
                + "        void Install(IContainerBuilder builder);\n"
                + "    }\n\n"
                + "    /// <summary>\n"
                + "    /// 生命周期注册示例：Singleton 放跨场景服务，Scoped 放热更会话，Transient 放短生命周期命令。\n"
                + "    /// </summary>\n"
                + "    public static class VContainerLifetimeContract\n"
                + "    {\n"
                + "        public static readonly Lifetime GlobalServiceLifetime = Lifetime.Singleton;\n"
                + "        public static readonly Lifetime HotfixSessionLifetime = Lifetime.Scoped;\n"
                + "        public static readonly Lifetime CommandLifetime = Lifetime.Transient;\n"
                + "    }\n"
                + "}\n";
        }

        private static string VContainerBootstrapView()
        {
            return "using UnityEngine;\n"
                + "using VContainer;\n\n"
                + "namespace Game.AOT\n"
                + "{\n"
                + "    /// <summary>\n"
                + "    /// VContainer 官方 GameObject 注入示例，通过 RegisterComponent 注册后由容器注入依赖。\n"
                + "    /// </summary>\n"
                + "    public sealed class VContainerBootstrapView : MonoBehaviour\n"
                + "    {\n"
                + "        [SerializeField] private string message;\n\n"
                + "        [Inject]\n"
                + "        public void Construct(AOTGlobalScope scope)\n"
                + "        {\n"
                + "            SetMessage(scope == null ? \"AOT scope missing\" : \"AOT scope injected\");\n"
                + "        }\n\n"
                + "        public void SetMessage(string value)\n"
                + "        {\n"
                + "            message = value;\n"
                + "        }\n"
                + "    }\n"
                + "}\n";
        }

        private static string HotfixExampleServices()
        {
            return "namespace Game.Hotfix\n"
                + "{\n"
                + "    /// <summary>\n"
                + "    /// 热更会话服务接口，按 Scoped 生命周期在 HotfixScope 内共享。\n"
                + "    /// </summary>\n"
                + "    public interface IHotfixSessionService\n"
                + "    {\n"
                + "        int SessionId { get; }\n"
                + "    }\n\n"
                + "    /// <summary>\n"
                + "    /// 热更会话服务实现，展示构造函数注入和 Scoped 生命周期边界。\n"
                + "    /// </summary>\n"
                + "    public sealed class HotfixSessionService : IHotfixSessionService\n"
                + "    {\n"
                + "        public int SessionId { get; } = 1;\n"
                + "    }\n\n"
                + "    /// <summary>\n"
                + "    /// 热更命令工厂接口，按 Transient 生命周期创建短生命周期命令。\n"
                + "    /// </summary>\n"
                + "    public interface IHotfixCommandFactory\n"
                + "    {\n"
                + "        string CreateCommandName();\n"
                + "    }\n\n"
                + "    /// <summary>\n"
                + "    /// 热更命令工厂实现，依赖 Scoped 会话服务并由 VContainer 构造函数注入。\n"
                + "    /// </summary>\n"
                + "    public sealed class HotfixCommandFactory : IHotfixCommandFactory\n"
                + "    {\n"
                + "        private readonly IHotfixSessionService sessionService;\n\n"
                + "        public HotfixCommandFactory(IHotfixSessionService sessionService)\n"
                + "        {\n"
                + "            this.sessionService = sessionService;\n"
                + "        }\n\n"
                + "        public string CreateCommandName()\n"
                + "        {\n"
                + "            return \"HotfixCommand_\" + sessionService.SessionId;\n"
                + "        }\n"
                + "    }\n"
                + "}\n";
        }

        private static string AotStartupEntryPoint()
        {
            return "using System.Threading;\n"
                + "using Cysharp.Threading.Tasks;\n"
                + "using VContainer.Unity;\n\n"
                + "namespace Game.AOT\n"
                + "{\n"
                + "    /// <summary>\n"
                + "    /// AOT 启动入口点，在 VContainer 生命周期启动时创建 Hotfix 子作用域。\n"
                + "    /// </summary>\n"
                + "    public sealed class AOTStartupEntryPoint : IAsyncStartable\n"
                + "    {\n"
                + "        private readonly AOTGlobalScope globalScope;\n\n"
                + "        public AOTStartupEntryPoint(AOTGlobalScope globalScope)\n"
                + "        {\n"
                + "            this.globalScope = globalScope;\n"
                + "        }\n\n"
                + "        public async UniTask StartAsync(CancellationToken cancellationToken)\n"
                + "        {\n"
                + "            await UniTask.Yield(cancellationToken);\n"
                + "            globalScope.CreateHotfixScope();\n"
                + "        }\n"
                + "    }\n"
                + "}\n";
        }

        private static string HotUpdateAssemblyLoader()
        {
            return "using System;\n"
                + "using System.Collections.Generic;\n"
                + "using System.IO;\n"
                + "using System.Linq;\n"
                + "using System.Reflection;\n"
                + "using System.Threading;\n"
                + "using Cysharp.Threading.Tasks;\n"
                + "using HybridCLR;\n"
                + "using UnityEngine;\n\n"
                + "namespace Game.AOT\n"
                + "{\n"
                + "    /// <summary>\n"
                + "    /// AOT 侧热更程序集加载器，负责在执行热更入口前补充 AOT 元数据并加载 Hotfix DLL。\n"
                + "    /// </summary>\n"
                + "    public sealed class HotUpdateAssemblyLoader\n"
                + "    {\n"
                + "        private readonly string hotfixDllDirectory;\n"
                + "        private readonly string aotMetadataDirectory;\n"
                + "        private readonly IReadOnlyList<string> aotMetadataDlls;\n\n"
                + "        public HotUpdateAssemblyLoader()\n"
                + "            : this(Application.streamingAssetsPath, Application.streamingAssetsPath, new[] { \"mscorlib.dll\", \"System.dll\", \"System.Core.dll\", \"UnityEngine.CoreModule.dll\" })\n"
                + "        {\n"
                + "        }\n\n"
                + "        public HotUpdateAssemblyLoader(string hotfixDllDirectory, string aotMetadataDirectory, IReadOnlyList<string> aotMetadataDlls)\n"
                + "        {\n"
                + "            this.hotfixDllDirectory = hotfixDllDirectory;\n"
                + "            this.aotMetadataDirectory = aotMetadataDirectory;\n"
                + "            this.aotMetadataDlls = aotMetadataDlls;\n"
                + "        }\n\n"
                + "        public async UniTask<Assembly> LoadAsync(string assemblyFileName, CancellationToken cancellationToken)\n"
                + "        {\n"
                + "            LoadAotMetadataOnce();\n"
                + "            await UniTask.SwitchToThreadPool();\n"
                + "            cancellationToken.ThrowIfCancellationRequested();\n"
                + "            byte[] assemblyBytes = File.ReadAllBytes(Path.Combine(hotfixDllDirectory, assemblyFileName));\n"
                + "            Assembly assembly = Assembly.Load(assemblyBytes);\n"
                + "            await UniTask.SwitchToMainThread(cancellationToken);\n"
                + "            return assembly;\n"
                + "        }\n\n"
                + "        public void InvokeStaticEntry(Assembly assembly, string typeName, string methodName)\n"
                + "        {\n"
                + "            Type entryType = assembly.GetType(typeName, true);\n"
                + "            MethodInfo method = entryType.GetMethod(methodName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);\n"
                + "            method.Invoke(null, null);\n"
                + "        }\n\n"
                + "        private void LoadAotMetadataOnce()\n"
                + "        {\n"
                + "#if !UNITY_EDITOR\n"
                + "            foreach (string dllName in aotMetadataDlls.Where(name => !string.IsNullOrWhiteSpace(name)))\n"
                + "            {\n"
                + "                string path = Path.Combine(aotMetadataDirectory, dllName + \".bytes\");\n"
                + "                byte[] dllBytes = File.ReadAllBytes(path);\n"
                + "                int result = RuntimeApi.LoadMetadataForAOTAssembly(dllBytes, HomologousImageMode.SuperSet);\n"
                + "                Debug.Log($\"LoadMetadataForAOTAssembly:{dllName}. ret:{result}\");\n"
                + "            }\n"
                + "#endif\n"
                + "        }\n"
                + "    }\n"
                + "}\n";
        }

        private static string YooAssetRuntimeBootstrap()
        {
            return "using System;\n"
                + "using System.Threading;\n"
                + "using Cysharp.Threading.Tasks;\n"
                + "using UnityEngine;\n"
                + "using YooAsset;\n\n"
                + "namespace Game.AOT\n"
                + "{\n"
                + "    /// <summary>\n"
                + "    /// YooAsset 运行时初始化器，显式持有 ResourcePackage，避免热更代码依赖默认包快捷接口。\n"
                + "    /// </summary>\n"
                + "    public sealed class YooAssetRuntimeBootstrap\n"
                + "    {\n"
                + "        public ResourcePackage Package { get; private set; }\n\n"
                + "        public async UniTask<ResourcePackage> InitializeAsync(YooAssetPlayMode playMode, string packageName, string defaultHostServer, string fallbackHostServer, CancellationToken cancellationToken)\n"
                + "        {\n"
                + "            YooAssets.Initialize();\n"
                + "            Package = GetOrCreatePackage(packageName);\n"
                + "            InitializationOperation operation = Package.InitializeAsync(CreateParameters(playMode, defaultHostServer, fallbackHostServer));\n"
                + "            await WaitOperationAsync(operation, cancellationToken);\n"
                + "            if (operation.Status != EOperationStatus.Succeed)\n"
                + "            {\n"
                + "                throw new InvalidOperationException(operation.Error);\n"
                + "            }\n\n"
                + "            return Package;\n"
                + "        }\n\n"
                + "        private static ResourcePackage GetOrCreatePackage(string packageName)\n"
                + "        {\n"
                + "            try\n"
                + "            {\n"
                + "                return YooAssets.GetPackage(packageName);\n"
                + "            }\n"
                + "            catch (Exception)\n"
                + "            {\n"
                + "                return YooAssets.CreatePackage(packageName);\n"
                + "            }\n"
                + "        }\n\n"
                + "        public async UniTask UpdateManifestAsync(string packageVersion, int timeoutSeconds, CancellationToken cancellationToken)\n"
                + "        {\n"
                + "            if (Package == null)\n"
                + "            {\n"
                + "                throw new InvalidOperationException(\"YooAsset package has not been initialized.\");\n"
                + "            }\n\n"
                + "            UpdatePackageManifestOperation operation = Package.UpdatePackageManifestAsync(packageVersion, timeoutSeconds);\n"
                + "            await WaitOperationAsync(operation, cancellationToken);\n"
                + "            if (operation.Status != EOperationStatus.Succeed)\n"
                + "            {\n"
                + "                throw new InvalidOperationException(operation.Error);\n"
                + "            }\n"
                + "        }\n\n"
                + "        public async UniTask DownloadAsync(int downloadingMaxNumber, int failedTryAgain, CancellationToken cancellationToken)\n"
                + "        {\n"
                + "            if (Package == null)\n"
                + "            {\n"
                + "                throw new InvalidOperationException(\"YooAsset package has not been initialized.\");\n"
                + "            }\n\n"
                + "            ResourceDownloaderOperation downloader = Package.CreateResourceDownloader(downloadingMaxNumber, failedTryAgain);\n"
                + "            if (downloader.TotalDownloadCount == 0)\n"
                + "            {\n"
                + "                return;\n"
                + "            }\n\n"
                + "            downloader.BeginDownload();\n"
                + "            await WaitOperationAsync(downloader, cancellationToken);\n"
                + "            if (downloader.Status != EOperationStatus.Succeed)\n"
                + "            {\n"
                + "                throw new InvalidOperationException(downloader.Error);\n"
                + "            }\n"
                + "        }\n\n"
                + "        private static InitializeParameters CreateParameters(YooAssetPlayMode playMode, string defaultHostServer, string fallbackHostServer)\n"
                + "        {\n"
                + "            if (playMode == YooAssetPlayMode.EditorSimulate)\n"
                + "            {\n"
                + "#if UNITY_EDITOR\n"
                + "                return new EditorSimulateModeParameters();\n"
                + "#else\n"
                + "                throw new NotSupportedException(\"EditorSimulate mode is only available in Unity Editor.\");\n"
                + "#endif\n"
                + "            }\n\n"
                + "            if (playMode == YooAssetPlayMode.Offline)\n"
                + "            {\n"
                + "                return new OfflinePlayModeParameters();\n"
                + "            }\n\n"
                + "            if (playMode == YooAssetPlayMode.Web)\n"
                + "            {\n"
                + "                return new WebPlayModeParameters\n"
                + "                {\n"
                + "                    RemoteServices = new RemoteServices(defaultHostServer, fallbackHostServer)\n"
                + "                };\n"
                + "            }\n\n"
                + "            return new HostPlayModeParameters\n"
                + "            {\n"
                + "                RemoteServices = new RemoteServices(defaultHostServer, fallbackHostServer)\n"
                + "            };\n"
                + "        }\n\n"
                + "        private static async UniTask WaitOperationAsync(AsyncOperationBase operation, CancellationToken cancellationToken)\n"
                + "        {\n"
                + "            while (!operation.IsDone)\n"
                + "            {\n"
                + "                await UniTask.Yield(cancellationToken);\n"
                + "            }\n"
                + "        }\n\n"
                + "        private sealed class RemoteServices : IRemoteServices\n"
                + "        {\n"
                + "            private readonly string defaultHostServer;\n"
                + "            private readonly string fallbackHostServer;\n\n"
                + "            public RemoteServices(string defaultHostServer, string fallbackHostServer)\n"
                + "            {\n"
                + "                this.defaultHostServer = defaultHostServer ?? string.Empty;\n"
                + "                this.fallbackHostServer = fallbackHostServer ?? string.Empty;\n"
                + "            }\n\n"
                + "            public string GetRemoteMainURL(string fileName)\n"
                + "            {\n"
                + "                return string.IsNullOrWhiteSpace(defaultHostServer) ? fileName : defaultHostServer.TrimEnd('/') + \"/\" + fileName;\n"
                + "            }\n\n"
                + "            public string GetRemoteFallbackURL(string fileName)\n"
                + "            {\n"
                + "                return string.IsNullOrWhiteSpace(fallbackHostServer) ? GetRemoteMainURL(fileName) : fallbackHostServer.TrimEnd('/') + \"/\" + fileName;\n"
                + "            }\n"
                + "        }\n"
                + "    }\n\n"
                + "    /// <summary>\n"
                + "    /// YooAsset 初始化模式，供 AOT 启动流程根据环境选择编辑器模拟、单机、主机或 Web 模式。\n"
                + "    /// </summary>\n"
                + "    public enum YooAssetPlayMode\n"
                + "    {\n"
                + "        EditorSimulate,\n"
                + "        Offline,\n"
                + "        Host,\n"
                + "        Web\n"
                + "    }\n"
                + "}\n";
        }

        private static string HotfixBootstrapper()
        {
            return "using System.Threading;\n"
                + "using Cysharp.Threading.Tasks;\n"
                + "using Game.Shared;\n"
                + "using VContainer.Unity;\n\n"
                + "namespace Game.Hotfix\n"
                + "{\n"
                + "    /// <summary>\n"
                + "    /// Hotfix 启动器，承载热更层初始化和关闭逻辑，所有异步流程使用 UniTask。\n"
                + "    /// </summary>\n"
                + "    public sealed class HotfixBootstrapper : IGameBootstrapper\n"
                + "    {\n"
                + "        public async UniTask InitializeAsync(CancellationToken cancellationToken)\n"
                + "        {\n"
                + "            await UniTask.Yield(cancellationToken);\n"
                + "        }\n\n"
                + "        public async UniTask ShutdownAsync(CancellationToken cancellationToken)\n"
                + "        {\n"
                + "            await UniTask.Yield(cancellationToken);\n"
                + "        }\n"
                + "    }\n\n"
                + "    /// <summary>\n"
                + "    /// Hotfix 生命周期入口点，由 VContainer 调用并转发到 IGameBootstrapper。\n"
                + "    /// </summary>\n"
                + "    public sealed class HotfixStartupEntryPoint : IAsyncStartable\n"
                + "    {\n"
                + "        private readonly IGameBootstrapper bootstrapper;\n\n"
                + "        public HotfixStartupEntryPoint(IGameBootstrapper bootstrapper)\n"
                + "        {\n"
                + "            this.bootstrapper = bootstrapper;\n"
                + "        }\n\n"
                + "        public async UniTask StartAsync(CancellationToken cancellationToken)\n"
                + "        {\n"
                + "            await bootstrapper.InitializeAsync(cancellationToken);\n"
                + "        }\n"
                + "    }\n"
                + "}\n";
        }
    }
}
