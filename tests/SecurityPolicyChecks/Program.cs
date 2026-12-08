using GerenciadorIcpBrasil.Security;

var failures = new List<string>();

static void Check(List<string> failures, bool condition, string description)
{
    if (!condition)
    {
        failures.Add(description);
    }
}

var elevatedCategories = new[]
{
    "login-remoto",
    "windows-update",
    "senha-forte",
    "bloqueio-conta",
    "auditoria-estacoes",
    "contas-usuarios",
    "visualizador-eventos",
    "firewall",
    "sincronismo-hora",
    "integridade",
    "criptografia"
};

foreach (var category in elevatedCategories)
{
    Check(failures, SecurityPolicy.RequiresElevation(category), $"Categoria elevada ausente: {category}");
}

foreach (var category in new[] { "senha-forte", "bloqueio-conta", "auditoria-estacoes", "firewall" })
{
    Check(failures, SecurityPolicy.RequiresElevatedAssessment(category), $"Verificação elevada ausente: {category}");
}

foreach (var category in new[] { "", "windows-update", "desconhecida", "../senha-forte" })
{
    Check(failures, !SecurityPolicy.RequiresElevatedAssessment(category), $"Verificação elevada inválida aceita: {category}");
}

foreach (var category in new[] { "", " ", "antivirus", "protecao-tela", "desconhecida", "../windows-update", "windows-update.exe" })
{
    Check(failures, !SecurityPolicy.RequiresElevation(category), $"Categoria inválida aceita: {category}");
}

Check(failures, SecurityPolicy.ShouldAutomaticallyInstallWindowsUpdate(false, false, true, "Atualização cumulativa do Windows 11"), "Atualização recomendada foi rejeitada.");
Check(failures, !SecurityPolicy.ShouldAutomaticallyInstallWindowsUpdate(true, false, true, "Atualização oculta"), "Atualização oculta foi aceita.");
Check(failures, !SecurityPolicy.ShouldAutomaticallyInstallWindowsUpdate(false, true, true, "Atualização beta"), "Atualização beta foi aceita.");
Check(failures, !SecurityPolicy.ShouldAutomaticallyInstallWindowsUpdate(false, false, false, "Atualização opcional"), "Atualização opcional foi aceita.");
Check(failures, !SecurityPolicy.ShouldAutomaticallyInstallWindowsUpdate(false, false, true, "2026-09 Cumulative Update Preview"), "Atualização Preview foi aceita.");
Check(failures, !SecurityPolicy.ShouldAutomaticallyInstallWindowsUpdate(false, false, true, "Pré-visualização de atualização cumulativa"), "Pré-visualização foi aceita.");
Check(failures, !SecurityPolicy.ShouldAutomaticallyInstallWindowsUpdate(false, false, true, "Feature update to Windows 11, version 26H2"), "Atualização de recurso foi aceita.");
Check(failures, !SecurityPolicy.ShouldAutomaticallyInstallWindowsUpdate(false, false, true, null), "Atualização sem título foi aceita.");

var root = args.Length == 1
    ? Path.GetFullPath(args[0])
    : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

var mainManifest = File.ReadAllText(Path.Combine(root, "app.manifest"));
var helperManifest = File.ReadAllText(Path.Combine(root, "Helpers", "ElevatedConfiguration", "app.manifest"));
var helperService = File.ReadAllText(Path.Combine(root, "Helpers", "ElevatedConfiguration", "Services", "ConfigurationAuditService.cs"));
var helperApp = File.ReadAllText(Path.Combine(root, "Helpers", "ElevatedConfiguration", "App.xaml.cs"));
var elevatedRunner = File.ReadAllText(Path.Combine(root, "Services", "ElevatedConfigurationRunner.cs"));
var backupService = File.ReadAllText(Path.Combine(root, "Features", "InstallerLauncher", "Services", "BiometricLicenseBackupService.cs"));
var auditService = File.ReadAllText(Path.Combine(root, "Services", "AuditService.cs"));
var updateService = File.ReadAllText(Path.Combine(root, "Services", "AppUpdateService.cs"));
var moduleCatalogService = File.ReadAllText(Path.Combine(root, "Services", "ModuleCatalogService.cs"));
var certificateBridgeService = File.ReadAllText(Path.Combine(root, "Services", "CertificateBridgeService.cs"));
var releaseScript = File.ReadAllText(Path.Combine(root, "scripts", "build-release.ps1"));
var releaseVerifier = File.ReadAllText(Path.Combine(root, "scripts", "verify-release.ps1"));
var mainProject = File.ReadAllText(Path.Combine(root, "GerenciadorIcpBrasil.csproj"));
var elevatedProject = File.ReadAllText(Path.Combine(root, "Helpers", "ElevatedConfiguration", "ConfigAuditoria.csproj"));
var installerScript = File.ReadAllText(Path.Combine(root, "installer", "GerenciadorICPBrasil.iss"));
var installerConsent = File.ReadAllText(Path.Combine(root, "installer", "consent.txt"));
var signPathApplication = File.ReadAllText(Path.Combine(root, ".signpath", "artifact-configurations", "application-v1.xml"));
var signPathInstaller = File.ReadAllText(Path.Combine(root, ".signpath", "artifact-configurations", "installer-v1.xml"));
var launchSettings = File.ReadAllText(Path.Combine(root, "Properties", "launchSettings.json"));
var ciWorkflow = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci.yml"));
var releaseWorkflow = File.ReadAllText(Path.Combine(root, ".github", "workflows", "release.yml"));
var installerManager = File.ReadAllText(Path.Combine(root, "Features", "InstallerLauncher", "Services", "InstallerManager.cs"));
var installerCatalog = File.ReadAllText(Path.Combine(root, "Features", "InstallerLauncher", "Services", "InstallerCatalogService.cs"));

