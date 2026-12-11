using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using AutoDuty.Logging;
using ECommons.DalamudServices;
using Newtonsoft.Json.Linq;

namespace AutoDuty.Data;

/// <summary>
/// 自动练级清单的数据来源。
/// 优先级：配置目录下的 leveling.json（用户覆盖） > 程序集内嵌的 Data/leveling.json（默认）。
/// 第一次加载时如果用户文件不存在，会把内嵌模板写到配置目录，方便用户直接改。
/// </summary>
internal static class LevelingListData
{
    private const string FileName       = "leveling.json";
    private const string ResourceSuffix = "leveling.json";

    private static readonly object Gate = new();

    private static bool   loaded;
    private static bool   usingUserFile;
    private static uint[] main             = [];
    private static uint[] ifNoCutsceneSkip = [];
    private static uint[] experimental     = [];

    /// <summary>用户覆盖文件的完整路径。</summary>
    internal static string UserFilePath => Path.Combine(Svc.PluginInterface.ConfigDirectory.FullName, FileName);

    /// <summary>当前是否在用用户文件（false = 用内置默认）。</summary>
    internal static bool UsingUserFile
    {
        get
        {
            EnsureLoaded();
            return usingUserFile;
        }
    }

    internal static IReadOnlyList<uint> Main
    {
        get
        {
            EnsureLoaded();
            return main;
        }
    }

    internal static IReadOnlyList<uint> IfNoCutsceneSkip
    {
        get
        {
            EnsureLoaded();
            return ifNoCutsceneSkip;
        }
    }

    internal static IReadOnlyList<uint> Experimental
    {
        get
        {
            EnsureLoaded();
            return experimental;
        }
    }

    internal static void EnsureLoaded()
    {
        if (loaded)
            return;

        lock (Gate)
        {
            if (loaded)
                return;

            Load();
            loaded = true;
        }
    }

    /// <summary>重新读盘，返回三个分区各自的条目数。</summary>
    internal static (int Main, int IfNoCutsceneSkip, int Experimental) Reload()
    {
        lock (Gate)
        {
            Load();
            loaded = true;
        }

        return (main.Length, ifNoCutsceneSkip.Length, experimental.Length);
    }

    /// <summary>确保用户文件存在（不存在就用内嵌模板创建），返回路径。</summary>
    internal static string EnsureUserFile()
    {
        string path = UserFilePath;
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        if (!File.Exists(path))
        {
            File.WriteAllText(path, ReadTemplate(), new UTF8Encoding(false));
            ADLogging.Info($"Leveling list: created user file at {path}");
        }

        return path;
    }

    private static void Load()
    {
        string template = ReadTemplate();
        string? userPath = null;
        bool userExists = false;

        try
        {
            userPath   = UserFilePath;
            userExists = File.Exists(userPath);
        }
        catch (Exception ex)
        {
            ADLogging.Warning($"Leveling list: could not resolve config directory: {ex.Message}");
        }

        usingUserFile = userExists;

        // 首次运行时把模板落盘，用户才有东西可改
        if (!userExists && userPath != null)
        {
            try
            {
                EnsureUserFile();
            }
            catch (Exception ex)
            {
                ADLogging.Warning($"Leveling list: could not write user file: {ex.Message}");
            }
        }

        string text = template;

        if (userExists)
        {
            try
            {
                text = File.ReadAllText(userPath!);
            }
            catch (Exception ex)
            {
                ADLogging.Warning($"Leveling list: could not read {userPath}: {ex.Message}; falling back to built-in list");
                text = template;
            }
        }

        try
        {
            Parse(text);
        }
        catch (Exception ex)
        {
            ADLogging.Warning($"Leveling list: parse failed ({ex.Message}); falling back to built-in list");
            Parse(template);
        }

        if (userExists)
            ADLogging.Info($"Leveling list: loaded {main.Length} main / {ifNoCutsceneSkip.Length} no-skip / {experimental.Length} experimental entries from {userPath}");
        else
            ADLogging.Info($"Leveling list: using built-in defaults ({main.Length} main / {ifNoCutsceneSkip.Length} no-skip / {experimental.Length} experimental)");

        if (main.Length == 0 && ifNoCutsceneSkip.Length == 0)
            ADLogging.Warning("Leveling list: 清单为空，自动练级将不会选择任何副本");
    }

    private static void Parse(string text)
    {
        JObject root = JObject.Parse(text);

        main             = ParseIds(root["main"], "main");
        ifNoCutsceneSkip = ParseIds(root["ifNoCutsceneSkip"], "ifNoCutsceneSkip");
        experimental     = ParseIds(root["experimental"], "experimental");
    }

    /// <summary>三种写法都接受：数字 / 数字字符串 / { "id": 数字, "note": "..." }。</summary>
    private static uint[] ParseIds(JToken? token, string section)
    {
        if (token is not JArray array || array.Count == 0)
            return [];

        List<uint> ids = [];

        foreach (JToken item in array)
        {
            string? raw = item.Type == JTokenType.Object ? item["id"]?.ToString() : item.ToString();

            if (!uint.TryParse(raw, out uint id) || id == 0)
            {
                ADLogging.Warning($"Leveling list: [{section}] 无法解析的条目：{item.ToString(Newtonsoft.Json.Formatting.None)}");
                continue;
            }

            if (!ids.Contains(id))
                ids.Add(id);
        }

        return [.. ids];
    }

    private static string ReadTemplate()
    {
        Assembly assembly = typeof(LevelingListData).Assembly;
        string?  name     = assembly.GetManifestResourceNames()
                                   .FirstOrDefault(n => n.EndsWith(ResourceSuffix, StringComparison.OrdinalIgnoreCase));

        if (name == null)
        {
            ADLogging.Error("Leveling list: 内置 leveling.json 资源缺失（应该是 csproj 的 EmbeddedResource 没加）");
            return """{"version":1,"main":[],"ifNoCutsceneSkip":[],"experimental":[]}""";
        }

        using Stream           stream = assembly.GetManifestResourceStream(name)!;
        using StreamReader     reader = new(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
