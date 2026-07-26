using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using VHot.Editor.Core;
using UnityEditor;
using UnityEngine;

namespace VHot.Editor.VContainer
{
    /// <summary>
    /// 按 VContainer 官方安装与入门流程修复 asmdef、UniTask 集成符号，并校验 Scope/EntryPoint/Component 注入模板。
    /// </summary>
    public static class VContainerProjectConfigurator
    {
        private const string VContainerPackageName = "jp.hadashikick.vcontainer";
        private const string UniTaskIntegrationDefine = "VCONTAINER_UNITASK_INTEGRATION";

        public static BridgeResponse ConfigureProject(
            string rootFolder,
            string aotAssemblyName,
            string hotfixAssemblyName,
            bool enableUniTaskIntegration,
            bool includeComponentInjectionExample,
            bool enableSourceGeneratorCheck)
        {
            try
            {
                string root = NormalizeAssetPath(string.IsNullOrWhiteSpace(rootFolder) ? "Assets/Game" : rootFolder);
                string aotAssembly = string.IsNullOrWhiteSpace(aotAssemblyName) ? "Game.AOT" : aotAssemblyName;
                string hotfixAssembly = string.IsNullOrWhiteSpace(hotfixAssemblyName) ? "Game.Hotfix" : hotfixAssemblyName;
                string aotAsmdefPath = Path.Combine(root, "AOT", aotAssembly + ".asmdef").Replace('\\', '/');
                string hotfixAsmdefPath = Path.Combine(root, "Hotfix", hotfixAssembly + ".asmdef").Replace('\\', '/');

                AsmdefFile aotAsmdef = LoadOrCreateAsmdef(aotAsmdefPath, aotAssembly, "Game.AOT");
                AsmdefFile hotfixAsmdef = LoadOrCreateAsmdef(hotfixAsmdefPath, hotfixAssembly, "Game.Hotfix");

                EnsureReferences(aotAsmdef, new[] { "Game.Shared", "VContainer", "VContainer.Unity", "HybridCLR.Runtime", "YooAsset", "UniTask" });
                EnsureReferences(hotfixAsmdef, new[] { "Game.Shared", aotAssembly, "VContainer", "VContainer.Unity", "UniTask" });

                if (enableUniTaskIntegration)
                {
                    EnsureVersionDefine(aotAsmdef, VContainerPackageName, "1.15.0", UniTaskIntegrationDefine);
                    EnsureVersionDefine(hotfixAsmdef, VContainerPackageName, "1.15.0", UniTaskIntegrationDefine);
                }

                SaveAsmdef(aotAsmdefPath, aotAsmdef);
                SaveAsmdef(hotfixAsmdefPath, hotfixAsmdef);
                AssetDatabase.Refresh();

                bool vcontainerInstalled = IsVContainerDependencyConfigured();
                bool sourceGeneratorFound = enableSourceGeneratorCheck && Directory.GetFiles(VHotProject.ProjectPath, "VContainer.SourceGenerator.dll", SearchOption.AllDirectories).Length > 0;
                string data = "{"
                    + BridgeJson.Property("rootFolder", BridgeJson.String(root))
                    + "," + BridgeJson.Property("aotAsmdefPath", BridgeJson.String(aotAsmdefPath))
                    + "," + BridgeJson.Property("hotfixAsmdefPath", BridgeJson.String(hotfixAsmdefPath))
                    + "," + BridgeJson.Property("aotReferences", StringArrayJson(aotAsmdef.references))
                    + "," + BridgeJson.Property("hotfixReferences", StringArrayJson(hotfixAsmdef.references))
                    + "," + BridgeJson.Property("enableUniTaskIntegration", enableUniTaskIntegration ? "true" : "false")
                    + "," + BridgeJson.Property("includeComponentInjectionExample", includeComponentInjectionExample ? "true" : "false")
                    + "," + BridgeJson.Property("vcontainerPackageConfigured", vcontainerInstalled ? "true" : "false")
                    + "," + BridgeJson.Property("sourceGeneratorFound", sourceGeneratorFound ? "true" : "false")
                    + "}";

                return BridgeResponse.Ok("VContainer project configuration completed.", data);
            }
            catch (Exception ex)
            {
                return BridgeResponse.Fail("VContainer configure failed: " + ex.Message);
            }
        }