Check(failures, mainManifest.Contains("requestedExecutionLevel level=\"asInvoker\"", StringComparison.Ordinal), "O app principal não está marcado como asInvoker.");
Check(failures, helperManifest.Contains("requestedExecutionLevel level=\"requireAdministrator\"", StringComparison.Ordinal), "O helper não está marcado como requireAdministrator.");
Check(failures, helperService.Contains("CreateUpdateDownloader", StringComparison.Ordinal), "O helper não contém download pela WUA.");
Check(failures, helperService.Contains("CreateUpdateInstaller", StringComparison.Ordinal), "O helper não contém instalação pela WUA.");
Check(failures, !helperService.Contains("powershell.exe", StringComparison.OrdinalIgnoreCase), "O helper contém execução de PowerShell.");
Check(failures, !helperService.Contains("UsoClient", StringComparison.OrdinalIgnoreCase), "O helper contém UsoClient.");
Check(failures, !helperService.Contains("sl Application /e:true", StringComparison.OrdinalIgnoreCase), "O helper ainda tenta habilitar indevidamente o log clássico Application.");
Check(failures, helperService.Contains("start W32Time", StringComparison.Ordinal), "O helper não inicia o serviço W32Time antes da configuração.");
Check(failures, helperService.Contains("/resync /rediscover", StringComparison.Ordinal), "O helper não solicita a redescoberta da fonte NTP.");
Check(failures, !helperService.Contains("ConfigureScreenSaverKey(Registry.CurrentUser.CreateSubKey(@\"Software\\Policies", StringComparison.Ordinal), "O helper ainda tenta gravar a proteção de tela em HKCU\\Software\\Policies.");
Check(failures, helperService.Contains("!ReferenceEquals(owner, dialog)", StringComparison.Ordinal), "O diálogo de contas não está protegido contra Owner autorreferente.");
Check(failures, helperService.Contains("return string.Join(", StringComparison.Ordinal) && helperService.Contains("$\"Contas ativas: {activeCount};", StringComparison.Ordinal), "O resumo de contas do helper não separa as informações por linha.");
Check(failures, helperApp.Contains("--evaluate-security-policies", StringComparison.Ordinal), "O helper não aceita a verificação administrativa restrita.");
Check(failures, helperApp.Contains("FileMode.CreateNew", StringComparison.Ordinal), "O helper não protege o arquivo de resposta contra sobrescrita.");
Check(failures, elevatedRunner.Contains("EvaluateSecurityPoliciesAsync", StringComparison.Ordinal), "O app principal não solicita a verificação administrativa.");
Check(failures, backupService.Contains("ProtectedData.Protect", StringComparison.Ordinal), "O backup biométrico local não utiliza a proteção do Windows.");
Check(failures, !backupService.Contains("HttpClient", StringComparison.Ordinal), "O backup biométrico ainda contém envio pela rede.");
Check(failures, !auditService.Contains("HttpClient", StringComparison.Ordinal), "A auditoria ainda contém envio pela rede.");
Check(failures, updateService.Contains("https://api.github.com/repos/", StringComparison.Ordinal) && updateService.Contains("/releases/latest", StringComparison.Ordinal), "O atualizador não consulta a release no GitHub.");
Check(failures, updateService.Contains("ValidateHashAsync", StringComparison.Ordinal), "O atualizador não valida o SHA-256 do instalador.");
Check(failures, updateService.Contains("ValidateDownloadUri", StringComparison.Ordinal), "O atualizador não restringe o endereço do instalador.");
Check(failures, updateService.Contains("TryGetSha256(asset.Digest", StringComparison.Ordinal), "O atualizador não usa o digest da release.");
Check(failures, updateService.Contains("AuthenticodeVerifier.VerifyOfficialRelease", StringComparison.Ordinal), "O atualizador não valida a assinatura do instalador.");
Check(failures, updateService.Contains("VerifyInstallerProduct", StringComparison.Ordinal), "O atualizador não verifica o produto do instalador.");
Check(failures, !File.Exists(Path.Combine(root, "modules.json")), "O catálogo remoto de módulos ainda existe.");
Check(failures, !moduleCatalogService.Contains("HttpClient", StringComparison.Ordinal), "O catálogo de funcionalidades ainda acessa atualizações remotas.");
Check(failures, !moduleCatalogService.Contains("packageUrl", StringComparison.OrdinalIgnoreCase), "O catálogo ainda contém pacotes independentes.");
Check(failures, certificateBridgeService.Contains("http://127.0.0.1", StringComparison.Ordinal), "A ponte de certificados não está limitada ao endereço local.");
Check(failures, certificateBridgeService.Contains("IsAllowedOrigin", StringComparison.Ordinal), "A ponte de certificados não valida a origem do navegador.");
Check(failures, certificateBridgeService.Contains("if (string.IsNullOrWhiteSpace(origin))", StringComparison.Ordinal) && certificateBridgeService.Contains("return false;", StringComparison.Ordinal), "A ponte de certificados ainda aceita requisições sem origem.");
Check(failures, certificateBridgeService.Contains("TryNormalizeChallenge", StringComparison.Ordinal), "A assinatura local não exige um desafio criptográfico.");
Check(failures, !File.ReadAllText(Path.Combine(root, "Helpers", "CertificateSelector", "Program.cs")).Contains("autenticacao-certificado", StringComparison.Ordinal), "O seletor ainda assina um texto fixo reutilizável.");
Check(failures, releaseScript.Contains("Helpers\\ElevatedConfiguration", StringComparison.Ordinal), "O build unificado não publica o executor administrativo.");
Check(failures, releaseScript.Contains("Helpers\\CertificateSelector", StringComparison.Ordinal), "O build unificado não publica o seletor de certificados.");
Check(failures, mainProject.Contains("CopyWinUiResourcesToPublish", StringComparison.Ordinal), "O projeto não publica os recursos WinUI compilados.");
Check(failures, mainProject.Contains("<WindowsAppSDKSelfContained>true</WindowsAppSDKSelfContained>", StringComparison.Ordinal), "O Windows App SDK não está configurado como self-contained.");
Check(failures, elevatedProject.Contains("<RuntimeIdentifiers>win-x64</RuntimeIdentifiers>", StringComparison.Ordinal), "O helper administrativo não restaura as dependências do runtime win-x64.");
Check(failures, releaseScript.Contains("GerenciadorIcpBrasil.csproj", StringComparison.Ordinal) && releaseScript.Contains("--self-contained true", StringComparison.Ordinal), "O aplicativo principal não é publicado como self-contained.");
Check(failures, releaseScript.Contains("ConfigAuditoria.csproj", StringComparison.Ordinal) && releaseScript.Contains("--self-contained true", StringComparison.Ordinal), "O helper administrativo não é publicado como self-contained.");
Check(failures, releaseVerifier.Contains("requiredSelfContainedFiles", StringComparison.Ordinal), "A validação da release não exige as dependências self-contained.");
Check(failures, releaseVerifier.Contains("GerenciadorIcpBrasil.pri", StringComparison.Ordinal), "A validação não exige o índice de recursos WinUI.");
Check(failures, releaseVerifier.Contains("Views\\MainPage.xbf", StringComparison.Ordinal), "A validação não exige o XAML compilado da tela principal.");
Check(failures, installerScript.Contains("AppPublisher=Rede ICP Brasil", StringComparison.Ordinal), "O instalador não informa o editor Rede ICP Brasil.");
Check(failures, !signPathApplication.Contains("Assistente ICP", StringComparison.OrdinalIgnoreCase), "A configuração SignPath do aplicativo ainda usa o nome antigo.");
Check(failures, !signPathInstaller.Contains("Assistente ICP", StringComparison.OrdinalIgnoreCase), "A configuração SignPath do instalador ainda usa o nome antigo.");
Check(failures, !launchSettings.Contains("MsixPackage", StringComparison.OrdinalIgnoreCase), "O perfil de execução ainda oferece empacotamento MSIX.");
Check(failures, !Directory.Exists(Path.Combine(root, "landing-yez")), "A pasta landing-yez ainda existe.");
Check(failures, installerScript.Contains("function PrepareToInstall", StringComparison.Ordinal) && installerScript.Contains("GerenciadorIcpBrasil.SingleInstance", StringComparison.Ordinal), "O instalador não solicita o encerramento do aplicativo antes da atualização.");
Check(failures, !installerScript.Contains("WebView2BootstrapperUrl", StringComparison.Ordinal), "O instalador ainda baixa o WebView2 Runtime.");
Check(failures, !installerScript.Contains("WindowsAppRuntimeInstallerUrl", StringComparison.Ordinal), "O instalador ainda baixa o Windows App Runtime.");
Check(failures, !installerScript.Contains("DotNetDesktopRuntimeInstallerUrl", StringComparison.Ordinal), "O instalador ainda baixa o .NET Desktop Runtime.");
Check(failures, installerConsent.Contains("não são baixados nem instalados separadamente", StringComparison.Ordinal), "O termo de aceite não informa a distribuição self-contained.");
Check(failures, !installerConsent.Contains("autoriza a instalação do Gerenciador ICP Brasil e de seus pré-requisitos", StringComparison.Ordinal), "O termo de aceite ainda solicita autorização para instalar pré-requisitos externos.");
Check(failures, installerManager.Contains("AuthenticodeVerifier.VerifyTrustedSignature", StringComparison.Ordinal), "O gerenciador executa instaladores sem validar a assinatura Authenticode.");
Check(failures, installerManager.Contains("FileShare.Read", StringComparison.Ordinal), "O gerenciador não bloqueia a troca do instalador entre validação e execução.");
Check(failures, installerCatalog.Contains("ExpectedPublisherNames", StringComparison.Ordinal), "O catálogo não vincula os instaladores aos editores esperados.");
Check(failures, !installerCatalog.Contains("AutomaticInstallerPath: \"winget.exe\"", StringComparison.Ordinal), "O Java ainda executa um winget não qualificado.");
Check(failures, updateService.Contains("using var executionLock", StringComparison.Ordinal), "O atualizador não bloqueia a troca do arquivo após a validação.");
Check(failures, !ciWorkflow.Contains("uses: actions/checkout@v", StringComparison.Ordinal) && !ciWorkflow.Contains("uses: actions/setup-dotnet@v", StringComparison.Ordinal), "O CI usa ações referenciadas por tags mutáveis.");
Check(failures, !releaseWorkflow.Contains("uses: actions/checkout@v", StringComparison.Ordinal) && !releaseWorkflow.Contains("uses: actions/setup-dotnet@v", StringComparison.Ordinal) && !releaseWorkflow.Contains("uses: actions/upload-artifact@v", StringComparison.Ordinal) && !releaseWorkflow.Contains("uses: signpath/github-action-submit-signing-request@v", StringComparison.Ordinal), "A release usa ações referenciadas por tags mutáveis.");

