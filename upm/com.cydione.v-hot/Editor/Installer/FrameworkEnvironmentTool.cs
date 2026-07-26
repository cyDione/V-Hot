using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using VHot.Editor.Core;
using Newtonsoft.Json.Linq;

namespace VHot.Editor.Installer
{
    /// <summary>
    /// 只处理官方通用 Package 命令不覆盖的框架策略：版本矩阵、OpenUPM 注册表和 HybridCLR 本地初始化。
    /// </summary>
    public static class FrameworkEnvironmentTool
    {
        private const string ManifestRelativePath = "Packages/manifest.json";
        private const string LockRelativePath = "Packages/packages-lock.json";

        private static readonly FrameworkSpec[] Frameworks =
        {
            new FrameworkSpec("UniTask", new[] { "com.cysharp.unitask" }, "2.5.0"),
            new FrameworkSpec("VContainer", new[] { "jp.hadashikick.vcontainer", "jp.hadashiA.vcontainer" }, "1.15.0"),
            new FrameworkSpec("HybridCLR", new[] { "com.code-philosophy.hybridclr" }, "6.0.0"),
            new FrameworkSpec("YooAsset", new[] { "com.tuyoogame.yooasset", "com.tencent.yooasset" }, "2.1.0")
        };

        public static BridgeResponse GetStatus()
        {
            try
            {
                JObject manifest = ReadJson(ManifestPath);
                JObject lockFile = ReadJson(LockPath);
                JObject dependencies = manifest["dependencies"] as JObject ?? new JObject();
                JObject lockedDependencies = lockFile["dependencies"] as JObject ?? new JObject();
                var entries = new JArray();

                foreach (FrameworkSpec framework in Frameworks)
                {
                    string packageName = framework.PackageAliases.FirstOrDefault(name =>
                        dependencies.Property(name, StringComparison.OrdinalIgnoreCase) != null);
                    JToken locked = string.IsNullOrEmpty(packageName) ? null : lockedDependencies[packageName];
                    string version = locked?["version"]?.ToString() ?? string.Empty;
                    entries.Add(new JObject
                    {
                        ["displayName"] = framework.DisplayName,
                        ["packageName"] = packageName ?? framework.PackageAliases[0],
                        ["installed"] = !string.IsNullOrEmpty(packageName),
                        ["version"] = version,
                        ["minimumVersion"] = framework.MinimumVersion
                    });
                }

                bool installerAvailable;
                bool hybridClrInstalled = QueryHybridClrInstallerState(out installerAvailable);
                var data = new JObject
                {
                    ["frameworks"] = entries,
                    ["vcontainerScopedRegistryConfigured"] = HasVContainerRegistry(manifest),
                    ["hybridClrInstallerAvailable"] = installerAvailable,
                    ["hybridClrInstallerCompleted"] = hybridClrInstalled,
                    ["packageOperationsOwner"] = "Unity Pipeline package_add/package_list/package_resolve/package_status"
                };
                return BridgeResponse.Ok("Framework environment status collected.", data.ToString());
            }
            catch (Exception ex)
            {
                return BridgeResponse.Fail("Framework environment status failed: " + ex.Message);
            }
        }

        public static BridgeResponse ConfigurePolicy(bool ensureVContainerOpenUpm)
        {
            try
            {
                JObject manifest = ReadJson(ManifestPath);
                JObject dependencies = manifest["dependencies"] as JObject ?? new JObject();
                bool vcontainerAlreadyDeclared = Frameworks[1].PackageAliases.Any(name =>
                    dependencies.Property(name, StringComparison.OrdinalIgnoreCase) != null);
                bool shouldEnsureRegistry = ensureVContainerOpenUpm && !vcontainerAlreadyDeclared;
                bool changed = shouldEnsureRegistry && EnsureVContainerRegistry(manifest);
                if (changed)
                {
                    File.WriteAllText(ManifestPath, manifest.ToString());
                }

                var data = new JObject
                {
                    ["manifestPath"] = ManifestPath,
                    ["changed"] = changed,
                    ["vcontainerAlreadyDeclared"] = vcontainerAlreadyDeclared,
                    ["vcontainerRegistryRequested"] = ensureVContainerOpenUpm,
                    ["vcontainerRegistrySkipped"] = ensureVContainerOpenUpm && vcontainerAlreadyDeclared,
                    ["vcontainerScopedRegistryConfigured"] = HasVContainerRegistry(manifest),
                    ["requiresPackageResolve"] = changed
                };
                return BridgeResponse.Ok("Framework installation policy configured.", data.ToString());
            }
            catch (Exception ex)
            {
                return BridgeResponse.Fail("Framework installation policy failed: " + ex.Message);
            }
        }

