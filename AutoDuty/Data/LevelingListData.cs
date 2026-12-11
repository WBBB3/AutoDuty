using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using AutoDuty.Helpers;
using AutoDuty.Logging;
using ECommons.DalamudServices;
using Newtonsoft.Json;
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

    /// <summary>
    /// 把当前三个分区写回用户文件（游戏内 +/- 按钮走这里）。写入成功后自动重新加载。
    /// </summary>
    internal static bool Save(IReadOnlyList<uint> mainIds, IReadOnlyList<uint> ifNoCutsceneSkipIds, IReadOnlyList<uint> experimentalIds, out string? error)
    {
        error = null;

        try
        {
            JObject root = new()
            {
                ["version"]          = 1,
                ["main"]             = ToTokenArray(mainIds),
                ["ifNoCutsceneSkip"] = ToTokenArray(ifNoCutsceneSkipIds),
                ["experimental"]     = ToTokenArray(experimentalIds),
            };

            string path = UserFilePath;
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            // FileHeader 结尾没有换行（raw string 不保留闭合行前的换行），必须补一个，
            // 否则最后一行 // 注释会把紧跟的 "{" 一起吞掉，文件变成「注释 + 字符串开头」，解析直接失败。
            string text = FileHeader + Environment.NewLine + root.ToString(Formatting.Indented);

            // 写盘前自检：自己生成的文本必须能被解析，避免写坏用户文件后还得靠人工发现
            JObject.Parse(text);

            File.WriteAllText(path, text, new UTF8Encoding(false));
            Reload();
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            ADLogging.Warning($"Leveling list: save failed: {ex.Message}");
            return false;
        }
    }

    private static JArray ToTokenArray(IReadOnlyList<uint> ids)
    {
        JArray array = [];

        foreach (uint id in ids)
        {
            JObject entry = new() { ["id"] = id };

            string? note = NoteFor(id);
            if (!string.IsNullOrEmpty(note))
                entry["note"] = note;

            array.Add(entry);
        }

        return array;
    }

    private static string? NoteFor(uint id)
    {
        try
        {
            if (ContentHelper.DictionaryContent.GetValueOrDefault(id) is { } content)
                return $"L{content.ClassJobLevelRequired} {content.Name}";
        }
        catch
        {
            // 游戏数据还没就绪时忽略，只写 id
        }

        return null;
    }

    private const string FileHeader = """
// ============================================================================
// AutoDuty 自动练级清单（游戏内练级列表前面的 + / - 按钮改的就是这个文件）
//
// 改完不需要重启：游戏里执行 /ad level reload 即可生效。
// 删掉这个文件 = 回到插件内置的默认清单。
//
// 条目写法（三种都认，可以混用）：
//   { "id": 1036, "note": "L15 天然要害沙斯塔夏溶洞" }
//   1036
//   "1036"
//
// 三个分区：
//   main                → 常规练级清单（按等级排序后取「当前能进的最后一条」）
//   ifNoCutsceneSkip    → 只有在没装 SkipCutscene / Skippy 时才会追加的补充副本
//   experimental        → 只有勾选「包含测试中或尚不稳定的副本」时才会追加
// ============================================================================
""";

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