foreach (var code in new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 1223, 3010, -1 })
{
    var attempts = new List<bool>();
    var reopens = 0;
    var exit = GerenciadorIcpBrasil.Services.InstallerRetryPolicy.Run(silent =>
    {
        attempts.Add(silent);
        return silent ? code : 0;
    }, () => reopens++);
    Check(failures, attempts.SequenceEqual(code == 7 ? new[] { true, false } : new[] { true }),
        $"Sequência de instalação inesperada para código {code}.");
    Check(failures, reopens == (code == 0 ? 1 : 0), $"Reabertura inesperada para código {code}.");
    Check(failures, exit == (code == 7 ? 0 : code), $"Código final incorreto para {code}.");
}
var repeatCount = 0;
var repeatExit = GerenciadorIcpBrasil.Services.InstallerRetryPolicy.Run(_ => { repeatCount++; return 7; }, () => throw new InvalidOperationException("Reabertura após falha."));
Check(failures, repeatCount == 2 && repeatExit == 7, "A instalação interativa tentou repetir indefinidamente.");
var requiredSilentSwitches = new[] { "/VERYSILENT", "/SUPPRESSMSGBOXES", "/SP-", "/NORESTART", "/LOG", "/RESTARTEXITCODE=3010" };
var silentSwitches = GerenciadorIcpBrasil.Services.InstallerRetryPolicy.Arguments(true).Split(' ');
var interactiveSwitches = GerenciadorIcpBrasil.Services.InstallerRetryPolicy.Arguments(false).Split(' ');
Check(failures, requiredSilentSwitches.All(silentSwitches.Contains), "Parâmetros silenciosos incompletos.");
Check(failures, interactiveSwitches.SequenceEqual(new[] { "/NORESTART", "/LOG", "/RESTARTEXITCODE=3010" }),
    "A alternativa não pode ocultar a interface ou reiniciar o Windows.");