        public static BridgeResponse ValidateArchitecture(
            string rootFolder,
            string aotAssemblyName,
            string hotfixAssemblyName,
            bool failOnWarnings)
        {
            try
            {
                string root = NormalizeAssetPath(string.IsNullOrWhiteSpace(rootFolder) ? "Assets/Game" : rootFolder);
                string aotAssembly = string.IsNullOrWhiteSpace(aotAssemblyName) ? "Game.AOT" : aotAssemblyName;
                string hotfixAssembly = string.IsNullOrWhiteSpace(hotfixAssemblyName) ? "Game.Hotfix" : hotfixAssemblyName;
                string aotRoot = Path.Combine(root, "AOT").Replace('\\', '/');
                string hotfixRoot = Path.Combine(root, "Hotfix").Replace('\\', '/');
                string aotAsmdefPath = Path.Combine(aotRoot, aotAssembly + ".asmdef").Replace('\\', '/');
                string hotfixAsmdefPath = Path.Combine(hotfixRoot, hotfixAssembly + ".asmdef").Replace('\\', '/');

                var errors = new List<string>();
                var warnings = new List<string>();
                if (!IsVContainerDependencyConfigured())
                {
                    errors.Add("VContainer package dependency is missing from Packages/manifest.json.");
                }

                AsmdefFile aotAsmdef = LoadOrCreateAsmdef(aotAsmdefPath, aotAssembly, "Game.AOT");
                AsmdefFile hotfixAsmdef = LoadOrCreateAsmdef(hotfixAsmdefPath, hotfixAssembly, "Game.Hotfix");
                RequireReferences(aotAsmdef, new[] { "VContainer", "VContainer.Unity", "UniTask" }, errors, "AOT asmdef");
                RequireReferences(hotfixAsmdef, new[] { "VContainer", "VContainer.Unity", "UniTask", aotAssembly }, errors, "Hotfix asmdef");

                if (!HasVersionDefine(aotAsmdef, UniTaskIntegrationDefine) || !HasVersionDefine(hotfixAsmdef, UniTaskIntegrationDefine))
                {
                    warnings.Add("VCONTAINER_UNITASK_INTEGRATION version define is missing from one or more generated asmdefs.");
                }

                RequireFileContains(Path.Combine(aotRoot, "AOTGlobalScope.cs"), new[] { "LifetimeScope", "RegisterEntryPoint", "RegisterComponent" }, errors);
                RequireFileContains(Path.Combine(aotRoot, "AOTStartupEntryPoint.cs"), new[] { "IAsyncStartable", "UniTask" }, errors);
                RequireFileContains(Path.Combine(aotRoot, "VContainerBootstrapView.cs"), new[] { "[Inject]", "SetMessage" }, warnings);
                RequireFileContains(Path.Combine(aotRoot, "VContainerInstallerContract.cs"), new[] { "Lifetime.Singleton", "Lifetime.Scoped", "Lifetime.Transient" }, warnings);
                RequireFileContains(Path.Combine(hotfixRoot, "HotfixScope.cs"), new[] { "Lifetime.Singleton", "Lifetime.Scoped", "Lifetime.Transient", "RegisterEntryPoint" }, errors);
                RequireFileContains(Path.Combine(hotfixRoot, "HotfixBootstrapper.cs"), new[] { "IAsyncStartable", "UniTask" }, errors);

                string[] editorApiHits = Directory.Exists(root)
                    ? Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories)
                        .Where(path => !IsEditorRuntimeExempt(path))
                        .Where(path => File.ReadAllText(path).Contains("UnityEditor"))
                        .Select(path => path.Replace('\\', '/'))
                        .ToArray()
                    : Array.Empty<string>();
                if (editorApiHits.Length > 0)
                {
                    errors.Add("Generated runtime code contains UnityEditor API references.");
                }

                string data = "{"
                    + BridgeJson.Property("rootFolder", BridgeJson.String(root))
                    + "," + BridgeJson.Property("aotAsmdefPath", BridgeJson.String(aotAsmdefPath))
                    + "," + BridgeJson.Property("hotfixAsmdefPath", BridgeJson.String(hotfixAsmdefPath))
                    + "," + BridgeJson.Property("errors", StringArrayJson(errors))
                    + "," + BridgeJson.Property("warnings", StringArrayJson(warnings))
                    + "," + BridgeJson.Property("editorApiHits", StringArrayJson(editorApiHits))
                    + "," + BridgeJson.Property("singletonRegistered", ContainsAny(Path.Combine(hotfixRoot, "HotfixScope.cs"), "Lifetime.Singleton") ? "true" : "false")
                    + "," + BridgeJson.Property("scopedRegistered", ContainsAny(Path.Combine(hotfixRoot, "HotfixScope.cs"), "Lifetime.Scoped") ? "true" : "false")
                    + "," + BridgeJson.Property("transientRegistered", ContainsAny(Path.Combine(hotfixRoot, "HotfixScope.cs"), "Lifetime.Transient") ? "true" : "false")
                    + "}";

                bool failed = errors.Count > 0 || (failOnWarnings && warnings.Count > 0);
                return failed
                    ? BridgeResponse.Fail("VContainer architecture validation failed.", data)
                    : BridgeResponse.Ok("VContainer architecture validation passed.", data);
            }
            catch (Exception ex)
            {
                return BridgeResponse.Fail("VContainer validate failed: " + ex.Message);
            }
        }

