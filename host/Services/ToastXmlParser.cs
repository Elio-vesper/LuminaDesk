using System.Xml.Linq;

namespace LuminaDesk.Services;

public sealed record ToastParsedPayload(
    string HeaderTitle,
    IReadOnlyList<string> Lines,
    string LaunchArgs,
    string ActivationType);

public static class ToastXmlParser
{
    public static ToastParsedPayload Parse(string? xml)
    {
        if (string.IsNullOrWhiteSpace(xml))
        {
            return new ToastParsedPayload("", Array.Empty<string>(), "", "Foreground");
        }

        try
        {
            var doc = XDocument.Parse(xml);
            var root = doc.Root;
            if (root is null)
            {
                return new ToastParsedPayload("", Array.Empty<string>(), "", "Foreground");
            }

            var launchArgs = root.Attribute("launch")?.Value?.Trim() ?? "";
            var activationType = root.Attribute("activationType")?.Value?.Trim() ?? "Foreground";
            var headerTitle = root.Element("header")?.Attribute("title")?.Value?.Trim() ?? "";

            var lines = new List<string>();
            var binding = root.Element("visual")?.Element("binding");
            if (binding is not null)
            {
                foreach (var child in binding.Elements())
                {
                    if (child.Name.LocalName.Equals("text", StringComparison.OrdinalIgnoreCase))
                    {
                        var txt = NormalizeLine(child.Value);
                        if (!string.IsNullOrEmpty(txt)) lines.Add(txt);
                    }
                    else if (child.Name.LocalName.Equals("group", StringComparison.OrdinalIgnoreCase))
                    {
                        foreach (var sub in child.Descendants())
                        {
                            if (sub.Name.LocalName.Equals("text", StringComparison.OrdinalIgnoreCase))
                            {
                                var txt = NormalizeLine(sub.Value);
                                if (!string.IsNullOrEmpty(txt)) lines.Add(txt);
                            }
                        }
                    }
                }
            }

            return new ToastParsedPayload(headerTitle, lines, launchArgs, activationType);
        }
        catch
        {
            return new ToastParsedPayload("", Array.Empty<string>(), "", "Foreground");
        }
    }

    private static string NormalizeLine(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        return value.Replace("\r\n", "\n").Trim();
    }
}