var certPath = Path.Combine(root, "Assets", "ac-desenvolvimento-certisign.cer");
var certBytes = File.ReadAllBytes(certPath);
Check(failures, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(certBytes)) ==
    "40C48D84FB0DF9D1C0C0D9B150DF4DD781AE5DB4D6EE56FEA8BD76FFF2AA6815",
    "O certificado empacotado não corresponde à raiz do Biometric.");
BiometricTlsChecks.Run((valid, message) => Check(failures, valid, message));

using (var labels = File.OpenRead(Path.Combine(root, "Views", "MainPage.xaml")))
{
    var search = new GerenciadorIcpBrasil.Services.ModuleSearch(labels);
    Check(failures, search.Prepare("java")("installer-launcher", ["Java Runtime (Desktop Oracle 64 bits)"]),
        "A busca não achou Java pelo nome do programa.");
    Check(failures, search.Prepare("BIOmétric")("biometric-license-status", []),
        "A busca não ignorou maiúsculas e acentos.");
    Check(failures, search.Prepare("auditoria estações")("config-auditoria", ["Auditoria nas estações de trabalho"]),
        "A busca não encontrou o título da categoria de auditoria.");
    Check(failures, search.Prepare("salvar evidencias")("config-auditoria", []),
        "A busca não indexou o texto real do botão da auditoria.");
    Check(failures, search.Prepare("certisign")("links-uteis", ["Portal Certisign"]),
        "A busca não encontrou o nome do link.");
    Check(failures, !search.Prepare("java")("config-auditoria", ["Sistema operacional"]),
        "O termo retornou módulo sem correspondência.");
    Check(failures, search.Prepare(" ")("sobre", []), "Uma busca vazia ocultou o módulo.");
    Check(failures, search.Prepare("JRE")("installer-launcher", []),
        "A busca não encontrou o sinônimo incluído no aplicativo.");
    Check(failures, !search.Prepare("JRE")("sobre", []),
        "Sinônimo de instalação apareceu em outro módulo.");
}

