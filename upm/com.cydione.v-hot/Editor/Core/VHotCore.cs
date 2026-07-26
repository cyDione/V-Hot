using System;
using System.IO;
using UnityEngine;

namespace VHot.Editor.Core
{
    /// <summary>
    /// 提供领域扩展共用的工程路径，不再维护独立 HTTP 端口或进程发现文件。
    /// </summary>
    public static class VHotProject
    {
        public static string ProjectPath
        {
            get
            {
                string dataPath = Application.dataPath.Replace('\\', '/');
                DirectoryInfo parent = Directory.GetParent(dataPath);
                return (parent?.FullName ?? Directory.GetCurrentDirectory()).Replace('\\', '/');
            }
        }
    }

    /// <summary>
    /// 领域服务内部统一结果；Pipeline 命令出口会把 dataJson 转换为真正的 JSON 对象。
    /// </summary>
    [Serializable]
    public sealed class BridgeResponse
    {
        public bool success;
        public string message;
        public string dataJson;

        public static BridgeResponse Ok(string message, string dataJson = "{}")
        {
            return new BridgeResponse
            {
                success = true,
                message = message,
                dataJson = string.IsNullOrWhiteSpace(dataJson) ? "{}" : dataJson
            };
        }

        public static BridgeResponse Fail(string message, string dataJson = "{}")
        {
            return new BridgeResponse
            {
                success = false,
                message = message,
                dataJson = string.IsNullOrWhiteSpace(dataJson) ? "{}" : dataJson
            };
        }
    }

    /// <summary>
    /// 为尚未迁移到强类型 DTO 的领域服务提供轻量 JSON 拼装能力。
    /// </summary>
    public static class BridgeJson
    {
        public static string Escape(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            return value
                .Replace("\\", "\\\\")
                .Replace("\"", "\\\"")
                .Replace("\r", "\\r")
                .Replace("\n", "\\n")
                .Replace("\t", "\\t");
        }

        public static string String(string value)
        {
            return "\"" + Escape(value) + "\"";
        }

        public static string Property(string name, string jsonValue)
        {
            return String(name) + ":" + jsonValue;
        }
    }
}
