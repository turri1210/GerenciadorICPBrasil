using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace GerenciadorIcpBrasil.Modules.InstallerLauncher.Services;

internal static class BiometricCertificateRepairService
{
    private const string ResourceName = "GerenciadorIcpBrasil.BiometricRoot.cer";
    private const string ExpectedRootSha256 = "40C48D84FB0DF9D1C0C0D9B150DF4DD781AE5DB4D6EE56FEA8BD76FFF2AA6815";
    private const string Host = "localhost";
    private const int Port = 65468;

    internal enum TlsStatus { Trusted, MissingExpectedRoot, UnexpectedCertificate }

    public static async Task<TlsStatus> CheckAsync()
    {
        using var root = LoadRoot();
        return await ProbeAsync(root).ConfigureAwait(false);
    }

    internal static async Task<TlsStatus?> CheckWithLicenseAsync(Func<bool> hasLicense, Func<Task<TlsStatus>> check)
        => hasLicense() ? await check().ConfigureAwait(false) : null;

    internal static async Task<string?> TryRepairWithLicenseAsync(Func<bool> hasLicense, Func<Task<string>> repair)
        => hasLicense() ? await repair().ConfigureAwait(false) : null;

    public static async Task<string> RepairAsync()
    {
        using var root = LoadRoot();
        var before = await ProbeAsync(root).ConfigureAwait(false);
        if (before == TlsStatus.Trusted)
            return "O certificado do Biometric já é aceito. Nada foi alterado.";
        if (before != TlsStatus.MissingExpectedRoot)
            throw new InvalidOperationException("O serviço não apresentou uma cadeia compatível. Nada foi alterado.");

        using var store = new X509Store(StoreName.Root, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadWrite);
        if (ContainsRoot(store, root))
            throw new InvalidOperationException("A raiz já está instalada neste usuário, mas o Windows ainda rejeita o certificado. Nada foi alterado.");

        store.Add(root);
        try
        {
            if (!ContainsRoot(store, root) || await ProbeAsync(root).ConfigureAwait(false) != TlsStatus.Trusted)
                throw new InvalidOperationException("O Windows ainda não aceitou o HTTPS do Biometric.");
            return "Certificado corrigido para este usuário. Abra o Biometric novamente no navegador e verifique se o aviso desapareceu.";
        }
        catch (Exception verificationError)
        {
            try
            {
                store.Remove(root);
                if (ContainsRoot(store, root))
                    throw new InvalidOperationException("O certificado ainda aparece no repositório deste usuário.");
            }
            catch (Exception rollbackError)
            {
                throw new InvalidOperationException("O HTTPS não foi validado e não foi possível confirmar a remoção do certificado recém-adicionado. Verifique o repositório do Usuário Atual.", rollbackError);
            }

            throw new InvalidOperationException("O HTTPS não foi validado; a importação foi desfeita.", verificationError);
        }
    }

    private static bool ContainsRoot(X509Store store, X509Certificate2 root)
        => store.Certificates.Find(X509FindType.FindByThumbprint, root.Thumbprint, validOnly: false).Count != 0;

    private static X509Certificate2 LoadRoot()
    {
        using var resource = typeof(BiometricCertificateRepairService).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException("A raiz oficial do Biometric não está disponível nesta instalação.");
        using var buffer = new MemoryStream();
        resource.CopyTo(buffer);
        var der = buffer.ToArray();
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(der), Convert.FromHexString(ExpectedRootSha256)) ||
            X509Certificate2.GetCertContentType(der) != X509ContentType.Cert)
            throw new InvalidOperationException("O certificado do pacote não corresponde à raiz esperada.");
        var root = new X509Certificate2(der);
        if (root.HasPrivateKey || !root.SubjectName.RawData.AsSpan().SequenceEqual(root.IssuerName.RawData) ||
            !IsCa(root) || DateTime.Now < root.NotBefore || DateTime.Now > root.NotAfter)
        {
            root.Dispose();
            throw new InvalidOperationException("A raiz do Biometric está inválida ou fora da validade.");
        }
        return root;
    }

    private static bool IsCa(X509Certificate2 certificate) => certificate.Extensions
        .OfType<X509BasicConstraintsExtension>().Any(extension => extension.CertificateAuthority);

    internal static bool MatchesExpectedChain(X509Certificate2 leaf, X509Certificate2 root,
        SslPolicyErrors errors, X509Chain? observedChain)
    {
        if (errors != SslPolicyErrors.RemoteCertificateChainErrors || observedChain is null || IsCa(leaf) ||
            !observedChain.ChainStatus.Any(s => s.Status != X509ChainStatusFlags.NoError) ||
            observedChain.ChainStatus.Any(s => (s.Status &
                ~(X509ChainStatusFlags.PartialChain | X509ChainStatusFlags.UntrustedRoot)) != 0))
            return false;

        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.CustomTrustStore.Add(root);
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        chain.ChainPolicy.DisableCertificateDownloads = true;
        chain.ChainPolicy.ApplicationPolicy.Add(new Oid("1.3.6.1.5.5.7.3.1"));
        foreach (var element in observedChain.ChainElements)
            chain.ChainPolicy.ExtraStore.Add(element.Certificate);

        return chain.Build(leaf) && chain.ChainElements.Count > 1 &&
            chain.ChainElements[chain.ChainElements.Count - 1].Certificate.RawData.AsSpan().SequenceEqual(root.RawData);
    }

    private static async Task<TlsStatus> ProbeAsync(X509Certificate2 root)
    {
        foreach (var address in new[] { IPAddress.IPv6Loopback, IPAddress.Loopback })
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            using var tcp = new TcpClient(address.AddressFamily);
            try
            {
                await tcp.ConnectAsync(address, Port, timeout.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is SocketException or OperationCanceledException)
            {
                continue;
            }

            var status = TlsStatus.UnexpectedCertificate;
            using var tls = new SslStream(tcp.GetStream(), leaveInnerStreamOpen: false,
                (_, peer, chain, errors) =>
                {
                    if (errors == SslPolicyErrors.None)
                        return true;
                    if (peer is not null)
                    {
                        using var leaf = new X509Certificate2(peer);
                        if (MatchesExpectedChain(leaf, root, errors, chain))
                            status = TlsStatus.MissingExpectedRoot;
                    }
                    // Observe the certificate, but still reject any untrusted TLS connection.
                    return false;
                });
            try
            {
                await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
                {
                    TargetHost = Host
                }, timeout.Token).ConfigureAwait(false);
                return TlsStatus.Trusted;
            }
            catch (AuthenticationException)
            {
                return status;
            }
        }

        throw new InvalidOperationException("O Biometric não está respondendo em localhost:65468. Confirme se o serviço está em execução.");
    }
}
