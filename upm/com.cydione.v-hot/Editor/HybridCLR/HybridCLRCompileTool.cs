using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using VHot.Editor.Core;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace VHot.Editor.HybridCLR
{
    /// <summary>
    /// 封装 HybridCLR 官方工作流：配置热更新程序集、执行 Installer 状态检查、Generate/All、编译 DLL、复制 bytes 与缺失元数据校验。
    /// </summary>
    public static class HybridCLRCompileTool
    {
        private static readonly string[] DefaultHotUpdateAssemblies = { "Game.Hotfix" };
        private static readonly string[] DefaultPatchAotAssemblies = { "mscorlib", "System", "System.Core", "UnityEngine.CoreModule" };

        public static BridgeResponse ConfigureProject(
            string[] hotUpdateAssemblies,
            string[] patchAotAssemblies,
            string[] preserveHotUpdateAssemblies,
            string[] externalHotUpdateAssemblyDirs,
            bool ensurePlayerSettings,
            bool useGlobalIl2Cpp)
        {
            try
            {
                Type settingsType = FindType("HybridCLR.Editor.Settings.HybridCLRSettings");
                if (settingsType == null)
                {
                    return BridgeResponse.Fail("HybridCLR settings type was not found. Install com.code-philosophy.hybridclr first.");
                }

                object settings = settingsType.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
                if (settings == null)
                {
                    return BridgeResponse.Fail("HybridCLRSettings.Instance was not available.");
                }

                string[] resolvedHotfix = NormalizeAssemblyList(hotUpdateAssemblies, DefaultHotUpdateAssemblies);
                string[] resolvedPatchAot = NormalizeAssemblyList(patchAotAssemblies, DefaultPatchAotAssemblies);
                string[] resolvedPreserve = NormalizeAssemblyList(preserveHotUpdateAssemblies, Array.Empty<string>());
                string[] resolvedExternalDirs = NormalizeList(externalHotUpdateAssemblyDirs, Array.Empty<string>());

                SetField(settings, "enable", true);
                SetField(settings, "useGlobalIl2cpp", useGlobalIl2Cpp);
                SetEmptyArrayFieldIfExists(settings, "hotUpdateAssemblyDefinitions");
                SetField(settings, "hotUpdateAssemblies", resolvedHotfix);
                SetField(settings, "patchAOTAssemblies", resolvedPatchAot);
                SetField(settings, "preserveHotUpdateAssemblies", resolvedPreserve);
                SetFirstAvailableField(settings, new[] { "externalHotUpdateAssembliyDirs", "externalHotUpdateAssemblyDirs" }, resolvedExternalDirs);
                InvokeStatic("HybridCLR.Editor.Settings.HybridCLRSettings", "Save");

                string playerSettingsMessage = ensurePlayerSettings ? EnsureHybridClrPlayerSettings() : "PlayerSettings update skipped.";
                AssetDatabase.Refresh();

                string data = "{"
                    + BridgeJson.Property("hotUpdateAssemblies", StringArrayJson(resolvedHotfix))
                    + "," + BridgeJson.Property("patchAotAssemblies", StringArrayJson(resolvedPatchAot))
                    + "," + BridgeJson.Property("preserveHotUpdateAssemblies", StringArrayJson(resolvedPreserve))
                    + "," + BridgeJson.Property("externalHotUpdateAssemblyDirs", StringArrayJson(resolvedExternalDirs))
                    + "," + BridgeJson.Property("useGlobalIl2Cpp", useGlobalIl2Cpp ? "true" : "false")
                    + "," + BridgeJson.Property("playerSettings", BridgeJson.String(playerSettingsMessage))
                    + "}";

                return BridgeResponse.Ok("HybridCLR project settings configured.", data);
            }
            catch (Exception ex)
            {
                Exception realException = UnwrapReflectionException(ex);
                return BridgeResponse.Fail("HybridCLR configure failed: " + realException.Message);
            }
        }

        public static BridgeResponse CompileActiveBuildTargetAndCopyBytes(
            string hotfixBytesOutputPath,
            bool copyAotMetadata,
            string[] hotUpdateAssemblies = null,
            string[] patchAotAssemblies = null,
            string[] preserveHotUpdateAssemblies = null,
            string[] externalHotUpdateAssemblyDirs = null,
            bool configureBeforeCompile = true,
            bool ensurePlayerSettings = true,
            bool useGlobalIl2Cpp = false,
            bool runMissingMetadataCheck = true,
            bool stripAotMetadata = false)
        {
            try
            {
                string[] resolvedHotfixAssemblies = NormalizeAssemblyList(hotUpdateAssemblies, DefaultHotUpdateAssemblies);
                string[] resolvedPatchAotAssemblies = NormalizeAssemblyList(patchAotAssemblies, DefaultPatchAotAssemblies);
                BridgeResponse installStatus = EnsureHybridClrInstallerReady();
                if (!installStatus.success)
                {
                    return installStatus;
                }

                BridgeResponse configureResponse = BridgeResponse.Ok("HybridCLR configure skipped.");
                if (configureBeforeCompile)
                {
                    configureResponse = ConfigureProject(
                        resolvedHotfixAssemblies,
                        resolvedPatchAotAssemblies,
                        preserveHotUpdateAssemblies,
                        externalHotUpdateAssemblyDirs,
                        ensurePlayerSettings,
                        useGlobalIl2Cpp);

                    if (!configureResponse.success)
                    {
                        return configureResponse;
                    }
                }

                InvokeHybridClrGenerateAll();
                InvokeHybridClrCompileActiveBuildTarget();

                string targetName = EditorUserBuildSettings.activeBuildTarget.ToString();
                string sourceRoot = Path.Combine(VHotProject.ProjectPath, "HybridCLRData/HotUpdateDlls", targetName).Replace('\\', '/');
                string outputRoot = NormalizeAssetPath(string.IsNullOrWhiteSpace(hotfixBytesOutputPath) ? "Assets/YooAssetBytes/HotUpdateDlls" : hotfixBytesOutputPath);
                string hotfixOutput = Path.Combine(outputRoot, targetName).Replace('\\', '/');
                List<string> copied = CopyDllsAsBytes(sourceRoot, hotfixOutput, resolvedHotfixAssemblies);

                var metadataCopied = new List<string>();
                string metadataSource = Path.Combine(VHotProject.ProjectPath, "HybridCLRData/AssembliesPostIl2CppStrip", targetName).Replace('\\', '/');
                if (copyAotMetadata)
                {
                    string metadataOutput = Path.Combine("Assets/YooAssetBytes/AOTMetadata", targetName).Replace('\\', '/');
                    metadataCopied.AddRange(stripAotMetadata
                        ? StripAndCopyAotMetadata(metadataSource, metadataOutput)
                        : CopyDllsAsBytes(metadataSource, metadataOutput, resolvedPatchAotAssemblies));
                    if (metadataCopied.Count == 0)
                    {
                        return BridgeResponse.Fail(
                            "HybridCLR supplemental AOT metadata DLLs were not copied.",
                            "{"
                            + BridgeJson.Property("aotDllDirectory", BridgeJson.String(metadataSource))
                            + "," + BridgeJson.Property("requestedAssemblies", StringArrayJson(resolvedPatchAotAssemblies))
                            + "}");
                    }
                }

                BridgeResponse validationResponse = BridgeResponse.Ok("HybridCLR missing metadata validation skipped.");
                if (runMissingMetadataCheck)
                {
                    validationResponse = ValidateHotfixAgainstAotMetadata(string.Empty, metadataSource, true, resolvedHotfixAssemblies);
                    if (!validationResponse.success)
                    {
                        return validationResponse;
                    }
                }

                AssetDatabase.Refresh();

                string data = "{"
                    + BridgeJson.Property("buildTarget", BridgeJson.String(targetName))
                    + "," + BridgeJson.Property("hotfixSource", BridgeJson.String(sourceRoot))
                    + "," + BridgeJson.Property("hotfixOutput", BridgeJson.String(hotfixOutput))
                    + "," + BridgeJson.Property("copiedHotfixDlls", StringArrayJson(copied))
                    + "," + BridgeJson.Property("copiedAotMetadataDlls", StringArrayJson(metadataCopied))
                    + "," + BridgeJson.Property("installer", installStatus.dataJson)
                    + "," + BridgeJson.Property("configure", configureResponse.dataJson)
                    + "," + BridgeJson.Property("validation", validationResponse.dataJson)
                    + "}";

                return BridgeResponse.Ok("HybridCLR hotfix DLLs compiled, validated and copied as .bytes.", data);
            }
            catch (Exception ex)
            {
                Exception realException = UnwrapReflectionException(ex);
                return BridgeResponse.Fail("HybridCLR compile failed: " + realException.Message);
            }
        }

        public static BridgeResponse ValidateHotfixAgainstAotMetadata(string hotUpdateDllPath, string aotDllDirectory, bool failOnMissingMetadata)
        {
            string[] assemblyFilter = string.IsNullOrWhiteSpace(hotUpdateDllPath)
                ? ResolveConfiguredHotUpdateAssemblies()
                : null;
            return ValidateHotfixAgainstAotMetadata(hotUpdateDllPath, aotDllDirectory, failOnMissingMetadata, assemblyFilter);
        }

        private static BridgeResponse ValidateHotfixAgainstAotMetadata(string hotUpdateDllPath, string aotDllDirectory, bool failOnMissingMetadata, string[] hotUpdateAssemblyFilter)
        {
            try
            {
                Type checkerType = FindType("HybridCLR.Editor.HotUpdate.MissingMetadataChecker");
                if (checkerType == null)
                {
                    return BridgeResponse.Fail("HybridCLR MissingMetadataChecker was not found.");
                }

                string targetName = EditorUserBuildSettings.activeBuildTarget.ToString();
                string aotDir = string.IsNullOrWhiteSpace(aotDllDirectory)
                    ? Path.Combine(VHotProject.ProjectPath, "HybridCLRData/AssembliesPostIl2CppStrip", targetName).Replace('\\', '/')
                    : FullPath(aotDllDirectory);
                string hotfixDir = Path.Combine(VHotProject.ProjectPath, "HybridCLRData/HotUpdateDlls", targetName).Replace('\\', '/');

                if (!Directory.Exists(aotDir))
                {
                    return BridgeResponse.Fail("AOT metadata directory does not exist.", "{\"aotDllDirectory\":" + BridgeJson.String(aotDir) + "}");
                }

                List<string> hotfixDlls = ResolveHotfixDlls(hotUpdateDllPath, hotfixDir, hotUpdateAssemblyFilter);
                if (hotfixDlls.Count == 0)
                {
                    return BridgeResponse.Fail("No hotfix DLLs were found for HybridCLR validation.", "{\"hotfixDirectory\":" + BridgeJson.String(hotfixDir) + "}");
                }

                string[] hotfixAssemblyNames = hotfixDlls.Select(Path.GetFileNameWithoutExtension).ToArray();
                object checker = Activator.CreateInstance(checkerType, aotDir, hotfixAssemblyNames);
                MethodInfo checkMethod = checkerType.GetMethod("Check", BindingFlags.Public | BindingFlags.Instance);
                if (checkMethod == null)
                {
                    return BridgeResponse.Fail("MissingMetadataChecker.Check(string) was not found.");
                }

                var missing = new MissingMetadataCapture();
                Application.LogCallback handler = missing.HandleUnityLog;
                Application.logMessageReceived += handler;
                bool allPassed = true;
                try
                {
                    foreach (string dll in hotfixDlls)
                    {
                        bool passed = Convert.ToBoolean(checkMethod.Invoke(checker, new object[] { dll }));
                        allPassed &= passed;
                    }
                }
                finally
                {
                    Application.logMessageReceived -= handler;
                }

                string data = "{"
                    + BridgeJson.Property("buildTarget", BridgeJson.String(targetName))
                    + "," + BridgeJson.Property("aotDllDirectory", BridgeJson.String(aotDir))
                    + "," + BridgeJson.Property("hotfixDlls", StringArrayJson(hotfixDlls))
                    + "," + BridgeJson.Property("missingAssemblyCount", missing.MissingAssemblies.Count.ToString())
                    + "," + BridgeJson.Property("missingTypeCount", missing.MissingTypes.Count.ToString())
                    + "," + BridgeJson.Property("missingFieldCount", missing.MissingFields.Count.ToString())
                    + "," + BridgeJson.Property("missingMethodCount", missing.MissingMethods.Count.ToString())
                    + "," + BridgeJson.Property("missingAssemblies", StringArrayJson(missing.MissingAssemblies))
                    + "," + BridgeJson.Property("missingTypes", StringArrayJson(missing.MissingTypes))
                    + "," + BridgeJson.Property("missingFields", StringArrayJson(missing.MissingFields))
                    + "," + BridgeJson.Property("missingMethods", StringArrayJson(missing.MissingMethods))
                    + "}";

                bool hasMissing = !allPassed || missing.HasMissing;
                if (hasMissing && failOnMissingMetadata)
                {
                    return BridgeResponse.Fail("HybridCLR missing metadata validation failed.", data);
                }

                return BridgeResponse.Ok(hasMissing ? "HybridCLR missing metadata validation completed with warnings." : "HybridCLR missing metadata validation passed.", data);
            }
            catch (Exception ex)
            {
                Exception realException = UnwrapReflectionException(ex);
                return BridgeResponse.Fail("HybridCLR validation failed: " + realException.Message);
            }
        }

        private static BridgeResponse EnsureHybridClrInstallerReady()
        {
            Type controllerType = FindType("HybridCLR.Editor.Installer.InstallerController");
            if (controllerType == null)
            {
                return BridgeResponse.Fail("HybridCLR InstallerController was not found. Install com.code-philosophy.hybridclr first.");
            }

            object controller = Activator.CreateInstance(controllerType);
            MethodInfo hasInstalledMethod = controllerType.GetMethod("HasInstalledHybridCLR", BindingFlags.Public | BindingFlags.Instance);
            if (hasInstalledMethod == null)
            {
                return BridgeResponse.Fail("HybridCLR InstallerController.HasInstalledHybridCLR() was not found.");
            }

            bool installed = Convert.ToBoolean(hasInstalledMethod.Invoke(controller, null));
            string data = "{\"hybridClrInstallerCompleted\":" + (installed ? "true" : "false") + "}";
            return installed
                ? BridgeResponse.Ok("HybridCLR installer is ready.", data)
                : BridgeResponse.Fail("HybridCLR is not initialized. Run dependency installation so InstallerController.InstallDefaultHybridCLR() completes.", data);
        }

        private static string EnsureHybridClrPlayerSettings()
        {
            BuildTargetGroup group = BuildPipeline.GetBuildTargetGroup(EditorUserBuildSettings.activeBuildTarget);
            if (group == BuildTargetGroup.Unknown)
            {
                return "PlayerSettings update skipped for unknown build target.";
            }

            NamedBuildTarget namedBuildTarget = NamedBuildTarget.FromBuildTargetGroup(group);
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL)
            {
                PlayerSettings.SetScriptingBackend(namedBuildTarget, ScriptingImplementation.IL2CPP);
            }

            PlayerSettings.SetApiCompatibilityLevel(namedBuildTarget, ApiCompatibilityLevel.NET_Unity_4_8);
            return "ScriptingBackend=IL2CPP; ApiCompatibilityLevel=NET_Unity_4_8.";
        }

        private static void InvokeHybridClrGenerateAll()
        {
            Type legacyPrePath = FindType("HybridCLR.Editor.Commands.PrePathCommand");
            MethodInfo generateAll = legacyPrePath?.GetMethod("GenerateAll", BindingFlags.Public | BindingFlags.Static);

            if (generateAll == null)
            {
                Type prebuild = FindType("HybridCLR.Editor.Commands.PrebuildCommand");
                generateAll = prebuild?.GetMethod("GenerateAll", BindingFlags.Public | BindingFlags.Static);
            }

            if (generateAll == null)
            {
                throw new MissingMethodException("HybridCLR GenerateAll command was not found.");
            }

            generateAll.Invoke(null, null);
        }

        private static void InvokeHybridClrCompileActiveBuildTarget()
        {
            Type compileCommand = FindType("HybridCLR.Editor.Commands.CompileDllCommand");
            if (compileCommand == null)
            {
                throw new TypeLoadException("HybridCLR.Editor.Commands.CompileDllCommand was not found.");
            }

            MethodInfo activeBuildTarget = compileCommand.GetMethod("CompileDllActiveBuildTarget", BindingFlags.Public | BindingFlags.Static);
            if (activeBuildTarget != null)
            {
                activeBuildTarget.Invoke(null, null);
                return;
            }

            MethodInfo compileDll = compileCommand.GetMethod("CompileDll", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(BuildTarget) }, null);
            if (compileDll == null)
            {
                throw new MissingMethodException("CompileDllActiveBuildTarget or CompileDll(BuildTarget) was not found.");
            }

            compileDll.Invoke(null, new object[] { EditorUserBuildSettings.activeBuildTarget });
        }

        private static List<string> ResolveHotfixDlls(string hotUpdateDllPath, string defaultDirectory, string[] assemblyFilter)
        {
            if (!string.IsNullOrWhiteSpace(hotUpdateDllPath))
            {
                string fullPath = FullPath(hotUpdateDllPath);
                if (File.Exists(fullPath))
                {
                    return new List<string> { fullPath };
                }
            }

            HashSet<string> filter = BuildAssemblyNameSet(assemblyFilter);
            return Directory.Exists(defaultDirectory)
                ? Directory.GetFiles(defaultDirectory, "*.dll", SearchOption.TopDirectoryOnly)
                    .Where(path => filter.Count == 0 || filter.Contains(Path.GetFileNameWithoutExtension(path)))
                    .Select(path => path.Replace('\\', '/'))
                    .ToList()
                : new List<string>();
        }

        private static List<string> CopyDllsAsBytes(string sourceRoot, string outputRoot, string[] assemblyFilter = null)
        {
            var copied = new List<string>();
            if (!Directory.Exists(sourceRoot))
            {
                return copied;
            }

            HashSet<string> filter = BuildAssemblyNameSet(assemblyFilter);
            Directory.CreateDirectory(outputRoot);
            PruneGeneratedHotfixBytes(outputRoot, filter);
            foreach (string dll in Directory.GetFiles(sourceRoot, "*.dll", SearchOption.TopDirectoryOnly))
            {
                if (filter.Count > 0 && !filter.Contains(Path.GetFileNameWithoutExtension(dll)))
                {
                    continue;
                }

                string fileName = Path.GetFileName(dll) + ".bytes";
                string target = Path.Combine(outputRoot, fileName).Replace('\\', '/');
                File.Copy(dll, target, true);
                copied.Add(target);
            }

            return copied;
        }

        private static void PruneGeneratedHotfixBytes(string outputRoot, HashSet<string> assemblyFilter)
        {
            if (assemblyFilter.Count == 0 || !Directory.Exists(outputRoot))
            {
                return;
            }

            foreach (string bytesFile in Directory.GetFiles(outputRoot, "*.dll.bytes", SearchOption.TopDirectoryOnly))
            {
                string fileName = Path.GetFileName(bytesFile);
                string assemblyName = fileName.EndsWith(".dll.bytes", StringComparison.OrdinalIgnoreCase)
                    ? fileName.Substring(0, fileName.Length - ".dll.bytes".Length)
                    : Path.GetFileNameWithoutExtension(fileName);
                if (assemblyFilter.Contains(assemblyName))
                {
                    continue;
                }

                File.Delete(bytesFile);
                string metaFile = bytesFile + ".meta";
                if (File.Exists(metaFile))
                {
                    File.Delete(metaFile);
                }
            }
        }

        private static HashSet<string> BuildAssemblyNameSet(string[] assemblyNames)
        {
            return new HashSet<string>(
                NormalizeAssemblyList(assemblyNames, Array.Empty<string>()),
                StringComparer.OrdinalIgnoreCase);
        }

        private static string[] ResolveConfiguredHotUpdateAssemblies()
        {
            Type settingsType = FindType("HybridCLR.Editor.Settings.HybridCLRSettings");
            object settings = settingsType?.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
            FieldInfo field = settings?.GetType().GetField("hotUpdateAssemblies", BindingFlags.Public | BindingFlags.Instance);
            return field?.GetValue(settings) as string[] ?? DefaultHotUpdateAssemblies;
        }

        private static List<string> StripAndCopyAotMetadata(string sourceRoot, string outputRoot)
        {
            Type stripperType = FindType("HybridCLR.Editor.AOT.AOTAssemblyMetadataStripper");
            MethodInfo stripMethod = stripperType?.GetMethod("Strip", BindingFlags.Public | BindingFlags.Static);
            if (stripMethod == null)
            {
                return CopyDllsAsBytes(sourceRoot, outputRoot);
            }

            var copied = new List<string>();
            if (!Directory.Exists(sourceRoot))
            {
                return copied;
            }

            Directory.CreateDirectory(outputRoot);
            string tempRoot = Path.Combine(VHotProject.ProjectPath, "HybridCLRData/VHotStrippedAOT", EditorUserBuildSettings.activeBuildTarget.ToString()).Replace('\\', '/');
            Directory.CreateDirectory(tempRoot);

            foreach (string dll in Directory.GetFiles(sourceRoot, "*.dll", SearchOption.TopDirectoryOnly))
            {
                string stripped = Path.Combine(tempRoot, Path.GetFileName(dll)).Replace('\\', '/');
                stripMethod.Invoke(null, new object[] { dll.Replace('\\', '/'), stripped });
                string target = Path.Combine(outputRoot, Path.GetFileName(dll) + ".bytes").Replace('\\', '/');
                File.Copy(stripped, target, true);
                copied.Add(target);
            }

            return copied;
        }

        private static void SetField(object target, string fieldName, object value)
        {
            FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Public | BindingFlags.Instance);
            if (field == null)
            {
                throw new MissingFieldException(target.GetType().FullName, fieldName);
            }

            field.SetValue(target, value);
        }

        private static void SetFirstAvailableField(object target, string[] fieldNames, object value)
        {
            Type targetType = target.GetType();
            foreach (string fieldName in fieldNames)
            {
                FieldInfo field = targetType.GetField(fieldName, BindingFlags.Public | BindingFlags.Instance);
                if (field == null)
                {
                    continue;
                }

                field.SetValue(target, value);
                return;
            }

            throw new MissingFieldException(targetType.FullName, string.Join(" or ", fieldNames));
        }

        private static void SetEmptyArrayFieldIfExists(object target, string fieldName)
        {
            FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Public | BindingFlags.Instance);
            if (field == null || !field.FieldType.IsArray)
            {
                return;
            }

            Type elementType = field.FieldType.GetElementType();
            field.SetValue(target, Array.CreateInstance(elementType, 0));
        }

        private static void InvokeStatic(string typeName, string methodName)
        {
            Type type = FindType(typeName);
            MethodInfo method = type?.GetMethod(methodName, BindingFlags.Public | BindingFlags.Static);
            if (method == null)
            {
                throw new MissingMethodException(typeName + "." + methodName + " was not found.");
            }

            method.Invoke(null, null);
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

        private static string[] NormalizeList(string[] values, string[] fallback)
        {
            string[] source = values == null || values.Length == 0 ? fallback : values;
            return source
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(value => value.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        private static string[] NormalizeAssemblyList(string[] values, string[] fallback)
        {
            return NormalizeList(values, fallback)
                .Select(value => value.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? value.Substring(0, value.Length - 4) : value)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        private static string NormalizeAssetPath(string path)
        {
            string normalized = path.Replace('\\', '/');
            if (Path.IsPathRooted(normalized))
            {
                return normalized;
            }

            return normalized.TrimEnd('/');
        }

        private static string FullPath(string path)
        {
            string normalized = path.Replace('\\', '/');
            return Path.IsPathRooted(normalized)
                ? normalized
                : Path.Combine(VHotProject.ProjectPath, normalized).Replace('\\', '/');
        }

        private static Exception UnwrapReflectionException(Exception ex)
        {
            return ex is TargetInvocationException targetInvocationException && targetInvocationException.InnerException != null
                ? targetInvocationException.InnerException
                : ex;
        }

        private static string StringArrayJson(IEnumerable<string> values)
        {
            return "[" + string.Join(",", (values ?? Array.Empty<string>()).Select(BridgeJson.String)) + "]";
        }

        /// <summary>
        /// 临时捕获 MissingMetadataChecker 写入 Unity Console 的缺失程序集、类型、字段和函数信息，转成结构化 JSON 返回给 AI。
        /// </summary>
        private sealed class MissingMetadataCapture
        {
            public readonly List<string> MissingAssemblies = new List<string>();
            public readonly List<string> MissingTypes = new List<string>();
            public readonly List<string> MissingFields = new List<string>();
            public readonly List<string> MissingMethods = new List<string>();

            public bool HasMissing => MissingAssemblies.Count > 0 || MissingTypes.Count > 0 || MissingFields.Count > 0 || MissingMethods.Count > 0;

            public void HandleUnityLog(string condition, string stackTrace, LogType type)
            {
                if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert)
                {
                    return;
                }

                AddIfPrefix(condition, "Missing AOT Assembly: ", MissingAssemblies);
                AddIfPrefix(condition, "Missing Type: ", MissingTypes);
                AddIfPrefix(condition, "Missing Field: ", MissingFields);
                AddIfPrefix(condition, "Missing Method: ", MissingMethods);
            }

            private static void AddIfPrefix(string value, string prefix, List<string> target)
            {
                if (!string.IsNullOrEmpty(value) && value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    target.Add(value.Substring(prefix.Length).Trim());
                }
            }
        }
    }
}
