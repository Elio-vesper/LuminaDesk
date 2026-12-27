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
                AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
            };

            foreach (var sub in Directory.EnumerateDirectories(dirPath, "*", opts))
            {
                var name = Path.GetFileName(sub);
                if (string.IsNullOrWhiteSpace(name)) continue;
                dirs.Add(new DesktopEntryDto(name, sub, true, ""));
            }

            foreach (var file in Directory.EnumerateFiles(dirPath, "*", opts))
            {
                var name = Path.GetFileName(file);
                if (string.IsNullOrWhiteSpace(name)) continue;
                if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                var ext = Path.GetExtension(name);
                var iconUri = !ArchiveExts.Contains(ext) &&
                              (ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase) ||
                               ext.Equals(".exe", StringComparison.OrdinalIgnoreCase) ||
                               ext.Equals(".url", StringComparison.OrdinalIgnoreCase))
                    ? IconExtractor.ExtractDataUri(file)
                    : "";
                var displayName = ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase) ||
                                  ext.Equals(".url", StringComparison.OrdinalIgnoreCase)
                    ? Path.GetFileNameWithoutExtension(name)
                    : name;
                files.Add(new DesktopEntryDto(displayName, file, false, iconUri));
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

    public IReadOnlyList<InstalledAppDto> DiscoverInstalledApps(int maxCount = 90)
    {
        var roots = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu),
            Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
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
