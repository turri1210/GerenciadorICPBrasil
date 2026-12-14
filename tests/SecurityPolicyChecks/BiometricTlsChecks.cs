using GerenciadorIcpBrasil.Modules.InstallerLauncher.Services;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

internal static class BiometricTlsChecks
{
    public static void Run(Action<bool, string> check)
    {
        var repairs = 0;
        Task<string> Repair()
        {
            repairs++;
            return Task.FromResult("repaired");
        }

        var noLicense = BiometricCertificateRepairService.TryRepairWithLicenseAsync(() => false, Repair).GetAwaiter().GetResult();
        check(noLicense is null && repairs == 0, "Sem licença, a verificação TLS e a importação não devem começar.");
        var withLicense = BiometricCertificateRepairService.TryRepairWithLicenseAsync(() => true, Repair).GetAwaiter().GetResult();
        check(withLicense == "repaired" && repairs == 1, "Com licença, a verificação deve ser chamada uma vez.");

        var probes = 0;
        Task<BiometricCertificateRepairService.TlsStatus> Probe(BiometricCertificateRepairService.TlsStatus result)
        {
            probes++;
            return Task.FromResult(result);
        }

        var missing = BiometricCertificateRepairService.TlsStatus.MissingExpectedRoot;
        var trusted = BiometricCertificateRepairService.TlsStatus.Trusted;
        var unexpected = BiometricCertificateRepairService.TlsStatus.UnexpectedCertificate;
        var repairCountBeforeChecks = repairs;
        check(BiometricCertificateRepairService.CheckWithLicenseAsync(() => false, () => Probe(missing)).GetAwaiter().GetResult() is null
            && probes == 0, "A abertura sem licença não deve consultar TLS.");
        foreach (var result in new[] { trusted, missing, unexpected })
            check(BiometricCertificateRepairService.CheckWithLicenseAsync(() => true, () => Probe(result)).GetAwaiter().GetResult() == result,
                "A abertura com licença deve reportar o status TLS sem importar.");
        check(probes == 3 && repairs == repairCountBeforeChecks, "A abertura só deve consultar TLS: jamais executar a importação.");

        var now = DateTimeOffset.UtcNow;
        using var caKey = RSA.Create(2048);
        using var otherKey = RSA.Create(2048);
        using var leafKey = RSA.Create(2048);
        var issuer = new CertificateRequest("CN=Biometric Synthetic CA", caKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        issuer.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 0, true));
        using var ca = issuer.CreateSelfSigned(now.AddDays(-4), now.AddDays(10));

        var other = new CertificateRequest("CN=Biometric Synthetic CA", otherKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        other.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 0, true));
        using var differentCa = other.CreateSelfSigned(now.AddDays(-4), now.AddDays(10));

        var request = new CertificateRequest("CN=localhost", leafKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName("localhost");
        request.CertificateExtensions.Add(san.Build());
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new("1.3.6.1.5.5.7.3.1") }, true));
        using var leaf = request.Create(ca, now.AddDays(-1), now.AddDays(3), [0x01]);
        using var expiredLeaf = request.Create(ca, now.AddDays(-3), now.AddDays(-2), [0x02]);
        using var observed = new X509Chain();
        observed.ChainPolicy.DisableCertificateDownloads = true;
        observed.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        check(!observed.Build(leaf), "A cadeia de teste não deveria estar no repositório real.");
        const SslPolicyErrors chainError = SslPolicyErrors.RemoteCertificateChainErrors;
        check(BiometricCertificateRepairService.MatchesExpectedChain(leaf, ca, chainError, observed), "Cadeia correspondente não foi aceita na pré-verificação.");
        check(!BiometricCertificateRepairService.MatchesExpectedChain(leaf, differentCa, chainError, observed), "Raiz com mesmo nome, mas chave diferente, foi aceita.");
        check(!BiometricCertificateRepairService.MatchesExpectedChain(leaf, ca, chainError | SslPolicyErrors.RemoteCertificateNameMismatch, observed), "Nome TLS incorreto foi aceito.");
        check(!BiometricCertificateRepairService.MatchesExpectedChain(leaf, ca, SslPolicyErrors.None, observed), "Conexão já confiável não deve provocar importação.");
        check(!BiometricCertificateRepairService.MatchesExpectedChain(expiredLeaf, ca, chainError, observed), "Certificado expirado foi aceito.");
        check(!BiometricCertificateRepairService.MatchesExpectedChain(ca, ca, chainError, observed), "Uma autoridade usada como certificado final foi aceita.");
    }
}
