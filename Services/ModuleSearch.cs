using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;

namespace GerenciadorIcpBrasil.Services;

internal sealed class ModuleSearch
{
    private const string ResourceName = "GerenciadorIcpBrasil.SearchLabels.xaml";
    private const int MaxAliasFileBytes = 64 * 1024;

    private const string OriginalTerms = """
        {
          "installer-launcher": ["JRE", "Oracle", "Biometric", "instaladores", "drivers"],
          "config-auditoria": ["auditoria", "segurança", "estação de trabalho"],
          "leitora-biometrica": ["biometric", "impressão digital", "scanner de digital"],
          "biometric-license-status": ["biometric", "licenciamento biométrico"],
          "links-uteis": ["sites", "portais"],
          "sobre": ["atualização do programa", "versão instalada"]
        }
        """;

    private readonly IReadOnlyDictionary<string, string[]> _labels;
    private readonly IReadOnlyDictionary<string, string[]> _defaults = ReadAliases(OriginalTerms);

    public ModuleSearch(string appDataRoot, Stream? labelStream = null)
    {
        AliasPath = Path.Combine(appDataRoot, "termos-busca.json");
        using var packaged = labelStream is null
            ? typeof(ModuleSearch).Assembly.GetManifestResourceStream(ResourceName)
            : null;
        _labels = ReadLabels(labelStream ?? packaged);
    }

    public string AliasPath { get; }

    public void EnsureAliasFile()
    {
        if (File.Exists(AliasPath))
            return;
        Directory.CreateDirectory(Path.GetDirectoryName(AliasPath)!);
        try
        {
            using var file = new FileStream(AliasPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            using var writer = new StreamWriter(file);
            writer.WriteLine(OriginalTerms);
        }
        catch (IOException) when (File.Exists(AliasPath))
        {
            // An editor or another application window created it first. Do not overwrite it.
        }
    }

    public Func<string, IEnumerable<string?>, bool> Prepare(string? query)
    {
        var words = Normalize(query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
            return (_, _) => true;

        var custom = LoadCustomAliases();
        return (id, moduleText) =>
        {
            var fields = moduleText.Append(id).Concat(_labels.GetValueOrDefault(id) ?? [])
                .Concat(_defaults.GetValueOrDefault(id) ?? []).Concat(custom.GetValueOrDefault(id) ?? [])
                .Select(Normalize).ToArray();
            return words.All(word => fields.Any(field => field.Contains(word, StringComparison.Ordinal)));
        };
    }

    private IReadOnlyDictionary<string, string[]> LoadCustomAliases()
    {
        try
        {
            using var file = File.Open(AliasPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (file.Length > MaxAliasFileBytes)
                return ReadAliases(null);
            // Bounded read even if an editor changes the file while it is open.
            var bytes = new byte[MaxAliasFileBytes + 1];
            var count = file.ReadAtLeast(bytes, bytes.Length, false);
            if (count > MaxAliasFileBytes)
                return ReadAliases(null);
            return ReadAliases(Encoding.UTF8.GetString(bytes, 0, count).TrimStart('\uFEFF'));
        }
        catch (IOException) { return ReadAliases(null); }
        catch (UnauthorizedAccessException) { return ReadAliases(null); }
    }

    private static IReadOnlyDictionary<string, string[]> ReadAliases(string? json)
    {
        var result = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        if (json is null)
            return result;
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 4 });
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return result;
            foreach (var property in doc.RootElement.EnumerateObject().Take(64))
            {
                if (property.Value.ValueKind != JsonValueKind.Array)
                    continue;
                result[property.Name] = property.Value.EnumerateArray().Take(64)
                    .Where(item => item.ValueKind == JsonValueKind.String)
                    .Select(item => item.GetString()!.Trim())
                    .Where(text => text.Length is > 0 and <= 120).ToArray();
            }
        }
        catch (JsonException) { /* Keep the built-in names when a personal file is malformed. */ }
        return result;
    }

    private static IReadOnlyDictionary<string, string[]> ReadLabels(Stream? stream)
    {
        var labels = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        if (stream is null)
            return labels;
        var document = XDocument.Load(stream);
        const string binding = "Converter={StaticResource ModulePanelVis}, ConverterParameter=";
        foreach (var panel in document.Descendants())
        {
            var visibility = panel.Attribute("Visibility")?.Value;
            var start = visibility?.IndexOf(binding, StringComparison.Ordinal) ?? -1;
            if (start < 0)
                continue;
            var id = visibility![(start + binding.Length)..].TrimEnd('}').Trim();
            var texts = panel.DescendantsAndSelf()
                .SelectMany(element => element.Attributes()
                    .Where(attribute => attribute.Name.LocalName is "Text" or "Content" or "Header" or "AutomationProperties.Name")
                    .Select(attribute => attribute.Value)
                    .Concat(element.Name.LocalName == "Hyperlink" ? new[] { element.Value } : []))
                .Select(text => text.Trim())
                .Where(text => text.Length > 0 && !text.StartsWith('{'))
                .Distinct(StringComparer.OrdinalIgnoreCase);
            labels[id] = (labels.GetValueOrDefault(id) ?? []).Concat(texts).ToArray();
        }
        return labels;
    }

    private static string Normalize(string? text)
    {
        var result = new StringBuilder();
        foreach (var ch in (text ?? "").Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark)
                continue;
            result.Append(char.IsLetterOrDigit(ch) ? char.ToLowerInvariant(ch) : ' ');
        }
        return result.ToString();
    }
}
