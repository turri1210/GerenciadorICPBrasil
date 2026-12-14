using GerenciadorIcpBrasil.Services;
using GerenciadorIcpBrasil.Models;
using GerenciadorIcpBrasil.ViewModels;
using GerenciadorIcpBrasil.Modules.InstallerLauncher.Services;
using System.Net.NetworkInformation;
using System.Diagnostics;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Dispatching;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage.Pickers;
using Windows.UI;
using WinRT.Interop;

namespace GerenciadorIcpBrasil.Views;

public sealed partial class MainPage : Page
{
    private readonly MainViewModel _viewModel;
    private readonly BiometriaService _biometriaService;
    private readonly AppUpdateService _appUpdateService;
    private bool _hasAppUpdate;
    private bool _checkingAppUpdate;
    private ConfigAuditoriaUiService? _configAuditoriaUiService;
    private readonly AuditService _auditService;
    private readonly BiometricLicenseBackupService _biometricLicenseBackupService;
    private readonly DispatcherTimer _leitorRuntimeStatusTimer;
    private Task<BiometricLicenseBackupService.LicenseStatusSnapshot>? _startupLicenseTask;

    public MainPage()
    {
        InitializeComponent();

        var baseDir = AppContext.BaseDirectory;
        var appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Gerenciador ICP Brasil");
        var appVersion = typeof(App).Assembly.GetName().Version?.ToString() ?? "0.0.0";
        _auditService = new AuditService(appVersion);
        _appUpdateService = new AppUpdateService();
        NetworkChange.NetworkAvailabilityChanged += async (_, args) =>
        {
            if (args.IsAvailable)
            {
                await _auditService.SendPendingAsync();
            }
        };
        var catalogService = new ModuleCatalogService(baseDir, appData, _auditService);
        var settingsService = new SettingsService(appData);
        var usefulLinksCatalogService = new UsefulLinksCatalogService(baseDir);
        _biometriaService = new BiometriaService();
        _biometricLicenseBackupService = new BiometricLicenseBackupService();

        var dispatcher = App.MainWindow?.DispatcherQueue ?? DispatcherQueue.GetForCurrentThread();
        _viewModel = new MainViewModel(catalogService, settingsService, usefulLinksCatalogService, dispatcher);
        DataContext = _viewModel;
        _leitorRuntimeStatusTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(3),
        };
        _leitorRuntimeStatusTimer.Tick += async (_, _) => await _viewModel.RefreshLeitorRuntimeStatusAsync();