        private static AsmdefFile LoadOrCreateAsmdef(string path, string name, string rootNamespace)
        {
            if (File.Exists(path))
            {
                try
                {
                    AsmdefFile loaded = JsonUtility.FromJson<AsmdefFile>(File.ReadAllText(path));
                    if (loaded != null)
                    {
                        loaded.name = string.IsNullOrWhiteSpace(loaded.name) ? name : loaded.name;
                        loaded.rootNamespace = string.IsNullOrWhiteSpace(loaded.rootNamespace) ? rootNamespace : loaded.rootNamespace;
                        loaded.references = loaded.references ?? Array.Empty<string>();
                        loaded.versionDefines = loaded.versionDefines ?? Array.Empty<AsmdefVersionDefine>();
                        return loaded;
                    }
                }
                catch (Exception)
                {
                    // 读取失败时改用最小 asmdef 模型，避免坏文件阻断修复流程。
                }
            }

            return new AsmdefFile
            {
                name = name,
                rootNamespace = rootNamespace,
                references = Array.Empty<string>(),
                includePlatforms = Array.Empty<string>(),
                excludePlatforms = Array.Empty<string>(),
                allowUnsafeCode = false,
                overrideReferences = false,
                precompiledReferences = Array.Empty<string>(),
                autoReferenced = true,
                defineConstraints = Array.Empty<string>(),
                versionDefines = Array.Empty<AsmdefVersionDefine>(),
                noEngineReferences = false
            };
        }

        private static void SaveAsmdef(string path, AsmdefFile asmdef)
        {
            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(path, JsonUtility.ToJson(asmdef, true));
        }