        public static BridgeResponse InstallHybridClrEnvironment()
        {
            Type controllerType = FindType("HybridCLR.Editor.Installer.InstallerController");
            if (controllerType == null)
            {
                return BridgeResponse.Fail(
                    "HybridCLR InstallerController is unavailable. Add the HybridCLR package with Pipeline package_add, wait for recompile, then retry.");
            }

            try
            {
                object controller = Activator.CreateInstance(controllerType);
                MethodInfo hasInstalled = controllerType.GetMethod("HasInstalledHybridCLR", BindingFlags.Public | BindingFlags.Instance);
                MethodInfo install = controllerType.GetMethod("InstallDefaultHybridCLR", BindingFlags.Public | BindingFlags.Instance);
                if (hasInstalled == null || install == null)
                {
                    return BridgeResponse.Fail(
                        "HybridCLR Installer API mismatch. Expected HasInstalledHybridCLR() and InstallDefaultHybridCLR().");
                }

                if ((bool)hasInstalled.Invoke(controller, null))
                {
                    return BridgeResponse.Ok(
                        "HybridCLR local environment is already installed.",
                        "{\"hybridClrInstallerCompleted\":true,\"changed\":false}");
                }

                MethodInfo compatibility = controllerType.GetMethod("GetCompatibleType", BindingFlags.Public | BindingFlags.Instance);
                object compatibilityValue = compatibility?.Invoke(controller, null);
                if (string.Equals(compatibilityValue?.ToString(), "Incompatible", StringComparison.OrdinalIgnoreCase))
                {
                    MethodInfo minimumVersion = controllerType.GetMethod(
                        "GetCurrentUnityVersionMinCompatibleVersionStr",
                        BindingFlags.Public | BindingFlags.Instance);
                    return BridgeResponse.Fail(
                        "HybridCLR local environment is incompatible with this Unity version.",
                        "{\"minimumCompatibleVersion\":" + BridgeJson.String(minimumVersion?.Invoke(controller, null)?.ToString()) + "}");
                }

                install.Invoke(controller, null);
                object refreshed = Activator.CreateInstance(controllerType);
                bool installed = (bool)hasInstalled.Invoke(refreshed, null);
                string data = "{\"hybridClrInstallerCompleted\":" + (installed ? "true" : "false") + ",\"changed\":true}";
                return installed
                    ? BridgeResponse.Ok("HybridCLR local environment installed.", data)
                    : BridgeResponse.Fail("HybridCLR installer completed but LocalIl2CppData was not detected.", data);
            }
            catch (TargetInvocationException ex)
            {
                Exception realException = ex.InnerException ?? ex;
                return BridgeResponse.Fail("HybridCLR installer failed: " + realException.Message);
            }
            catch (Exception ex)
            {
                return BridgeResponse.Fail("HybridCLR installer failed: " + ex.Message);
            }
        }

        private static bool QueryHybridClrInstallerState(out bool installerAvailable)
        {
            Type controllerType = FindType("HybridCLR.Editor.Installer.InstallerController");
            installerAvailable = controllerType != null;
            if (controllerType == null)
            {
                return false;
            }

            MethodInfo method = controllerType.GetMethod("HasInstalledHybridCLR", BindingFlags.Public | BindingFlags.Instance);
            return method != null && (bool)method.Invoke(Activator.CreateInstance(controllerType), null);
        }

        private static bool EnsureVContainerRegistry(JObject manifest)
        {
            JArray registries = manifest["scopedRegistries"] as JArray;
            if (registries == null)
            {
                registries = new JArray();
                manifest["scopedRegistries"] = registries;
            }

            JObject registry = registries
                .OfType<JObject>()
                .FirstOrDefault(item => string.Equals(
                    item["url"]?.ToString().TrimEnd('/'),
                    "https://package.openupm.com",
                    StringComparison.OrdinalIgnoreCase));
            bool changed = false;
            if (registry == null)
            {
                registry = new JObject
                {
                    ["name"] = "package.openupm.com",
                    ["url"] = "https://package.openupm.com",
                    ["scopes"] = new JArray("jp.hadashikick.vcontainer")
                };
                registries.Add(registry);
                return true;
            }

            JArray scopes = registry["scopes"] as JArray;
            if (scopes == null)
            {
                scopes = new JArray();
                registry["scopes"] = scopes;
                changed = true;
            }

            if (!scopes.Values<string>().Any(scope =>
                    string.Equals(scope, "jp.hadashikick.vcontainer", StringComparison.OrdinalIgnoreCase)))
            {
                scopes.Add("jp.hadashikick.vcontainer");
                changed = true;
            }

            return changed;
        }

        private static bool HasVContainerRegistry(JObject manifest)
        {
            return (manifest["scopedRegistries"] as JArray)?
                .OfType<JObject>()
                .Any(registry =>
                    string.Equals(
                        registry["url"]?.ToString().TrimEnd('/'),
                        "https://package.openupm.com",
                        StringComparison.OrdinalIgnoreCase)
                    && (registry["scopes"] as JArray)?.Values<string>().Any(scope =>
                        string.Equals(scope, "jp.hadashikick.vcontainer", StringComparison.OrdinalIgnoreCase)) == true) == true;
        }

        private static JObject ReadJson(string path)
        {
            if (!File.Exists(path))
            {
                throw new FileNotFoundException("Required Unity package file was not found.", path);
            }

            return JObject.Parse(File.ReadAllText(path));
        }

        private static Type FindType(string fullName)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type type = assembly.GetType(fullName, false);
                if (type != null)
                {
                    return type;
                }
            }

            return null;
        }

        private static string ManifestPath =>
            Path.Combine(VHotProject.ProjectPath, ManifestRelativePath).Replace('\\', '/');

        private static string LockPath =>
            Path.Combine(VHotProject.ProjectPath, LockRelativePath).Replace('\\', '/');

        private readonly struct FrameworkSpec
        {
            public FrameworkSpec(string displayName, string[] packageAliases, string minimumVersion)
            {
                DisplayName = displayName;
                PackageAliases = packageAliases;
                MinimumVersion = minimumVersion;
            }

            public string DisplayName { get; }
            public string[] PackageAliases { get; }
            public string MinimumVersion { get; }
        }
    }
}
