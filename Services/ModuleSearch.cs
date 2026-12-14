using System.Globalization;
using System.Text;
using System.Xml.Linq;

namespace GerenciadorIcpBrasil.Services;

internal sealed class ModuleSearch
{
    private const string ResourceName = "GerenciadorIcpBrasil.SearchLabels.xaml";
    // Additional terms ship with the app. Update this list for the next release.
    private static readonly IReadOnlyDictionary<string, string[]> AdditionalTerms =
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
    {
        ["installer-launcher"] = ["JRE", "Oracle", "Biometric", "instaladores", "drivers"],
        ["config-auditoria"] = ["auditoria", "segurança", "estação de trabalho"],
        ["leitora-biometrica"] = ["biometric", "impressão digital", "scanner de digital"],
        ["biometric-license-status"] = ["biometric", "licenciamento biométrico"],
        ["links-uteis"] = ["sites", "portais"],
        ["sobre"] = ["atualização do programa", "versão instalada"],
    };

    private readonly IReadOnlyDictionary<string, string[]> _labels;

    public ModuleSearch(Stream? labelStream = null)
    {
        using var packaged = labelStream is null
            ? typeof(ModuleSearch).Assembly.GetManifestResourceStream(ResourceName)
            : null;
        _labels = ReadLabels(labelStream ?? packaged);
    }

    public Func<string, IEnumerable<string?>, bool> Prepare(string? query)
    {
        var words = Normalize(query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
            return (_, _) => true;

        return (id, moduleText) =>
        {
            var fields = moduleText.Append(id).Concat(_labels.GetValueOrDefault(id) ?? [])
                .Concat(AdditionalTerms.GetValueOrDefault(id) ?? [])
                .Select(Normalize).ToArray();
            return words.All(word => fields.Any(field => field.Contains(word, StringComparison.Ordinal)));
        };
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
