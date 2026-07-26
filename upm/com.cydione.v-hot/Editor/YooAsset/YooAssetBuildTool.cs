using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using VHot.Editor.Core;
using VHot.Editor.HybridCLR;
using UnityEditor;
using UnityEngine;

namespace VHot.Editor.YooAsset
{
    /// <summary>
    /// 通过反射封装 YooAsset 官方 Editor 构建流程，负责配置 Collector、构建前校验、SBP 打包和 Manifest 产物回传。
    /// </summary>
    public static class YooAssetBuildTool
    {
        private const string DefaultPackageName = "DefaultPackage";
        private const string DefaultBuildMode = "IncrementalBuild";
        private const string DefaultBuildPipeline = "ScriptableBuildPipeline";
        private const string DefaultFileNameStyle = "HashName";
        private const string DefaultHotfixRoot = "Assets/YooAssetBytes";
        private const string DefaultGameContentRoot = "Assets/Game/Content";
        private const string DefaultGroupName = "VHotHotfixContent";

        public static BridgeResponse ConfigureProject(
            string packageName,
            string hotfixRoot,
            string gameContentRoot,
            bool includeGameContent,
            bool forceSave)
        {
            try
            {
                BridgeResponse environment = EnsureYooAssetEditorReady();
                if (!environment.success)
                {
                    return environment;
                }

                string resolvedPackageName = ResolvePackageName(packageName);
                string resolvedHotfixRoot = NormalizeAssetPath(string.IsNullOrWhiteSpace(hotfixRoot) ? DefaultHotfixRoot : hotfixRoot);
                string resolvedGameContentRoot = NormalizeAssetPath(string.IsNullOrWhiteSpace(gameContentRoot) ? DefaultGameContentRoot : gameContentRoot);

                Directory.CreateDirectory(NormalizeFilePath(resolvedHotfixRoot));
                Directory.CreateDirectory(NormalizeFilePath(Path.Combine(resolvedHotfixRoot, "HotUpdateDlls").Replace('\\', '/')));
                Directory.CreateDirectory(NormalizeFilePath(Path.Combine(resolvedHotfixRoot, "AOTMetadata").Replace('\\', '/')));
                if (includeGameContent)
                {
                    Directory.CreateDirectory(NormalizeFilePath(resolvedGameContentRoot));
                }

                AssetDatabase.Refresh();

                CollectorSummary summary = EnsureYooAssetCollectorPackage(
                    resolvedPackageName,
                    resolvedHotfixRoot,
                    resolvedGameContentRoot,
                    includeGameContent,
                    forceSave);

                string data = "{"
                    + BridgeJson.Property("packageName", BridgeJson.String(resolvedPackageName))
                    + "," + BridgeJson.Property("hotfixRoot", BridgeJson.String(resolvedHotfixRoot))
                    + "," + BridgeJson.Property("gameContentRoot", BridgeJson.String(resolvedGameContentRoot))
                    + "," + BridgeJson.Property("includeGameContent", includeGameContent ? "true" : "false")
                    + "," + BridgeJson.Property("collectorSummary", summary.ToJson())
                    + "}";

                return BridgeResponse.Ok("YooAsset project configured.", data);
            }
            catch (Exception ex)
            {
                return BridgeResponse.Fail("YooAsset configure failed: " + ex.Message);
            }
        }

