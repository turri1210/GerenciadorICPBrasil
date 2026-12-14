using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace GerenciadorIcpBrasil.ViewModels;

// Presentation only. The existing startup checks supply these results.
public sealed class HomeStatusViewModel : INotifyPropertyChanged
{
    public const string Unavailable = "Não foi possível verificar";
    private const string Pending = "Aguardando verificação";
    private string? _programs;
    private string? _license;
    private string? _certificate;

    public bool IsLoading => _programs is null || _license is null || _certificate is null;
    public string Programs => _programs ?? Pending;
    public string License => _license ?? Pending;
    public string Certificate => _certificate ?? Pending;

    internal void ReportPrograms(int installed, int updates, int notDetected, int unavailable)
    {
        var checkedCount = installed + notDetected;
        if (checkedCount == 0)
        {
            Set(ref _programs, Unavailable, nameof(Programs));
            return;
        }

        var summary = $"{installed} de {checkedCount} detectados";
        if (updates > 0)
            summary += $" · {updates} para atualizar";
        if (unavailable > 0)
            summary += $" · {unavailable} sem verificação";
        Set(ref _programs, summary, nameof(Programs));
    }

    internal void ReportLicense(bool? detected, bool hasBackup = false)
        => Set(ref _license, detected switch
        {
            true => hasBackup ? "Detectada · backup disponível" : "Detectada · sem backup local",
            false => hasBackup ? "Não detectada · backup disponível" : "Não detectada",
            _ => Unavailable,
        }, nameof(License));

    internal void ReportCertificate(string result) => Set(ref _certificate, result, nameof(Certificate));

    private void Set(ref string? field, string result, string property)
    {
        var wasLoading = IsLoading;
        if (field == result)
            return;
        field = result;
        OnPropertyChanged(property);
        if (IsLoading != wasLoading)
            OnPropertyChanged(nameof(IsLoading));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? property = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}
