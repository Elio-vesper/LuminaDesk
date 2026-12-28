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

    public JsonNode? LoadOrNull()
    {
        lock (_gate)
        {
            if (!File.Exists(_configPath)) return null;
            try
            {
                var raw = File.ReadAllText(_configPath, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(raw)) return null;
                return JsonNode.Parse(raw);
            }
            catch
            {
                return null;
            }
        }
    }

    public JsonObject LoadOrCreateDefault(string osLocale, Func<List<JsonObject>>? defaultPinnedDockFactory = null)
    {
        var existing = LoadOrNull() as JsonObject;
        if (existing is not null)
        {
            EnsureDesktopDefaults(existing, osLocale);
            return existing;
        }

        var isZh = Localization.ResolveLocale("auto", osLocale) == "zh-CN";
        var desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var docsDir = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var downloadsDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Downloads");

        var folders = new JsonArray();
        if (!string.IsNullOrWhiteSpace(desktopDir) && Directory.Exists(desktopDir))
        {
            folders.Add(new JsonObject
            {
                ["id"] = "dir-desktop",
                ["title"] = isZh ? "桌面文件" : "Desktop",
                ["kind"] = "directory",
                ["path"] = desktopDir,
            });
        }
        if (!string.IsNullOrWhiteSpace(docsDir) && Directory.Exists(docsDir))
        {
            folders.Add(new JsonObject
            {
                ["id"] = "dir-documents",
                ["title"] = isZh ? "我的文档" : "Documents",
                ["kind"] = "directory",
                ["path"] = docsDir,
            });
        }
        if (Directory.Exists(downloadsDir))
        {
            folders.Add(new JsonObject
            {
                ["id"] = "dir-downloads",
                ["title"] = isZh ? "下载内容" : "Downloads",
                ["kind"] = "directory",
                ["path"] = downloadsDir,
            });
        }

        var quickApps = new JsonArray();
        var pinnedDock = new JsonArray();
        if (defaultPinnedDockFactory is not null)
        {
            foreach (var app in defaultPinnedDockFactory())
            {
                pinnedDock.Add(app.DeepClone());
                if (quickApps.Count < 8) quickApps.Add(app.DeepClone());
            }
        }

        folders.Add(new JsonObject
        {
            ["id"] = "apps-quick",
            ["title"] = isZh ? "常用软件" : "Quick Apps",
            ["kind"] = "apps",
            ["apps"] = quickApps,
        });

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
                ["showClock"] = true,
                ["showCalendar"] = true,
                ["transparentInk"] = "light",
                ["layout"] = new JsonObject(),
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

    private static void EnsureDesktopDefaults(JsonObject root, string osLocale)
    {
        if (root["desktop"] is not JsonObject desk)
        {
            desk = new JsonObject { ["showClock"] = true, ["showCalendar"] = true, ["folders"] = new JsonArray() };
            root["desktop"] = desk;
        }
        if (desk["folders"] is not JsonArray arr || arr.Count == 0)
        {
            var isZh = Localization.ResolveLocale("auto", osLocale) == "zh-CN";
            var fresh = new JsonArray();
            var desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (!string.IsNullOrWhiteSpace(desktopDir) && Directory.Exists(desktopDir))
            {
                fresh.Add(new JsonObject
                {
                    ["id"] = "dir-desktop",
                    ["title"] = isZh ? "桌面文件" : "Desktop",
                    ["kind"] = "directory",
                    ["path"] = desktopDir,
                });
            }
            desk["folders"] = fresh;
        }
    }

    public void SaveAtomic(string json)
    {
        lock (_gate)
        {
            var dir = Path.GetDirectoryName(_configPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }
            var tmpPath = _configPath + ".tmp";
            File.WriteAllText(tmpPath, json, Encoding.UTF8);
            File.Move(tmpPath, _configPath, overwrite: true);
        }
    }

    public string ReadLanguagePreference()
    {
        var node = LoadOrNull();
        var lang = node?["ui"]?["language"]?.GetValue<string>();
        return lang is "zh-CN" or "en-US" or "auto" ? lang : "auto";
    }
}