        public static BridgeResponse ValidateProject(
            string packageName,
            string buildOutputRoot,
            string streamingAssetsRoot,
            string hotfixRoot,
            bool requireHotfixBytes,
            bool requireAotMetadataBytes,
            bool requireManifestHash)
        {
            try
            {
                string resolvedPackageName = ResolvePackageName(packageName);
                string resolvedHotfixRoot = NormalizeAssetPath(string.IsNullOrWhiteSpace(hotfixRoot) ? DefaultHotfixRoot : hotfixRoot);
                string resolvedBuildOutputRoot = ResolveBuildOutputRoot(buildOutputRoot);
                string resolvedStreamingAssetsRoot = ResolveStreamingAssetsRoot(streamingAssetsRoot);

                bool sbpFound = FindType("YooAsset.Editor.ScriptableBuildPipeline") != null;
                bool builderFound = FindType("YooAsset.Editor.AssetBundleBuilder") != null;
                bool collectorDataFound = FindType("YooAsset.Editor.BundleCollectorSettingData") != null;
                bool settingsFound = FindYooAssetSettingsType() != null;
                bool hotfixRootExists = AssetDatabase.IsValidFolder(resolvedHotfixRoot) || Directory.Exists(resolvedHotfixRoot);
                bool streamingRootExists = Directory.Exists(resolvedStreamingAssetsRoot) || AssetDatabase.IsValidFolder(ToAssetPath(resolvedStreamingAssetsRoot));
                int hotfixBytes = CountBytes(Path.Combine(resolvedHotfixRoot, "HotUpdateDlls"));
                int aotMetadataBytes = CountBytes(Path.Combine(resolvedHotfixRoot, "AOTMetadata"));
                CollectorSummary collectorSummary = ReadCollectorSummary(resolvedPackageName);
                ManifestSummary manifest = FindManifestSummary(resolvedBuildOutputRoot, resolvedPackageName, string.Empty);
                string buildinShaderBundleName = ReadBuildinShaderBundleName();

                var errors = new List<string>();
                if (!sbpFound)
                {
                    errors.Add("YooAsset ScriptableBuildPipeline type was not found.");
                }

                if (!collectorDataFound)
                {
                    errors.Add("YooAsset BundleCollectorSettingData type was not found.");
                }

                if (!hotfixRootExists)
                {
                    errors.Add("Hotfix resource root does not exist: " + resolvedHotfixRoot);
                }

                if (requireHotfixBytes && hotfixBytes <= 0)
                {
                    errors.Add("No hotfix .bytes files were found under HotUpdateDlls.");
                }

                if (requireAotMetadataBytes && aotMetadataBytes <= 0)
                {
                    errors.Add("No AOT metadata .bytes files were found under AOTMetadata.");
                }

                if (requireManifestHash && !manifest.HasManifestHash)
                {
                    errors.Add("YooAsset manifest hash was not found in build output.");
                }

                string data = "{"
                    + BridgeJson.Property("packageName", BridgeJson.String(resolvedPackageName))
                    + "," + BridgeJson.Property("scriptableBuildPipelineFound", sbpFound ? "true" : "false")
                    + "," + BridgeJson.Property("assetBundleBuilderFound", builderFound ? "true" : "false")
                    + "," + BridgeJson.Property("collectorSettingDataFound", collectorDataFound ? "true" : "false")
                    + "," + BridgeJson.Property("globalSettingsTypeFound", settingsFound ? "true" : "false")
                    + "," + BridgeJson.Property("buildinShaderBundleName", BridgeJson.String(buildinShaderBundleName))
                    + "," + BridgeJson.Property("buildOutputRoot", BridgeJson.String(resolvedBuildOutputRoot))
                    + "," + BridgeJson.Property("streamingAssetsRoot", BridgeJson.String(resolvedStreamingAssetsRoot))
                    + "," + BridgeJson.Property("streamingAssetsRootExists", streamingRootExists ? "true" : "false")
                    + "," + BridgeJson.Property("hotfixRoot", BridgeJson.String(resolvedHotfixRoot))
                    + "," + BridgeJson.Property("hotfixByteFileCount", hotfixBytes.ToString())
                    + "," + BridgeJson.Property("aotMetadataByteFileCount", aotMetadataBytes.ToString())
                    + "," + BridgeJson.Property("collectorSummary", collectorSummary.ToJson())
                    + "," + BridgeJson.Property("manifestSummary", manifest.ToJson())
                    + "," + BridgeJson.Property("errors", StringArrayJson(errors))
                    + "}";

                return errors.Count == 0
                    ? BridgeResponse.Ok("YooAsset project validation passed.", data)
                    : BridgeResponse.Fail("YooAsset project validation failed.", data);
            }
            catch (Exception ex)
            {
                return BridgeResponse.Fail("YooAsset validate failed: " + ex.Message);
            }
        }

        public static BridgeResponse CheckAndCollectHotfixResources()
        {
            BridgeResponse configure = ConfigureProject(DefaultPackageName, DefaultHotfixRoot, DefaultGameContentRoot, true, true);
            if (!configure.success)
            {
                return configure;
            }

            return ValidateProject(DefaultPackageName, string.Empty, string.Empty, DefaultHotfixRoot, false, false, false);
        }