        Loaded += OnLoadedAsync;
    }

    private async void OnLoadedAsync(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        try
        {
            ConfigureTitleBar();
            _viewModel.InitializeInstallerLauncher(PickManualInstallerFolderAsync);
            RootGrid.Focus(Microsoft.UI.Xaml.FocusState.Programmatic);

            await _auditService.EnsureAppInstallEventAsync();
            await _auditService.SendPendingAsync();
            await _viewModel.InitializeAsync();
            await Task.Yield();
            _ = RunDeferredStartupChecksAsync();
        }
        catch (Exception ex)
        {
            _viewModel.StatusText = $"Erro: {ex.Message}";
            _viewModel.HomeStatus.ReportPrograms(0, 0, 0, 0);
            _viewModel.HomeStatus.ReportLicense(null);
        }
    }

    private async Task RunDeferredStartupChecksAsync()
    {
        try
        {
            await _viewModel.RefreshLeitorRuntimeStatusAsync();
            _leitorRuntimeStatusTimer.Start();
            _configAuditoriaUiService ??= new ConfigAuditoriaUiService(() => XamlRoot, () => ConfigAuditoriaPanel);
            _viewModel.InitializeConfigAuditoria(_configAuditoriaUiService);
        }
        catch (Exception ex)
        {
            _viewModel.StatusText = $"Falha ao concluir verificações iniciais: {ex.Message}";
        }
        // These are the same startup checks; the Home only reads their results.
        try
        {
            await _viewModel.RefreshInstallerStatesAsync();
            var items = _viewModel.InstallerLauncher?.Groups
                .SelectMany(group => group.Items)
                .Where(item => !item.IsBrowserExtensionItem)
                .ToArray() ?? [];
            var checkedItems = items.Where(item => item.IsStateLoaded && !item.HasStateCheckFailed).ToArray();
            _viewModel.HomeStatus.ReportPrograms(
                checkedItems.Count(item => item.IsInstalled),
                checkedItems.Count(item => item.IsInstalled && !item.IsUpToDate),
                checkedItems.Count(item => !item.IsInstalled),
                items.Length - checkedItems.Length);
        }
        catch (Exception)
        {
            _viewModel.HomeStatus.ReportPrograms(0, 0, 0, 0);
        }

        try
        {
            ApplyBiometricLicenseSnapshot(await GetStartupLicenseSnapshotAsync());
        }
        catch (Exception)
        {
            _viewModel.HomeStatus.ReportLicense(null);
        }

        await CheckAppUpdateAsync(silentIfUpToDate: true);
    }

    private async void OnReleaseHistoryClick(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        var versions = new StackPanel { Spacing = 20 };
        foreach (var entry in ReleaseHistory.Entries)
        {
            var section = new StackPanel { Spacing = 6 };
            var title = new TextBlock
            {
                Text = $"Versão {entry.Version}",
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetHeadingLevel(title,
                Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level2);
            section.Children.Add(title);
            foreach (var change in entry.Changes)
            {
                section.Children.Add(new TextBlock
                {
                    Text = $"• {change}",
                    TextWrapping = Microsoft.UI.Xaml.TextWrapping.Wrap,
                });
            }
            versions.Children.Add(section);
        }

        var dialog = new ContentDialog
        {
            Title = "Histórico de atualizações",
            Content = new ScrollViewer
            {
                Content = versions,
                MaxHeight = 400,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            },
            CloseButtonText = "Fechar",
            XamlRoot = XamlRoot,
        };
        await dialog.ShowAsync();
    }

    private void OnHomeModuleClick(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string id })
            return;
        var selected = _viewModel.Modules.FirstOrDefault(module => module.Id == id);
        if (selected is null)
            return;

        SearchBox.Text = string.Empty;
        _viewModel.SearchQuery = string.Empty;
        _viewModel.SelectedModule = selected;
    }

    private void ConfigureTitleBar()
    {
        var window = App.MainWindow;
        if (window == null)
        {
            return;
        }

        window.ExtendsContentIntoTitleBar = true;
        window.SetTitleBar(TitleBarArea);

        var hwnd = WindowNative.GetWindowHandle(window);
        var windowId = Win32Interop.GetWindowIdFromWindow(hwnd);
        var appWindow = AppWindow.GetFromWindowId(windowId);
        var titleBar = appWindow.TitleBar;

        titleBar.ExtendsContentIntoTitleBar = true;
        titleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        titleBar.ButtonBackgroundColor = Colors.Transparent;
        titleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
        titleBar.ButtonHoverBackgroundColor = Color.FromArgb(30, 255, 255, 255);
        titleBar.ButtonPressedBackgroundColor = Color.FromArgb(60, 255, 255, 255);

        TitleBarArea.Margin = new Thickness(titleBar.LeftInset, 0, titleBar.RightInset, 0);
    }

    private void OnSearchTextChanged(object sender, AutoSuggestBoxTextChangedEventArgs e)
    {
        if (e.Reason != AutoSuggestionBoxTextChangeReason.UserInput)
        {
            return;
        }

        _viewModel.SearchQuery = SearchBox.Text ?? string.Empty;
    }

    private async Task ShowMessageAsync(string message, string title = "Gerenciador")
    {
        var dialog = new ContentDialog
        {
            Title = title,
            Content = message,
            CloseButtonText = "Fechar",
            XamlRoot = XamlRoot,
        };
        await dialog.ShowAsync();
    }

    private async void OnBiometriaStatusClick(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        _viewModel.IsBiometriaBusy = true;
        _viewModel.BiometriaResultText = "";
        _viewModel.BiometriaStatusText = "Verificando leitora biométrica...";
        try
        {
            var result = await _biometriaService.CheckStatusAsync();
            _viewModel.BiometriaStatusText = result.Success ? "Leitora pronta." : "Leitora indisponível.";
            _viewModel.BiometriaResultText = result.Message;
            _viewModel.UpdateBiometriaResult(result);
        }
        catch (Exception ex)
        {
            _viewModel.BiometriaStatusText = "Falha ao verificar.";
            _viewModel.BiometriaResultText = ex.Message;
            _viewModel.UpdateBiometriaResult(new BiometriaService.BiometriaResult(false, ex.Message, null, null, null));
        }
        finally
        {
            _viewModel.IsBiometriaBusy = false;
        }
    }

    private async void OnBiometriaCaptureClick(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        _viewModel.IsBiometriaBusy = true;
        _viewModel.BiometriaResultText = "";
        _viewModel.BiometriaStatusText = "Capturando biometria...";
        try
        {
            var timeout = Math.Clamp(_viewModel.BiometriaTimeoutMs, 5000, 60000);
            var result = await _biometriaService.CaptureAsync(timeout);
            _viewModel.BiometriaStatusText = result.Success ? "Captura concluida." : "Falha na captura.";
            _viewModel.BiometriaResultText = result.Message;
            _viewModel.UpdateBiometriaResult(result);
        }
        catch (Exception ex)
        {
            _viewModel.BiometriaStatusText = "Falha na captura.";
            _viewModel.BiometriaResultText = ex.Message;
            _viewModel.UpdateBiometriaResult(new BiometriaService.BiometriaResult(false, ex.Message, null, null, null));
        }
        finally
        {
            _viewModel.IsBiometriaBusy = false;
        }
    }

    private async void OnOpenUsefulLinkClick(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        if (sender is not Button button || button.Tag is not string url || string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        try
        {
            var started = Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true,
            });

            if (started == null)
            {
                await ShowMessageAsync("Nao foi possivel abrir o link selecionado.", "Links uteis");
            }
        }
        catch (Exception ex)
        {
            await ShowMessageAsync($"Falha ao abrir link: {ex.Message}", "Links uteis");
        }
    }

    private async void OnCopyUsefulLinkClick(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        if (sender is not Button button || button.Tag is not string url || string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        try
        {
            var package = new DataPackage();
            package.SetText(url);
            Clipboard.SetContent(package);
            Clipboard.Flush();
            _viewModel.UsefulLinksStatusText = "Link copiado para a area de transferencia.";
        }
        catch (Exception ex)
        {
            await ShowMessageAsync($"Falha ao copiar link: {ex.Message}", "Links uteis");
        }
    }

    private async void OnCheckAppUpdateClick(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        await CheckAppUpdateAsync(silentIfUpToDate: false, searchOnly: !_hasAppUpdate);
    }

    public Task CheckForUpdatesFromTrayAsync()
        => CheckAppUpdateAsync(silentIfUpToDate: false);

    private async Task CheckAppUpdateAsync(bool silentIfUpToDate, bool searchOnly = false)
    {
        if (_checkingAppUpdate)
        {
            return;
        }

        _checkingAppUpdate = true;
        try
        {
            var check = await _appUpdateService.CheckForUpdateAsync();
            _hasAppUpdate = check.HasUpdate;
            AppUpdateButton.Content = _hasAppUpdate ? "Atualizar" : "Buscar atualização";

            if (!check.HasUpdate)
            {
                if (!silentIfUpToDate)
                {
                    await ShowMessageAsync(check.Message ?? "Nenhuma atualização disponível.", "Atualização do aplicativo");
                }
                return;
            }

            if (silentIfUpToDate)
            {
                return;
            }

            if (searchOnly)
            {
                _viewModel.StatusText = $"Versão {check.LatestVersion} disponível.";
                return;
            }

            var dialog = new ContentDialog
            {
                Title = "Uma nova versão está disponível",
                Content = CreateUpdateDialogContent(check),
                PrimaryButtonText = "Atualizar agora",
                CloseButtonText = "Depois",
                DefaultButton = ContentDialogButton.Primary,
                XamlRoot = XamlRoot,
            };

            var result = await dialog.ShowAsync();
            if (result != ContentDialogResult.Primary)
            {
                return;
            }

            var applyResult = await _appUpdateService.StartUpdateAsync(check);
            if (applyResult.Success)
            {
                _viewModel.StatusText = applyResult.Message;
                // The verified installer requests shutdown once it is ready; keep the app
                // available if the user dismisses Windows elevation before that point.
                return;
            }

            await ShowMessageAsync(applyResult.Message, "Atualizacao do aplicativo");
        }
        catch (Exception ex)
        {
            await ShowMessageAsync($"Falha ao verificar atualizacao: {ex.Message}", "Atualizacao do aplicativo");
        }
        finally
        {
            _checkingAppUpdate = false;
        }
    }

    private static UIElement CreateUpdateDialogContent(AppUpdateCheckResult check)
    {
        var content = new StackPanel { Spacing = 16, MaxWidth = 520 };
        content.Children.Add(new TextBlock
        {
            Text = $"Versão {check.LatestVersion}",
            FontSize = 20,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
        });

        var versionInfo = new StackPanel { Spacing = 4 };
        versionInfo.Children.Add(CreateUpdateMetadata("Versão instalada", check.CurrentVersion));
        if (DateTimeOffset.TryParse(check.PublishedAt, out var publishedAt))
        {
            versionInfo.Children.Add(CreateUpdateMetadata("Disponibilizada em", publishedAt.ToLocalTime().ToString("dd/MM/yyyy 'às' HH:mm")));
        }
        content.Children.Add(versionInfo);

        var notes = FormatReleaseNotes(check.Notes);
        if (notes.Count > 0)
        {
            var notesPanel = new StackPanel { Spacing = 6 };
            notesPanel.Children.Add(new TextBlock { Text = "Novidades", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
            foreach (var note in notes)
            {
                notesPanel.Children.Add(new TextBlock
                {
                    Text = $"•  {note}",
                    TextWrapping = Microsoft.UI.Xaml.TextWrapping.Wrap,
                    IsTextSelectionEnabled = true,
                });
            }
            content.Children.Add(notesPanel);
        }

        content.Children.Add(new TextBlock
        {
            Text = "Deseja instalar esta atualização agora?",
            Margin = new Thickness(0, 4, 0, 0),
            TextWrapping = Microsoft.UI.Xaml.TextWrapping.Wrap,
        });
        return content;
    }

    private static TextBlock CreateUpdateMetadata(string label, string value)
        => new()
        {
            Text = $"{label}: {value}",
            Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            IsTextSelectionEnabled = true,
        };

    private static List<string> FormatReleaseNotes(string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown)) return new List<string>();

        var notes = new List<string>();
        foreach (var rawLine in markdown.Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;

            line = System.Text.RegularExpressions.Regex.Replace(line, "\\[([^\\]]+)\\]\\((https?://[^ )]+)\\)", "$1");
            line = System.Text.RegularExpressions.Regex.Replace(line, "https?://\\S+", string.Empty).Trim();
            line = line.TrimStart('*', '-', '+', ' ', '\t').Trim();
            line = line.Replace("**", string.Empty, StringComparison.Ordinal)
                .Replace("__", string.Empty, StringComparison.Ordinal)
                .Replace("`", string.Empty, StringComparison.Ordinal)
                .Trim();
            if (line.Length > 0) notes.Add(line);
            if (notes.Count == 8) break;
        }
        return notes;
    }

    private async Task<string?> PickManualInstallerFolderAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var picker = new FolderPicker();
        picker.FileTypeFilter.Add("*");

        var window = App.MainWindow;
        if (window == null)
        {
            return null;
        }

        var hwnd = WindowNative.GetWindowHandle(window);
        InitializeWithWindow.Initialize(picker, hwnd);

        var folder = await picker.PickSingleFolderAsync();
        return folder?.Path;
    }

    private Task<BiometricLicenseBackupService.LicenseStatusSnapshot> GetStartupLicenseSnapshotAsync()
        => _startupLicenseTask ??= Task.Run(_biometricLicenseBackupService.GetStatusSnapshot);

    private async Task RefreshBiometricLicenseStatusAsync(string? message = null)
        => ApplyBiometricLicenseSnapshot(await Task.Run(_biometricLicenseBackupService.GetStatusSnapshot), message);

    private void ApplyBiometricLicenseSnapshot(BiometricLicenseBackupService.LicenseStatusSnapshot snapshot,
        string? message = null)
    {
        _viewModel.HomeStatus.ReportLicense(snapshot.IsInstalled, snapshot.HasBackup);
        _viewModel.UpdateBiometricLicenseStatus(snapshot.IsInstalled, snapshot.HasBackup, message);
        _viewModel.UpdateBiometricLicenseMetadata(
            snapshot.DetectedFilePath,
            snapshot.LastWriteTime);
    }

    private const string BiometricCertificateCorrectedText = "Certificado do Biometric Corrigido";
    private const string BiometricCertificateRepairText = "Corrigir certificado do Biometric";
    private const string BiometricCertificateNeedsRepairText = "Requer confirmação para corrigir";
    private bool _biometricCertificateCheckedOnOpen;

    internal async Task CheckBiometricCertificateOnOpenAsync()
    {
        if (_biometricCertificateCheckedOnOpen)
            return;

        _biometricCertificateCheckedOnOpen = true;
        BiometricCertificateStatus.Text = "Verificando o certificado do Biometric…";
        try
        {
            var license = await GetStartupLicenseSnapshotAsync();
            var status = await Task.Run(() => BiometricCertificateRepairService.CheckWithLicenseAsync(
                () => license.IsInstalled, BiometricCertificateRepairService.CheckAsync));

            switch (status)
            {
                case null:
                    ShowBiometricCertificateNotApplicable();
                    break;
                case BiometricCertificateRepairService.TlsStatus.Trusted:
                    ShowBiometricCertificateStatus(corrected: true, "O Windows já aceita o certificado do Biometric.");
                    break;
                case BiometricCertificateRepairService.TlsStatus.MissingExpectedRoot:
                    ShowBiometricCertificateStatus(corrected: false,
                        "O Windows pedirá sua confirmação para confiar no certificado usado pelo Biometric neste computador.",
                        requiresConfirmation: true);
                    break;
                default:
                    _viewModel.HomeStatus.ReportCertificate(HomeStatusViewModel.Unavailable);
                    BiometricCertificateStatus.Text = "Não foi possível validar o HTTPS do Biometric. Nenhum certificado foi importado.";
                    break;
            }
        }
        catch (Exception ex)
        {
            _viewModel.HomeStatus.ReportCertificate(HomeStatusViewModel.Unavailable);
            BiometricCertificateStatus.Text = ex.Message;
        }
    }

    private Task<string?> TryRepairBiometricCertificateAsync()
        => Task.Run(() => BiometricCertificateRepairService.TryRepairWithLicenseAsync(
            () => _biometricLicenseBackupService.GetStatusSnapshot().IsInstalled,
            BiometricCertificateRepairService.RepairAsync));

    private void ShowBiometricCertificateNotApplicable()
    {
        _viewModel.HomeStatus.ReportCertificate("Não verificado · licença não detectada");
        BiometricCertificateStatus.Text = "Licença biométrica não detectada. Nenhum certificado foi importado.";
        BiometricCertificateRepairButton.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
    }

    private void ShowBiometricCertificateStatus(bool corrected, string message, bool requiresConfirmation = false)
    {
        _viewModel.HomeStatus.ReportCertificate(corrected
            ? "Confiável no Windows"
            : (requiresConfirmation ? BiometricCertificateNeedsRepairText : HomeStatusViewModel.Unavailable));
        BiometricCertificateStatus.Text = message;
        BiometricCertificateRepairButton.Content = corrected
            ? BiometricCertificateCorrectedText
            : BiometricCertificateRepairText;
        BiometricCertificateRepairButton.IsEnabled = !corrected;
        BiometricCertificateRepairButton.Visibility = Microsoft.UI.Xaml.Visibility.Visible;
    }

    private async void OnBiometricCertificateRepairClick(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        if (sender is not Button button || !button.IsEnabled)
            return;

        button.IsEnabled = false;
        var corrected = false;
        try
        {
            var status = await BiometricCertificateRepairService.CheckAsync();
            if (status == BiometricCertificateRepairService.TlsStatus.Trusted)
            {
                corrected = true;
                ShowBiometricCertificateStatus(corrected, "O Windows já aceita o certificado do Biometric. Nada foi alterado.");
                return;
            }
            if (status != BiometricCertificateRepairService.TlsStatus.MissingExpectedRoot)
            {
                ShowBiometricCertificateStatus(corrected: false, "O certificado do serviço não corresponde à cadeia esperada do Biometric. Nada foi instalado.");
                return;
            }

            _viewModel.HomeStatus.ReportCertificate(BiometricCertificateNeedsRepairText);
            var confirmation = new ContentDialog
            {
                Title = "Corrigir certificado do Biometric?",
                Content = new TextBlock
                {
                    Text = "O certificado apresentado pelo Biometric corresponde à cadeia esperada. "
                        + "Ao continuar, o Windows pedirá sua confirmação para confiar na AC Desenvolvimento Certisign. "
                        + "A alteração vale apenas para o seu usuário.",
                    TextWrapping = Microsoft.UI.Xaml.TextWrapping.Wrap,
                },
                PrimaryButtonText = "Instalar certificado",
                CloseButtonText = "Cancelar",
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = XamlRoot
            };

            if (await confirmation.ShowAsync() == ContentDialogResult.Primary)
            {
                var message = await TryRepairBiometricCertificateAsync();
                if (message is null)
                    ShowBiometricCertificateNotApplicable();
                else
                {
                    corrected = true;
                    ShowBiometricCertificateStatus(corrected, message);
                }
            }
        }
        catch (Exception ex)
        {
            ShowBiometricCertificateStatus(corrected: false, ex.Message);
        }
        finally
        {
            button.IsEnabled = !corrected;
        }
    }

    private async void OnBiometricLicenseStatusRefreshClick(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        await RefreshBiometricLicenseStatusAsync();
    }

    private void OnToggleBiometricDetailsClick(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        _viewModel.IsBiometricDetailsExpanded = !_viewModel.IsBiometricDetailsExpanded;
    }

    private async void OnBiometricLicenseBackupClick(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        try
        {
            var result = await _biometricLicenseBackupService.BackupLocalAsync();
            await RefreshBiometricLicenseStatusAsync(result.Message);
        }
        catch (Exception ex)
        {
            await RefreshBiometricLicenseStatusAsync($"Falha ao executar backup: {ex.Message}");
        }
    }

    private async void OnBiometricLicenseRestoreClick(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        try
        {
            var result = await _biometricLicenseBackupService.RestoreLocalAsync();
            await RefreshBiometricLicenseStatusAsync(result.Message);
        }
        catch (Exception ex)
        {
            await RefreshBiometricLicenseStatusAsync($"Falha ao restaurar backup: {ex.Message}");
        }
    }
}
