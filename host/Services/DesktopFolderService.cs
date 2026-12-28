using System.Diagnostics;
using System.Text.Json.Nodes;

namespace LuminaDesk.Services;

public sealed record DesktopEntryDto(
    string Name,
    string FullPath,
    bool IsDirectory,
    string IconDataUri);

public sealed record InstalledAppDto(
    string Name,
    string TargetPath,
    string IconDataUri);

public sealed class DesktopFolderService
{
    private static readonly HashSet<string> ArchiveExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".zip", ".7z", ".rar", ".tar", ".gz", ".tgz", ".bz2", ".xz", ".cab", ".iso",
    };

    private static readonly HashSet<string> WordExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".doc", ".docx", ".rtf", ".wps",
    };

    private static bool IsSystemJunkName(string name)
    {
        return string.IsNullOrWhiteSpace(name) ||
               name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) ||
               name.Equals("thumbs.db", StringComparison.OrdinalIgnoreCase) ||
               name.StartsWith("~$", StringComparison.Ordinal) ||
               name.StartsWith("$", StringComparison.Ordinal) ||
               name.StartsWith(".", StringComparison.Ordinal);
    }

    public IReadOnlyList<DesktopEntryDto> ListFolder(string? dirPath, int limit = 120)
    {
        if (string.IsNullOrWhiteSpace(dirPath) || !Directory.Exists(dirPath))
        {
            return Array.Empty<DesktopEntryDto>();
        }

        var dirs = new List<DesktopEntryDto>();
        var files = new List<DesktopEntryDto>();

        try
        {
            var opts = new EnumerationOptions
            {
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.System,
            };

            foreach (var sub in Directory.EnumerateDirectories(dirPath, "*", opts))
            {
                var name = Path.GetFileName(sub);
                if (IsSystemJunkName(name)) continue;
                var attrs = File.GetAttributes(sub);
                // Keep directory junctions/reparse points even if marked Hidden by desktop organizers
                if ((attrs & FileAttributes.Hidden) != 0 && (attrs & FileAttributes.ReparsePoint) == 0)
                {
                    continue;
                }
                dirs.Add(new DesktopEntryDto(name, sub, true, ""));
            }

            foreach (var file in Directory.EnumerateFiles(dirPath, "*", opts))
            {
                var name = Path.GetFileName(file);
                if (IsSystemJunkName(name)) continue;
                var attrs = File.GetAttributes(file);
                if ((attrs & FileAttributes.Hidden) != 0) continue;
                files.Add(BuildFileEntry(file, name));
            }
        }
        catch
        {
            // Ignore transient directory access issues.
        }

        dirs.Sort((a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.Name, b.Name));
        files.Sort((a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.Name, b.Name));

        var combined = new List<DesktopEntryDto>(dirs.Count + files.Count);
        combined.AddRange(dirs);
        combined.AddRange(files);
        if (limit > 0 && combined.Count > limit)
        {
            return combined.GetRange(0, limit);
        }
        return combined;
    }

    public IReadOnlyList<DesktopEntryDto> ListSmartDesktopCollection(string kind, int limit = 160)
    {
        var desk = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (string.IsNullOrWhiteSpace(desk) || !Directory.Exists(desk))
        {
            return Array.Empty<DesktopEntryDto>();
        }

        var normalized = (kind ?? "").Trim().ToLowerInvariant();
        var results = new List<DesktopEntryDto>();
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (normalized == "folders")
        {
            foreach (var entry in ListFolder(desk, 200))
            {
                if (!entry.IsDirectory) continue;
                if (entry.Name.Equals("Word", StringComparison.OrdinalIgnoreCase) ||
                    entry.Name.Equals("PDF", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                if (seenPaths.Add(entry.FullPath)) results.Add(entry);
            }
        }
        else if (normalized == "word")
        {
            CollectMatchingFiles(desk, WordExts, results, seenPaths, includeSubdirs: false);
            var wordDir = Path.Combine(desk, "Word");
            if (Directory.Exists(wordDir))
            {
                CollectMatchingFiles(wordDir, WordExts, results, seenPaths, includeSubdirs: true);
            }
        }
        else if (normalized == "pdf")
        {
            var pdfExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".pdf" };
            CollectMatchingFiles(desk, pdfExts, results, seenPaths, includeSubdirs: false);
            var pdfDir = Path.Combine(desk, "PDF");
            if (Directory.Exists(pdfDir))
            {
                CollectMatchingFiles(pdfDir, pdfExts, results, seenPaths, includeSubdirs: true);
            }
        }

        results.Sort((a, b) =>
        {
            int dirCmp = b.IsDirectory.CompareTo(a.IsDirectory);
            return dirCmp != 0 ? dirCmp : StringComparer.CurrentCultureIgnoreCase.Compare(a.Name, b.Name);
        });

        if (limit > 0 && results.Count > limit)
        {
            return results.GetRange(0, limit);
        }
        return results;
    }

    private static void CollectMatchingFiles(
        string dirPath,
        HashSet<string> allowedExts,
        List<DesktopEntryDto> output,
        HashSet<string> seenPaths,
        bool includeSubdirs)
    {
        try
        {
            var opts = new EnumerationOptions
            {
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.System,
            };

            if (includeSubdirs)
            {
                foreach (var sub in Directory.EnumerateDirectories(dirPath, "*", opts))
                {
                    var subName = Path.GetFileName(sub);
                    if (IsSystemJunkName(subName)) continue;
                    if (seenPaths.Add(sub))
                    {
                        output.Add(new DesktopEntryDto(subName, sub, true, ""));
                    }
                }
            }

            foreach (var file in Directory.EnumerateFiles(dirPath, "*", opts))
            {
                var name = Path.GetFileName(file);
                if (IsSystemJunkName(name)) continue;
                var attrs = File.GetAttributes(file);
                if ((attrs & FileAttributes.Hidden) != 0) continue;
                var ext = Path.GetExtension(name);
                if (!allowedExts.Contains(ext)) continue;
                if (seenPaths.Add(file))
                {
                    output.Add(BuildFileEntry(file, name));
                }
            }
        }
        catch
        {
            // Ignore restricted folders.
        }
    }

    private static DesktopEntryDto BuildFileEntry(string fullPath, string name)
    {
        var ext = Path.GetExtension(name);
        var iconUri = !ArchiveExts.Contains(ext) &&
                      (ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase) ||
                       ext.Equals(".exe", StringComparison.OrdinalIgnoreCase) ||
                       ext.Equals(".url", StringComparison.OrdinalIgnoreCase))
            ? IconExtractor.ExtractDataUri(fullPath)
            : "";
        var displayName = ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase) ||
                          ext.Equals(".url", StringComparison.OrdinalIgnoreCase)
            ? Path.GetFileNameWithoutExtension(name)
            : name;
        return new DesktopEntryDto(displayName, fullPath, false, iconUri);
    }

    public IReadOnlyList<InstalledAppDto> DiscoverInstalledApps(int maxCount = 120)
    {
        var roots = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu),
        };

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var results = new List<InstalledAppDto>();

        foreach (var root in roots)
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) continue;
            try
            {
                var opts = new EnumerationOptions
                {
                    RecurseSubdirectories = true,
                    IgnoreInaccessible = true,
                    MaxRecursionDepth = 3,
                };
                foreach (var lnk in Directory.EnumerateFiles(root, "*.lnk", opts))
                {
                    var name = Path.GetFileNameWithoutExtension(lnk);
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    if (name.Contains("Uninstall", StringComparison.OrdinalIgnoreCase) ||
                        name.Contains("卸载", StringComparison.OrdinalIgnoreCase) ||
                        name.Contains("Help", StringComparison.OrdinalIgnoreCase) ||
                        name.Contains("Readme", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    if (!seen.Add(name)) continue;
                    results.Add(new InstalledAppDto(name, lnk, IconExtractor.ExtractDataUri(lnk)));
                    if (results.Count >= maxCount) break;
                }
            }
            catch
            {
                // Ignore restricted folders.
            }
            if (results.Count >= maxCount) break;
        }

        results.Sort((a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.Name, b.Name));
        return results;
    }

    public List<JsonObject> BuildFavoriteAppsSeed()
    {
        var installed = DiscoverInstalledApps(160);
        var targets = new (string Label, string[] Patterns)[]
        {
            ("Antigravity", new[] { "antigravity" }),
            ("ChatGPT", new[] { "chatgpt", "codex" }),
            ("QQ", new[] { "qq" }),
            ("微信", new[] { "微信", "wechat", "weixin" }),
            ("Steam", new[] { "steam" }),
            ("哔哩哔哩", new[] { "哔哩哔哩", "bilibili" }),
        };

        var result = new List<JsonObject>();
        foreach (var (label, patterns) in targets)
        {
            InstalledAppDto? match = null;
            foreach (var pat in patterns)
            {
                match = installed.FirstOrDefault(a => a.Name.Equals(pat, StringComparison.OrdinalIgnoreCase))
                    ?? installed.FirstOrDefault(a => a.Name.Contains(pat, StringComparison.OrdinalIgnoreCase));
                if (match is not null) break;
            }
            if (match is not null)
            {
                result.Add(new JsonObject
                {
                    ["name"] = label,
                    ["targetPath"] = match.TargetPath,
                    ["iconDataUri"] = match.IconDataUri,
                });
            }
        }

        return result.Count > 0 ? result : BuildDefaultSeedApps();
    }

    public List<JsonObject> BuildDefaultSeedApps()
    {
        var list = new List<JsonObject>();
        var candidates = new (string Name, string Path)[]
        {
            ("File Explorer", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")),
            ("Edge", @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"),
            ("Chrome", @"C:\Program Files\Google\Chrome\Application\chrome.exe"),
            ("Notepad", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "notepad.exe")),
        };

        foreach (var (name, path) in candidates)
        {
            if (!File.Exists(path)) continue;
            list.Add(new JsonObject
            {
                ["name"] = name,
                ["targetPath"] = path,
                ["iconDataUri"] = IconExtractor.ExtractDataUri(path),
            });
        }

        return list;
    }

    public bool OpenPath(string? targetPath)
    {
        if (string.IsNullOrWhiteSpace(targetPath)) return false;
        var clean = targetPath.Trim();
        if (clean.Contains("://", StringComparison.Ordinal)) return false;

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(clean);
        }
        catch
        {
            return false;
        }

        if (!File.Exists(fullPath) && !Directory.Exists(fullPath)) return false;

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = fullPath,
                UseShellExecute = true,
            });
            return true;
        }
        catch
        {
            return false;
        }
    }
}
