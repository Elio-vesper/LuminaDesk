using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LuminaDesk;

public sealed class ConfigStore
{
    private readonly string _configPath;
    private readonly object _gate = new();

    public ConfigStore(string? configPath = null)
    {
        _configPath = configPath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "LuminaDesk",
            "config.json");
    }

    public string ConfigPath => _configPath;

    // Missing is a valid first run. Access-denied and transient I/O errors are *not*
    // corrupted JSON: surface them rather than silently replacing the user's settings.
    private static string? ReadIfPresent(string path)
    {
        try { return File.ReadAllText(path, Encoding.UTF8); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    private static JsonObject? ParseObject(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        try { return JsonNode.Parse(raw) as JsonObject; }
        catch (JsonException) { return null; }
    }

    public JsonNode? LoadOrNull()
    {
        lock (_gate)
        {
            var primary = ReadIfPresent(_configPath);
            var parsed = ParseObject(primary);
            if (parsed is not null) return parsed;
            var backup = ReadIfPresent(_configPath + ".bak");
            var recovered = ParseObject(backup);
            if (recovered is null) return null;
            WriteValidated(backup!, primary, oldValid: false);
            return recovered;
        }
    }

    public JsonObject LoadOrCreateDefault(
        string osLocale,
        Func<List<JsonObject>>? defaultPinnedDockFactory = null,
        Func<List<JsonObject>>? favoriteAppsFactory = null)
    {
        var existing = LoadOrNull() as JsonObject;
        if (existing is not null)
        {
            EnsureDesktopDefaults(existing, osLocale, favoriteAppsFactory);
            return existing;
        }

        var isZh = Localization.ResolveLocale("auto", osLocale) == "zh-CN";
        var folders = BuildStarterDesktopModules(isZh, favoriteAppsFactory ?? defaultPinnedDockFactory);

        var pinnedDock = new JsonArray();
        if (defaultPinnedDockFactory is not null)
        {
            foreach (var app in defaultPinnedDockFactory())
            {
                pinnedDock.Add(app.DeepClone());
            }
        }

        var cfg = new JsonObject
        {
            ["version"] = 2,
            ["appearance"] = new JsonObject
            {
                ["material"] = "obsidian",
                ["tintHex"] = "#000000",
                ["opacity"] = 96,
                ["scale"] = 1.0,
                ["idleLength"] = 1.45,
                ["desktopMaterial"] = "transparent",
                ["uiFont"] = "",
            },
            ["modules"] = new JsonObject
            {
                ["desktopCanvas"] = true,
                ["dock"] = true,
                ["autoHideDock"] = true,
                ["showDockStart"] = true,
                ["hideNativeDesktopIcons"] = true,
                ["hideNativeTaskbar"] = false,
            },
            ["notifications"] = new JsonObject
            {
                ["primaryApps"] = new JsonArray
                {
                    new JsonObject { ["id"] = "wechat", ["matchType"] = "preset", ["color"] = "#07C160", ["enabled"] = true },
                    new JsonObject { ["id"] = "qq", ["matchType"] = "preset", ["color"] = "#12B7F5", ["enabled"] = true },
                    new JsonObject { ["id"] = "chatgpt", ["matchType"] = "preset", ["color"] = "#10A37F", ["enabled"] = true },
                    new JsonObject { ["id"] = "antigravity", ["matchType"] = "preset", ["color"] = "#818CF8", ["enabled"] = true },
                },
                ["allowOtherApps"] = false,
                ["fullscreenPopout"] = true,
                ["dnd"] = false,
                ["alertDurationMs"] = 5000,
            },
            ["runningApps"] = new JsonObject
            {
                ["pinnedExes"] = new JsonArray(),
                ["excludedKeys"] = new JsonArray(),
                ["categories"] = new JsonObject { ["chat"] = true, ["media"] = true, ["game"] = true },
            },
            ["desktop"] = new JsonObject
            {
                ["template"] = "classic",
                ["showClock"] = true,
                ["showCalendar"] = true,
                ["locked"] = false,
                ["transparentInk"] = "light",
                ["clockStyle"] = "liquid-glass",
                ["clockFont"] = "",
                ["loveTimer"] = new JsonObject
                {
                    ["enabled"] = false,
                    ["startIso"] = "",
                    ["label"] = isZh ? "与你相伴的第" : "Together for",
                    ["mode"] = "full",
                },
                ["filmstrip"] = new JsonObject
                {
                    ["enabled"] = false,
                    ["style"] = "C",
                    ["atmosphere"] = "default",
                    ["speed"] = 1.0,
                    ["scale"] = 1.0,
                    ["paused"] = false,
                    ["pauseOnFullscreen"] = true,
                    ["fitMode"] = "natural",
                    ["reverse"] = false,
                    ["watchFolder"] = "",
                    ["photos"] = new JsonArray(),
                },
                ["layout"] = new JsonObject(),
                ["importantDays"] = new JsonArray(),
                ["folders"] = folders,
            },
            ["dock"] = new JsonObject
            {
                ["pinnedApps"] = pinnedDock,
            },
            ["ui"] = new JsonObject
            {
                ["activeTab"] = "apps",
                ["language"] = "auto",
            },
        };

        SaveAtomic(cfg.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        return cfg;
    }

    private static JsonArray BuildStarterDesktopModules(bool isZh, Func<List<JsonObject>>? favAppsFactory)
    {
        var favApps = new JsonArray();
        if (favAppsFactory is not null)
        {
            foreach (var app in favAppsFactory())
            {
                favApps.Add(app.DeepClone());
            }
        }

        return new JsonArray
        {
            new JsonObject
            {
                ["id"] = "smart-folders",
                ["title"] = isZh ? "文件夹汇总" : "Desktop Folders",
                ["kind"] = "smart-folders",
            },
            new JsonObject
            {
                ["id"] = "smart-word",
                ["title"] = isZh ? "Word 汇总" : "Word Docs",
                ["kind"] = "smart-word",
            },
            new JsonObject
            {
                ["id"] = "smart-pdf",
                ["title"] = isZh ? "PDF 汇总" : "PDF Docs",
                ["kind"] = "smart-pdf",
            },
            new JsonObject
            {
                ["id"] = "fav-apps",
                ["title"] = isZh ? "常用应用" : "Favorite Apps",
                ["kind"] = "fav-apps",
                ["apps"] = favApps,
            },
            new JsonObject
            {
                ["id"] = "all-apps",
                ["title"] = isZh ? "应用汇总" : "All Apps",
                ["kind"] = "all-apps",
            },
        };
    }

    private static void EnsureDesktopDefaults(
        JsonObject root,
        string osLocale,
        Func<List<JsonObject>>? favAppsFactory = null)
    {
        var isZh = Localization.ResolveLocale("auto", osLocale) == "zh-CN";
        if (root["desktop"] is not JsonObject desk)
        {
            desk = new JsonObject
            {
                ["template"] = "classic",
                ["showClock"] = true,
                ["showCalendar"] = true,
                ["locked"] = false,
                ["transparentInk"] = "light",
                ["layout"] = new JsonObject(),
                ["importantDays"] = new JsonArray(),
                ["folders"] = BuildStarterDesktopModules(isZh, favAppsFactory),
            };
            root["desktop"] = desk;
        }
        if (root["appearance"] is JsonObject app && app["uiFont"] is null)
        {
            app["uiFont"] = "";
        }
        if (desk["template"] is null)
        {
            desk["template"] = "classic";
        }
        if (desk["locked"] is null)
        {
            desk["locked"] = false;
        }
        if (desk["clockStyle"] is null)
        {
            desk["clockStyle"] = "liquid-glass";
        }
        if (desk["clockFont"] is null)
        {
            desk["clockFont"] = "";
        }
        if (desk["loveTimer"] is not JsonObject)
        {
            desk["loveTimer"] = new JsonObject
            {
                ["enabled"] = false,
                ["startIso"] = "",
                ["label"] = isZh ? "与你相伴的第" : "Together for",
                ["mode"] = "full",
            };
        }
        if (desk["filmstrip"] is not JsonObject)
        {
            desk["filmstrip"] = new JsonObject
            {
                ["enabled"] = false,
                ["style"] = "C",
                ["atmosphere"] = "default",
                ["speed"] = 1.0,
                ["scale"] = 1.0,
                ["paused"] = false,
                ["pauseOnFullscreen"] = true,
                ["fitMode"] = "natural",
                ["reverse"] = false,
                ["watchFolder"] = "",
                ["photos"] = new JsonArray(),
            };
        }
        else if (desk["filmstrip"] is JsonObject existingFs)
        {
            if (existingFs["atmosphere"] is null) existingFs["atmosphere"] = "default";
            if (existingFs["fitMode"] is null) existingFs["fitMode"] = "natural";
            if (existingFs["reverse"] is null) existingFs["reverse"] = false;
        }
        if (desk["importantDays"] is not JsonArray)
        {
            desk["importantDays"] = new JsonArray();
        }
        if (desk["folders"] is not JsonArray arr || arr.Count == 0)
        {
            desk["folders"] = BuildStarterDesktopModules(isZh, favAppsFactory);
        }
    }

    public void SaveAtomic(string json)
    {
        if (ParseObject(json) is null) throw new JsonException("Expected a JSON object for configuration.");
        lock (_gate)
        {
            var old = ReadIfPresent(_configPath);
            WriteValidated(json, old, ParseObject(old) is not null);
        }
    }

    private void WriteValidated(string json, string? previous, bool oldValid)
    {
        var dir = Path.GetDirectoryName(_configPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var tmp = _configPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(tmp, json, Encoding.UTF8);
            if (previous is null) File.Move(tmp, _configPath);
            else
            {
                var preserve = oldValid ? _configPath + ".bak"
                    : _configPath + ".corrupt-" + Guid.NewGuid().ToString("N");
                File.Replace(tmp, _configPath, preserve);
            }
        }
        finally
        {
            try { File.Delete(tmp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    public string ReadLanguagePreference()
    {
        var node = LoadOrNull();
        var lang = node?["ui"]?["language"]?.GetValue<string>();
        return lang is "zh-CN" or "en-US" or "auto" ? lang : "auto";
    }
}