        private static void EnsureReferences(AsmdefFile asmdef, IEnumerable<string> references)
        {
            var set = new HashSet<string>(asmdef.references ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            foreach (string reference in references.Where(item => !string.IsNullOrWhiteSpace(item)))
            {
                set.Add(reference);
            }

            asmdef.references = set.OrderBy(item => item, StringComparer.OrdinalIgnoreCase).ToArray();
        }

        private static void EnsureVersionDefine(AsmdefFile asmdef, string name, string expression, string define)
        {
            var defines = new List<AsmdefVersionDefine>(asmdef.versionDefines ?? Array.Empty<AsmdefVersionDefine>());
            if (defines.Any(item => string.Equals(item.define, define, StringComparison.OrdinalIgnoreCase)))
            {
                asmdef.versionDefines = defines.ToArray();
                return;
            }

            defines.Add(new AsmdefVersionDefine { name = name, expression = expression, define = define });
            asmdef.versionDefines = defines.ToArray();
        }

        private static bool HasVersionDefine(AsmdefFile asmdef, string define)
        {
            return (asmdef.versionDefines ?? Array.Empty<AsmdefVersionDefine>())
                .Any(item => string.Equals(item.define, define, StringComparison.OrdinalIgnoreCase));
        }

        private static void RequireReferences(AsmdefFile asmdef, IEnumerable<string> references, ICollection<string> errors, string label)
        {
            var set = new HashSet<string>(asmdef.references ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            foreach (string reference in references)
            {
                if (!set.Contains(reference))
                {
                    errors.Add(label + " missing reference: " + reference);
                }
            }
        }

        private static void RequireFileContains(string path, IEnumerable<string> patterns, ICollection<string> problems)
        {
            if (!File.Exists(path))
            {
                problems.Add("Missing file: " + path.Replace('\\', '/'));
                return;
            }

            string text = File.ReadAllText(path);
            foreach (string pattern in patterns)
            {
                if (text.IndexOf(pattern, StringComparison.Ordinal) < 0)
                {
                    problems.Add(Path.GetFileName(path) + " missing pattern: " + pattern);
                }
            }
        }

        private static bool ContainsAny(string path, string pattern)
        {
            return File.Exists(path) && File.ReadAllText(path).IndexOf(pattern, StringComparison.Ordinal) >= 0;
        }

        private static bool IsEditorRuntimeExempt(string path)
        {
            string normalized = path.Replace('\\', '/');
            return normalized.IndexOf("/Editor/", StringComparison.OrdinalIgnoreCase) >= 0
                || normalized.EndsWith("/Editor.cs", StringComparison.OrdinalIgnoreCase)
                || normalized.EndsWith(".Editor.asmdef", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsVContainerDependencyConfigured()
        {
            string manifestPath = Path.Combine(VHotProject.ProjectPath, "Packages/manifest.json").Replace('\\', '/');
            if (!File.Exists(manifestPath))
            {
                return false;
            }

            string manifest = File.ReadAllText(manifestPath);
            return ManifestDependenciesContain(manifest, "jp.hadashikick.vcontainer")
                || ManifestDependenciesContain(manifest, "jp.hadashiA.vcontainer");
        }

        private static bool ManifestDependenciesContain(string manifest, string packageName)
        {
            int dependenciesIndex = manifest.IndexOf("\"dependencies\"", StringComparison.OrdinalIgnoreCase);
            if (dependenciesIndex < 0)
            {
                return false;
            }

            int braceStart = manifest.IndexOf('{', dependenciesIndex);
            if (braceStart < 0)
            {
                return false;
            }

            int braceEnd = FindMatchingBrace(manifest, braceStart);
            if (braceEnd <= braceStart)
            {
                return false;
            }

            string dependenciesBlock = manifest.Substring(braceStart, braceEnd - braceStart + 1);
            return dependenciesBlock.IndexOf("\"" + packageName + "\"", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static int FindMatchingBrace(string value, int openBrace)
        {
            int depth = 0;
            bool inString = false;
            bool escaped = false;
            for (int i = openBrace; i < value.Length; i++)
            {
                char c = value[i];
                if (escaped)
                {
                    escaped = false;
                    continue;
                }

                if (c == '\\' && inString)
                {
                    escaped = true;
                    continue;
                }

                if (c == '"')
                {
                    inString = !inString;
                    continue;
                }

                if (inString)
                {
                    continue;
                }

                if (c == '{')
                {
                    depth++;
                }
                else if (c == '}')
                {
                    depth--;
                    if (depth == 0)
                    {
                        return i;
                    }
                }
            }

            return -1;
        }

        private static string NormalizeAssetPath(string path)
        {
            return path.Replace('\\', '/').TrimEnd('/');
        }

        private static string StringArrayJson(IEnumerable<string> values)
        {
            return "[" + string.Join(",", (values ?? Array.Empty<string>()).Select(BridgeJson.String)) + "]";
        }

        [Serializable]
        private sealed class AsmdefFile
        {
            public string name;
            public string rootNamespace;
            public string[] references;
            public string[] includePlatforms;
            public string[] excludePlatforms;
            public bool allowUnsafeCode;
            public bool overrideReferences;
            public string[] precompiledReferences;
            public bool autoReferenced;
            public string[] defineConstraints;
            public AsmdefVersionDefine[] versionDefines;
            public bool noEngineReferences;
        }

        [Serializable]
        private sealed class AsmdefVersionDefine
        {
            public string name;
            public string expression;
            public string define;
        }
    }
}