        public static BridgeResponse BuildPatch(
            string packageName,
            string packageVersion,
            string buildMode,
            string buildOutputRoot = "",
            string streamingAssetsRoot = "",
            string buildPipeline = DefaultBuildPipeline,
            string fileNameStyle = DefaultFileNameStyle,
            bool verifyBuildingResult = true,
            bool clearBuildCacheFiles = false,
            bool ensureCollectors = true,
            bool validateBeforeBuild = true,
            bool requireManifestHash = true)
        {
            try
            {
                BridgeResponse hybridClrValidation = HybridCLRCompileTool.ValidateHotfixAgainstAotMetadata(string.Empty, string.Empty, true);
                if (!hybridClrValidation.success)
                {
                    return BridgeResponse.Fail("YooAsset build blocked by HybridCLR missing metadata validation: " + hybridClrValidation.message, hybridClrValidation.dataJson);
                }

                string resolvedPackageName = ResolvePackageName(packageName);
                string resolvedPackageVersion = string.IsNullOrWhiteSpace(packageVersion) ? DateTime.UtcNow.ToString("yyyyMMddHHmmss") : packageVersion;
                string resolvedBuildMode = string.IsNullOrWhiteSpace(buildMode) ? DefaultBuildMode : buildMode;
                string resolvedBuildPipeline = string.IsNullOrWhiteSpace(buildPipeline) ? DefaultBuildPipeline : buildPipeline;
                string resolvedFileNameStyle = string.IsNullOrWhiteSpace(fileNameStyle) ? DefaultFileNameStyle : fileNameStyle;
                string resolvedBuildOutputRoot = ResolveBuildOutputRoot(buildOutputRoot);
                string resolvedStreamingAssetsRoot = ResolveStreamingAssetsRoot(streamingAssetsRoot);

                CollectorSummary collectorSummary = CollectorSummary.Empty(resolvedPackageName);
                if (ensureCollectors)
                {
                    BridgeResponse configure = ConfigureProject(resolvedPackageName, DefaultHotfixRoot, DefaultGameContentRoot, true, true);
                    if (!configure.success)
                    {
                        return configure;
                    }

                    collectorSummary = ReadCollectorSummary(resolvedPackageName);
                }

                if (validateBeforeBuild)
                {
                    BridgeResponse validation = ValidateProject(resolvedPackageName, resolvedBuildOutputRoot, resolvedStreamingAssetsRoot, DefaultHotfixRoot, true, true, false);
                    if (!validation.success)
                    {
                        return validation;
                    }
                }

                Type parameterType = FindType("YooAsset.Editor.ScriptableBuildParameters");
                Type builderType = FindType("YooAsset.Editor.AssetBundleBuilder");
                Type pipelineType = FindType("YooAsset.Editor.ScriptableBuildPipeline");
                if (parameterType == null || (builderType == null && pipelineType == null))
                {
                    return BridgeResponse.Fail("YooAsset ScriptableBuildParameters or ScriptableBuildPipeline types were not found.");
                }

                object parameters = Activator.CreateInstance(parameterType);
                SetMember(parameters, "BuildOutputRoot", resolvedBuildOutputRoot);
                SetMemberIfExists(parameters, "BuildinFileRoot", resolvedStreamingAssetsRoot);
                SetMemberIfExists(parameters, "BundledFileRoot", resolvedStreamingAssetsRoot);
                SetBuildPipeline(parameters, resolvedBuildPipeline);
                SetMemberIfExists(parameters, "BuildBundleType", GetBundleTypeValue(resolvedBuildMode));
                SetMember(parameters, "BuildTarget", EditorUserBuildSettings.activeBuildTarget);
                SetMemberIfExists(parameters, "BuildMode", ParseEnumIfExists("YooAsset.Editor.EBuildMode", resolvedBuildMode));
                SetMemberIfExists(parameters, "ClearBuildCacheFiles", clearBuildCacheFiles || string.Equals(resolvedBuildMode, "ForceRebuild", StringComparison.OrdinalIgnoreCase));
                SetMember(parameters, "PackageName", resolvedPackageName);
                SetMember(parameters, "PackageVersion", resolvedPackageVersion);
                SetMember(parameters, "FileNameStyle", ParseEnumWithFallback("YooAsset.Editor.EFileNameStyle", "YooAsset.EFileNameStyle", resolvedFileNameStyle));
                SetMemberIfExists(parameters, "BuildinFileCopyOption", ParseEnumIfExists("YooAsset.Editor.EBuildinFileCopyOption", "None"));
                SetMemberIfExists(parameters, "BuildinFileCopyParams", string.Empty);
                SetMemberIfExists(parameters, "BundledCopyOption", ParseEnumIfExists("YooAsset.Editor.EBundledCopyOption", "None"));
                SetMemberIfExists(parameters, "BundledCopyParams", string.Empty);
                SetMemberIfExists(parameters, "EnableSharePackRule", true);
                SetMemberIfExists(parameters, "VerifyBuildingResult", verifyBuildingResult);

                object result = RunYooAssetBuilder(builderType, pipelineType, parameters);
                bool success = Convert.ToBoolean(GetMember(result, "Success") ?? false);
                string outputDirectory = Convert.ToString(GetMember(result, "OutputPackageDirectory") ?? string.Empty);
                string failedInfo = Convert.ToString(GetMember(result, "FailedInfo") ?? GetMember(result, "ErrorInfo") ?? string.Empty);
                string expectedOutputDirectory = NormalizeFilePath(Path.Combine(
                    resolvedBuildOutputRoot,
                    EditorUserBuildSettings.activeBuildTarget.ToString(),
                    resolvedPackageName,
                    resolvedPackageVersion));
                if (!success
                    && string.IsNullOrWhiteSpace(outputDirectory)
                    && Directory.Exists(expectedOutputDirectory)
                    && failedInfo.IndexOf("Package output directory exists", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    outputDirectory = expectedOutputDirectory;
                    failedInfo = string.Empty;
                    success = true;
                }

                TryCreateBuiltinCatalog(resolvedPackageName, outputDirectory);
                ManifestSummary manifest = FindManifestSummary(resolvedBuildOutputRoot, resolvedPackageName, outputDirectory);
                string buildReportPath = FindNewestFile(resolvedBuildOutputRoot, "*.json", "Report") ?? FindNewestFile(resolvedBuildOutputRoot, "*.report", string.Empty);

                string data = "{"
                    + BridgeJson.Property("packageName", BridgeJson.String(resolvedPackageName))
                    + "," + BridgeJson.Property("packageVersion", BridgeJson.String(resolvedPackageVersion))
                    + "," + BridgeJson.Property("buildTarget", BridgeJson.String(EditorUserBuildSettings.activeBuildTarget.ToString()))
                    + "," + BridgeJson.Property("buildPipeline", BridgeJson.String(resolvedBuildPipeline))
                    + "," + BridgeJson.Property("buildMode", BridgeJson.String(resolvedBuildMode))
                    + "," + BridgeJson.Property("fileNameStyle", BridgeJson.String(resolvedFileNameStyle))
                    + "," + BridgeJson.Property("buildOutputRoot", BridgeJson.String(resolvedBuildOutputRoot))
                    + "," + BridgeJson.Property("streamingAssetsRoot", BridgeJson.String(resolvedStreamingAssetsRoot))
                    + "," + BridgeJson.Property("outputPackageDirectory", BridgeJson.String(outputDirectory))
                    + "," + BridgeJson.Property("manifestFile", BridgeJson.String(manifest.ManifestFile))
                    + "," + BridgeJson.Property("manifestHashFile", BridgeJson.String(manifest.HashFile))
                    + "," + BridgeJson.Property("manifestHash", BridgeJson.String(manifest.ManifestHash))
                    + "," + BridgeJson.Property("buildReportPath", BridgeJson.String(buildReportPath ?? string.Empty))
                    + "," + BridgeJson.Property("failedInfo", BridgeJson.String(failedInfo))
                    + "," + BridgeJson.Property("collectorSummary", collectorSummary.ToJson())
                    + "}";

                AssetDatabase.Refresh();
                if (!success)
                {
                    return BridgeResponse.Fail("YooAsset patch build failed.", data);
                }

                if (requireManifestHash && !manifest.HasManifestHash)
                {
                    return BridgeResponse.Fail("YooAsset patch build completed but manifest hash was not found.", data);
                }

                if (string.IsNullOrWhiteSpace(manifest.ManifestFile))
                {
                    return BridgeResponse.Fail("YooAsset patch build completed but the package manifest file was not found.", data);
                }

                return BridgeResponse.Ok("YooAsset patch build completed.", data);
            }
            catch (Exception ex)
            {
                Exception realException = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                return BridgeResponse.Fail("YooAsset build failed: " + realException.Message);
            }
        }

        private static BridgeResponse EnsureYooAssetEditorReady()
        {
            bool builderFound = FindType("YooAsset.Editor.AssetBundleBuilder") != null;
            bool sbpFound = FindType("YooAsset.Editor.ScriptableBuildPipeline") != null;
            bool collectorDataFound = FindType("YooAsset.Editor.BundleCollectorSettingData") != null;
            string data = "{"
                + BridgeJson.Property("assetBundleBuilderFound", builderFound ? "true" : "false")
                + "," + BridgeJson.Property("scriptableBuildPipelineFound", sbpFound ? "true" : "false")
                + "," + BridgeJson.Property("collectorSettingDataFound", collectorDataFound ? "true" : "false")
                + "}";

            return sbpFound && collectorDataFound
                ? BridgeResponse.Ok("YooAsset editor assemblies are ready.", data)
                : BridgeResponse.Fail("YooAsset editor assemblies were not found. Install com.tuyoogame.yooasset first.", data);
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

        private static object RunYooAssetBuilder(Type builderType, Type pipelineType, object parameters)
        {
            if (pipelineType != null)
            {
                object pipeline = Activator.CreateInstance(pipelineType);
                MethodInfo pipelineRun = pipelineType.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                    .FirstOrDefault(method => method.Name == "Run" && method.GetParameters().Length == 2);
                if (pipelineRun != null)
                {
                    return pipelineRun.Invoke(pipeline, new[] { parameters, (object)false });
                }
            }

            if (builderType == null)
            {
                throw new MissingMethodException("YooAsset ScriptableBuildPipeline type was not found.");
            }

            object builder = Activator.CreateInstance(builderType);
            MethodInfo builderRun = builderType.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .FirstOrDefault(method => method.Name == "Run" && method.GetParameters().Length == 1);
            if (builderRun == null)
            {
                throw new MissingMethodException("YooAsset build Run method was not found.");
            }

            return builderRun.Invoke(builder, new[] { parameters });
        }

        private static void TryCreateBuiltinCatalog(string packageName, string outputDirectory)
        {
            if (string.IsNullOrWhiteSpace(packageName) || string.IsNullOrWhiteSpace(outputDirectory))
            {
                return;
            }

            Type helperType = FindType("YooAsset.BuiltinCatalogHelper");
            MethodInfo createFile = helperType?.GetMethod("CreateFile", BindingFlags.Public | BindingFlags.Static);
            if (createFile == null)
            {
                return;
            }

            createFile.Invoke(null, new object[] { null, packageName, outputDirectory });
        }

        private static string InvokeStaticString(string typeName, string methodName, string fallback)
        {
            Type type = FindType(typeName);
            MethodInfo method = type?.GetMethod(methodName, BindingFlags.Public | BindingFlags.Static);
            return method == null ? fallback : Convert.ToString(method.Invoke(null, null));
        }

        private static string ResolveBuildOutputRoot(string buildOutputRoot)
        {
            string fallback = "BuildOutput";
            string value = string.IsNullOrWhiteSpace(buildOutputRoot)
                ? FirstNonEmpty(
                    InvokeStaticString("YooAsset.Editor.BundleBuilderHelper", "GetDefaultBuildOutputRoot", string.Empty),
                    InvokeStaticString("YooAsset.Editor.AssetBundleBuilderHelper", "GetDefaultBuildOutputRoot", string.Empty),
                    fallback)
                : buildOutputRoot;
            return NormalizeFilePath(value);
        }

        private static string ResolveStreamingAssetsRoot(string streamingAssetsRoot)
        {
            string fallback = "Assets/StreamingAssets";
            string value = string.IsNullOrWhiteSpace(streamingAssetsRoot)
                ? FirstNonEmpty(
                    InvokeStaticString("YooAsset.Editor.BundleBuilderHelper", "GetStreamingAssetsRoot", string.Empty),
                    InvokeStaticString("YooAsset.Editor.AssetBundleBuilderHelper", "GetStreamingAssetsRoot", string.Empty),
                    fallback)
                : streamingAssetsRoot;
            return NormalizeFilePath(value);
        }

        private static string FirstNonEmpty(params string[] values)
        {
            foreach (string value in values ?? Array.Empty<string>())
            {
                if (!string.IsNullOrWhiteSpace(value))
                {
                    return value;
                }
            }

            return string.Empty;
        }

        private static void SetBuildPipeline(object parameters, string pipelineName)
        {
            MemberInfo member = FindWritableMember(parameters, "BuildPipeline");
            if (member == null)
            {
                return;
            }

            Type valueType = MemberValueType(member);
            if (valueType != null && valueType.IsEnum)
            {
                SetMember(parameters, "BuildPipeline", Enum.Parse(valueType, pipelineName));
                return;
            }

            SetMember(parameters, "BuildPipeline", pipelineName);
        }

        private static object ParseEnumIfExists(string typeName, string name)
        {
            Type type = FindType(typeName);
            return type == null || string.IsNullOrWhiteSpace(name) ? null : Enum.Parse(type, name);
        }

        private static object ParseEnumWithFallback(string primaryTypeName, string fallbackTypeName, string name)
        {
            Type type = FindType(primaryTypeName) ?? FindType(fallbackTypeName);
            if (type == null)
            {
                throw new TypeLoadException(primaryTypeName + " or " + fallbackTypeName + " was not found.");
            }

            return Enum.Parse(type, name);
        }

        private static int GetBundleTypeValue(string buildMode)
        {
            Type type = FindType("YooAsset.EBundleType") ?? FindType("YooAsset.Editor.EBundleType");
            if (type == null)
            {
                return 1;
            }

            string mode = string.IsNullOrWhiteSpace(buildMode) ? string.Empty : buildMode;
            string name = mode == "SimulateBuild" ? "VirtualAssetBundle" : "AssetBundle";
            return Convert.ToInt32(Enum.Parse(type, name));
        }

        private static void SetMemberIfExists(object target, string name, object value)
        {
            if (value != null && HasMember(target, name))
            {
                SetMember(target, name, value);
            }
        }

        private static bool HasMember(object target, string name)
        {
            return FindWritableMember(target, name) != null;
        }

        private static MemberInfo FindWritableMember(object target, string name)
        {
            Type type = target.GetType();
            FieldInfo field = type.GetField(name, BindingFlags.Public | BindingFlags.Instance);
            if (field != null)
            {
                return field;
            }

            PropertyInfo property = type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
            return property != null && property.CanWrite ? property : null;
        }

        private static Type MemberValueType(MemberInfo member)
        {
            FieldInfo field = member as FieldInfo;
            if (field != null)
            {
                return field.FieldType;
            }

            PropertyInfo property = member as PropertyInfo;
            return property?.PropertyType;
        }

        private static void SetMember(object target, string name, object value)
        {
            Type type = target.GetType();
            FieldInfo field = type.GetField(name, BindingFlags.Public | BindingFlags.Instance);
            if (field != null)
            {
                field.SetValue(target, value);
                return;
            }

            PropertyInfo property = type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
            if (property != null)
            {
                property.SetValue(target, value);
                return;
            }

            throw new MissingMemberException(type.FullName, name);
        }

        private static object GetMember(object target, string name)
        {
            if (target == null)
            {
                return null;
            }

            Type type = target.GetType();
            FieldInfo field = type.GetField(name, BindingFlags.Public | BindingFlags.Instance);
            if (field != null)
            {
                return field.GetValue(target);
            }

            PropertyInfo property = type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
            return property?.GetValue(target);
        }

        private static CollectorSummary EnsureYooAssetCollectorPackage(
            string packageName,
            string hotfixRoot,
            string gameContentRoot,
            bool includeGameContent,
            bool forceSave)
        {
            Type settingDataType = FindType("YooAsset.Editor.BundleCollectorSettingData");
            Type collectorType = FindType("YooAsset.Editor.BundleCollector");
            if (settingDataType == null || collectorType == null)
            {
                return CollectorSummary.Empty(packageName);
            }

            object setting = settingDataType.GetProperty("Setting", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
            if (setting == null)
            {
                return CollectorSummary.Empty(packageName);
            }

            object package = FindListItem(GetMember(setting, "Packages") as IEnumerable, "PackageName", packageName);
            if (package == null)
            {
                package = settingDataType.GetMethod("CreatePackage", BindingFlags.Public | BindingFlags.Static)?.Invoke(null, new object[] { packageName });
            }

            SetMemberIfExists(package, "EnableAddressable", true);
            SetMemberIfExists(package, "SupportExtensionless", true);

            string[] expectedCollectorPaths = BuildExpectedCollectorPaths(hotfixRoot, gameContentRoot, includeGameContent);
            PruneManagedBridgeGroups(package);
            object group = FindListItem(GetMember(package, "Groups") as IEnumerable, "GroupName", DefaultGroupName);
            if (group == null)
            {
                group = settingDataType.GetMethod("CreateGroup", BindingFlags.Public | BindingFlags.Static)?.Invoke(null, new[] { package, (object)DefaultGroupName });
            }

            PruneCollectors(group, expectedCollectorPaths);
            EnsureCollector(settingDataType, collectorType, group, Path.Combine(hotfixRoot, "HotUpdateDlls").Replace('\\', '/'), "hotfix,dll");
            EnsureCollector(settingDataType, collectorType, group, Path.Combine(hotfixRoot, "AOTMetadata").Replace('\\', '/'), "aot,metadata");
            if (includeGameContent)
            {
                EnsureCollector(settingDataType, collectorType, group, gameContentRoot, "content");
            }

            if (forceSave)
            {
                settingDataType.GetMethod("SaveFile", BindingFlags.Public | BindingFlags.Static)?.Invoke(null, null);
                AssetDatabase.Refresh();
            }

            return ReadCollectorSummary(packageName);
        }

        private static CollectorSummary ReadCollectorSummary(string packageName)
        {
            Type settingDataType = FindType("YooAsset.Editor.BundleCollectorSettingData");
            if (settingDataType == null)
            {
                return CollectorSummary.Empty(packageName);
            }

            object setting = settingDataType.GetProperty("Setting", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
            object package = FindListItem(GetMember(setting, "Packages") as IEnumerable, "PackageName", packageName);
            var collectors = new List<string>();
            var groups = new List<string>();
            if (package != null)
            {
                foreach (object group in GetMember(package, "Groups") as IEnumerable ?? Array.Empty<object>())
                {
                    string groupName = Convert.ToString(GetMember(group, "GroupName"));
                    groups.Add(groupName);
                    foreach (object collector in GetMember(group, "Collectors") as IEnumerable ?? Array.Empty<object>())
                    {
                        collectors.Add(Convert.ToString(GetMember(collector, "CollectPath")));
                    }
                }
            }

            return new CollectorSummary(packageName, groups, collectors);
        }

        private static void EnsureCollector(Type settingDataType, Type collectorType, object group, string collectPath, string tags)
        {
            string normalizedPath = NormalizeAssetPath(collectPath);
            if (group == null || !AssetDatabase.IsValidFolder(normalizedPath))
            {
                return;
            }

            IEnumerable collectors = GetMember(group, "Collectors") as IEnumerable;
            if (FindListItem(collectors, "CollectPath", normalizedPath) != null)
            {
                return;
            }

            object collector = Activator.CreateInstance(collectorType);
            SetMember(collector, "CollectPath", normalizedPath);
            SetMember(collector, "CollectorGUID", AssetDatabase.AssetPathToGUID(normalizedPath));
            SetMember(collector, "AddressRuleName", "AddressByFileName");
            SetMember(collector, "PackRuleName", "PackDirectory");
            SetMember(collector, "FilterRuleName", "CollectAll");
            SetMember(collector, "AssetTags", tags);
            SetMemberIfExists(collector, "CollectorType", ParseEnumWithFallback("YooAsset.Editor.ECollectorType", "YooAsset.ECollectorType", "MainAssetCollector"));
            settingDataType.GetMethod("CreateCollector", BindingFlags.Public | BindingFlags.Static)?.Invoke(null, new[] { group, collector });
        }

        private static string[] BuildExpectedCollectorPaths(string hotfixRoot, string gameContentRoot, bool includeGameContent)
        {
            var paths = new List<string>
            {
                NormalizeAssetPath(Path.Combine(hotfixRoot, "HotUpdateDlls").Replace('\\', '/')),
                NormalizeAssetPath(Path.Combine(hotfixRoot, "AOTMetadata").Replace('\\', '/'))
            };

            if (includeGameContent)
            {
                paths.Add(NormalizeAssetPath(gameContentRoot));
            }

            return paths.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }

        private static void PruneManagedBridgeGroups(object package)
        {
            IList groups = GetMember(package, "Groups") as IList;
            if (groups == null)
            {
                return;
            }

            for (int i = groups.Count - 1; i >= 0; i--)
            {
                object group = groups[i];
                string groupName = Convert.ToString(GetMember(group, "GroupName"));
                if (groupName.StartsWith("VHot", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(groupName, DefaultGroupName, StringComparison.OrdinalIgnoreCase))
                {
                    groups.RemoveAt(i);
                }
            }
        }

        private static void PruneCollectors(object group, string[] expectedCollectorPaths)
        {
            IList collectors = GetMember(group, "Collectors") as IList;
            if (collectors == null)
            {
                return;
            }

            var expected = new HashSet<string>(expectedCollectorPaths, StringComparer.OrdinalIgnoreCase);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = collectors.Count - 1; i >= 0; i--)
            {
                object collector = collectors[i];
                string path = NormalizeAssetPath(Convert.ToString(GetMember(collector, "CollectPath")));
                if (!expected.Contains(path) || !seen.Add(path))
                {
                    collectors.RemoveAt(i);
                }
            }
        }

        private static object FindListItem(IEnumerable values, string memberName, string expectedValue)
        {
            if (values == null)
            {
                return null;
            }

            foreach (object value in values)
            {
                if (string.Equals(Convert.ToString(GetMember(value, memberName)), expectedValue, StringComparison.OrdinalIgnoreCase))
                {
                    return value;
                }
            }

            return null;
        }

        private static ManifestSummary FindManifestSummary(string buildOutputRoot, string packageName, string preferredOutputDirectory)
        {
            var searchRoots = new List<string>();
            if (!string.IsNullOrWhiteSpace(preferredOutputDirectory))
            {
                searchRoots.Add(NormalizeFilePath(preferredOutputDirectory));
            }

            if (!string.IsNullOrWhiteSpace(buildOutputRoot))
            {
                searchRoots.Add(NormalizeFilePath(buildOutputRoot));
            }

            searchRoots = searchRoots.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            foreach (string root in searchRoots)
            {
                // YooAsset 3.x 使用 PackageName_Version.bytes，旧版本可能仍在文件名中包含 Manifest。
                string manifest = FindNewestFile(root, "*" + packageName + "*.bytes", "Manifest")
                    ?? FindNewestFile(root, packageName + "_*.bytes", string.Empty)
                    ?? FindNewestFile(root, packageName + ".bytes", string.Empty)
                    ?? FindNewestFile(root, "*" + packageName + "*.json", "Manifest")
                    ?? FindNewestFile(root, "*PackageManifest*", string.Empty);
                string hashFile = FindNewestFile(root, "*" + packageName + "*.hash", string.Empty)
                    ?? FindNewestFile(root, "*Manifest*.hash", string.Empty);
                string hash = ReadManifestHash(hashFile, manifest);
                if (!string.IsNullOrWhiteSpace(manifest) || !string.IsNullOrWhiteSpace(hash))
                {
                    return new ManifestSummary(manifest ?? string.Empty, hashFile ?? string.Empty, hash);
                }
            }

            return ManifestSummary.Empty;
        }

        private static string FindNewestFile(string root, string searchPattern, string requiredNamePart)
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
            {
                return null;
            }

            return Directory.GetFiles(root, searchPattern, SearchOption.AllDirectories)
                .Where(path => string.IsNullOrWhiteSpace(requiredNamePart) || Path.GetFileName(path).IndexOf(requiredNamePart, StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .Select(path => path.Replace('\\', '/'))
                .FirstOrDefault();
        }

        private static string ReadManifestHash(string hashFile, string manifestFile)
        {
            if (!string.IsNullOrWhiteSpace(hashFile) && File.Exists(hashFile))
            {
                return File.ReadAllText(hashFile).Trim();
            }

            if (string.IsNullOrWhiteSpace(manifestFile) || !File.Exists(manifestFile))
            {
                return string.Empty;
            }

            using (FileStream stream = File.OpenRead(manifestFile))
            using (SHA256 sha256 = SHA256.Create())
            {
                return BitConverter.ToString(sha256.ComputeHash(stream)).Replace("-", string.Empty).ToLowerInvariant();
            }
        }

        private static string ReadBuildinShaderBundleName()
        {
            Type settingsType = FindYooAssetSettingsType();
            if (settingsType == null)
            {
                return string.Empty;
            }

            object settings = settingsType.GetProperty("Setting", BindingFlags.Public | BindingFlags.Static)?.GetValue(null)
                ?? settingsType.GetProperty("Settings", BindingFlags.Public | BindingFlags.Static)?.GetValue(null)
                ?? settingsType.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
            if (settings == null)
            {
                return string.Empty;
            }

            return Convert.ToString(GetMember(settings, "BuildinShadersBundleName") ?? GetMember(settings, "buildinShadersBundleName") ?? string.Empty);
        }

        private static Type FindYooAssetSettingsType()
        {
            return FindType("YooAsset.Editor.YooAssetSettingsData")
                ?? FindType("YooAsset.Editor.YooAssetSettings")
                ?? FindType("YooAsset.Editor.YooAssetSettingData");
        }

        private static int CountBytes(string root)
        {
            string normalized = NormalizeFilePath(root);
            return Directory.Exists(normalized)
                ? Directory.GetFiles(normalized, "*.bytes", SearchOption.AllDirectories).Length
                : 0;
        }

        private static string ResolvePackageName(string packageName)
        {
            return string.IsNullOrWhiteSpace(packageName) ? DefaultPackageName : packageName;
        }

        private static string NormalizeAssetPath(string path)
        {
            return path.Replace('\\', '/').TrimEnd('/');
        }

        private static string NormalizeFilePath(string path)
        {
            string normalized = NormalizeAssetPath(path);
            if (normalized.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
            {
                return Path.Combine(VHotProject.ProjectPath, normalized).Replace('\\', '/');
            }

            return Path.GetFullPath(normalized).Replace('\\', '/');
        }

        private static string ToAssetPath(string path)
        {
            string full = NormalizeFilePath(path);
            string project = VHotProject.ProjectPath.Replace('\\', '/').TrimEnd('/');
            return full.StartsWith(project, StringComparison.OrdinalIgnoreCase)
                ? full.Substring(project.Length).TrimStart('/')
                : full;
        }

        private static string StringArrayJson(IEnumerable<string> values)
        {
            return "[" + string.Join(",", values.Select(BridgeJson.String)) + "]";
        }

        private sealed class CollectorSummary
        {
            private readonly string packageName;
            private readonly IReadOnlyList<string> groups;
            private readonly IReadOnlyList<string> collectors;

            public CollectorSummary(string packageName, IReadOnlyList<string> groups, IReadOnlyList<string> collectors)
            {
                this.packageName = packageName;
                this.groups = groups ?? Array.Empty<string>();
                this.collectors = collectors ?? Array.Empty<string>();
            }

            public static CollectorSummary Empty(string packageName)
            {
                return new CollectorSummary(packageName, Array.Empty<string>(), Array.Empty<string>());
            }

            public string ToJson()
            {
                return "{"
                    + BridgeJson.Property("packageName", BridgeJson.String(packageName))
                    + "," + BridgeJson.Property("groups", StringArrayJson(groups))
                    + "," + BridgeJson.Property("collectors", StringArrayJson(collectors))
                    + "," + BridgeJson.Property("collectorCount", collectors.Count.ToString())
                    + "}";
            }
        }

        private sealed class ManifestSummary
        {
            public static readonly ManifestSummary Empty = new ManifestSummary(string.Empty, string.Empty, string.Empty);

            public ManifestSummary(string manifestFile, string hashFile, string manifestHash)
            {
                ManifestFile = manifestFile ?? string.Empty;
                HashFile = hashFile ?? string.Empty;
                ManifestHash = manifestHash ?? string.Empty;
            }

            public string ManifestFile { get; }
            public string HashFile { get; }
            public string ManifestHash { get; }
            public bool HasManifestHash => !string.IsNullOrWhiteSpace(ManifestHash);

            public string ToJson()
            {
                return "{"
                    + BridgeJson.Property("manifestFile", BridgeJson.String(ManifestFile))
                    + "," + BridgeJson.Property("hashFile", BridgeJson.String(HashFile))
                    + "," + BridgeJson.Property("manifestHash", BridgeJson.String(ManifestHash))
                    + "," + BridgeJson.Property("hasManifestHash", HasManifestHash ? "true" : "false")
                    + "}";
            }
        }
    }
}