var releases = GerenciadorIcpBrasil.Models.ReleaseHistory.Entries;
var releaseVersions = releases.Select(entry => Version.Parse(entry.Version)).ToArray();
Check(failures, releaseVersions.Length > 1 && releaseVersions.Distinct().Count() == releaseVersions.Length &&
    releaseVersions.SequenceEqual(releaseVersions.OrderDescending()),
    "Histórico deve ter versões distintas, da mais nova à mais antiga.");
Check(failures, releases.All(entry => entry.Changes.Count > 0) &&
    releases[0].Changes.Take(2).All(change => GerenciadorIcpBrasil.Models.ReleaseHistory.Highlights.Contains(change)),
    "O resumo de novidades e o histórico devem compartilhar a mesma fonte.");

var home = new GerenciadorIcpBrasil.ViewModels.HomeStatusViewModel();
var loadingTransitions = 0;
home.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(home.IsLoading)) loadingTransitions++; };
Check(failures, home.IsLoading, "A tela inicial deve começar carregando o status.");
home.ReportPrograms(installed: 2, updates: 1, notDetected: 1, unavailable: 1);
Check(failures, home.IsLoading && home.Programs.Contains("2 de 3") && home.Programs.Contains("1 sem verificação"),
    "Uma falha de detecção não pode entrar na contagem de programas ausentes.");
home.ReportLicense(null);
Check(failures, home.IsLoading && home.License == GerenciadorIcpBrasil.ViewModels.HomeStatusViewModel.Unavailable,
    "Falha de leitura da licença deve ser diferente de não detectada.");
home.ReportCertificate("Confiável no Windows");
Check(failures, !home.IsLoading && loadingTransitions == 1, "A tela deve concluir após os três resultados.");
home.ReportLicense(false, hasBackup: true);
Check(failures, home.License == "Não detectada · backup disponível" && loadingTransitions == 1,
    "Uma atualização da licença não precisa reabrir o carregamento inicial.");

if (failures.Count > 0)
{
    Console.Error.WriteLine("Falha nas verificações de segurança:");
    foreach (var failure in failures)
    {
        Console.Error.WriteLine($"- {failure}");
    }

    return 1;
}

Console.WriteLine("Todas as verificações de segurança foram aprovadas.");
return 0;
