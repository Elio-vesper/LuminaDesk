using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace LuminaDesk;

public static class AssetExtractor
{
    private const string ResourcePrefix = "LuminaDesk.ui.";

    public static string EnsureUiDirectory(string? appBaseDir = null, string? cacheRoot = null)
    {
        var baseDir = appBaseDir ?? AppContext.BaseDirectory;
        var localDevDir = Path.Combine(baseDir, "ui", "dist");
        if (File.Exists(Path.Combine(localDevDir, "index.html")) &&
            File.Exists(Path.Combine(localDevDir, "desktop.html")))
        {
            return localDevDir;
        }

        var assembly = typeof(AssetExtractor).Assembly;
        var resourceNames = assembly
            .GetManifestResourceNames()
            .Where(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal))
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();

        if (resourceNames.Length == 0)
        {
            throw new InvalidOperationException("Embedded LuminaDesk UI resources were not found.");
        }

        var files = new List<(string FileName, byte[] Bytes)>();
        using var sha = SHA256.Create();
        foreach (var resName in resourceNames)
        {
            var fileName = resName[ResourcePrefix.Length..];
            using var stream = assembly.GetManifestResourceStream(resName)!;
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            var bytes = ms.ToArray();
            files.Add((fileName, bytes));

            var nameBytes = Encoding.UTF8.GetBytes(fileName + ":");
            sha.TransformBlock(nameBytes, 0, nameBytes.Length, null, 0);
            sha.TransformBlock(bytes, 0, bytes.Length, null, 0);
        }
        sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
        var hash = Convert.ToHexString(sha.Hash!)[..16].ToLowerInvariant();

        var root = cacheRoot ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LuminaDesk",
            "ui");
        var targetDir = Path.Combine(root, hash);
        Directory.CreateDirectory(targetDir);

        foreach (var (fileName, bytes) in files)
        {
            var outPath = Path.Combine(targetDir, fileName);
            if (!File.Exists(outPath) || new FileInfo(outPath).Length != bytes.Length)
            {
                File.WriteAllBytes(outPath, bytes);
            }
        }

        return targetDir;
    }
}
