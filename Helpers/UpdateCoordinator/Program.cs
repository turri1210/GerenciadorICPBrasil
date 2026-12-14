using GerenciadorIcpBrasil.Services;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

internal static class Program
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr owner, string text, string caption, uint type);

    private static int Main(string[] args)
    {
        if (args.Length != 3 || !Version.TryParse(args[0], out var version) ||
            version.Build < 0 || version.Revision >= 0 || version.ToString() != args[0] ||
            args[1].Length != 64 || !args[1].All(Uri.IsHexDigit) ||
            !Path.IsPathFullyQualified(args[2]))
            return 1;

        var installerPath = Path.Combine(AppContext.BaseDirectory, $"GerenciadorICPBrasilSetup-{version}.exe");
        try
        {
            // Hold the same verified file open across both attempts. Never run a substitute.
            using var executionLock = new FileStream(installerPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            var actualHash = SHA256.HashData(executionLock);
            if (!CryptographicOperations.FixedTimeEquals(actualHash, Convert.FromHexString(args[1])))
                throw new InvalidOperationException("O instalador não corresponde ao arquivo verificado pelo aplicativo.");
            AuthenticodeVerifier.VerifyOfficialRelease(installerPath);
            if (!string.Equals(FileVersionInfo.GetVersionInfo(installerPath).ProductVersion?.Trim(),
                    args[0], StringComparison.Ordinal))
                throw new InvalidOperationException("A versão do instalador não corresponde à atualização.");

            var code = InstallerRetryPolicy.Run(
                silent => RunInstaller(installerPath, silent),
                () => ReopenUpdatedApp(args[2], version));
            if (code is InstallerRetryPolicy.RestartRequired or 8)
                Show(code == 8
                    ? "O instalador não pôde continuar. Reinicie o Windows quando puder e tente novamente."
                    : "A atualização foi instalada. Reinicie o Windows quando puder para concluir.", 0x40);
            else if (code != 0 && !InstallerRetryPolicy.IsCancelled(code))
                Show($"A atualização não foi concluída (código {code}). Consulte o log do instalador na pasta temporária do Windows.", 0x10);
            return code;
        }
        catch (Exception ex)
        {
            Show($"Não foi possível concluir a atualização: {ex.Message}", 0x10);
            return 1;
        }
    }

    private static void ReopenUpdatedApp(string appDirectory, Version expectedVersion)
    {
        try
        {
            var appPath = Path.Combine(appDirectory, "GerenciadorIcpBrasil.exe");
            using var launchLock = new FileStream(appPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            AuthenticodeVerifier.VerifyOfficialRelease(appPath);

            var info = FileVersionInfo.GetVersionInfo(appPath);
            if (new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart, info.FilePrivatePart) !=
                new Version(expectedVersion.Major, expectedVersion.Minor, expectedVersion.Build, 0))
                throw new InvalidOperationException("A versão instalada não corresponde à atualização esperada.");

            // Start with the coordinator's existing user token, not the elevated installer's.
            using var app = Process.Start(new ProcessStartInfo
            {
                FileName = appPath,
                WorkingDirectory = appDirectory,
                UseShellExecute = false
            }) ?? throw new InvalidOperationException("O Windows não iniciou o aplicativo.");
        }
        catch (Exception ex)
        {
            Show($"A atualização foi concluída, mas o Gerenciador não pôde ser reaberto automaticamente. Abra-o pelo menu Iniciar.\n\n{ex.Message}", 0x30);
        }
    }

    private static int RunInstaller(string installerPath, bool silent)
    {
        try
        {
            using var installer = Process.Start(new ProcessStartInfo
            {
                FileName = installerPath,
                WorkingDirectory = AppContext.BaseDirectory,
                UseShellExecute = true,
                Verb = "runas",
                Arguments = InstallerRetryPolicy.Arguments(silent)
            }) ?? throw new InvalidOperationException("O Windows não iniciou o instalador.");
            installer.WaitForExit();
            return installer.ExitCode;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == InstallerRetryPolicy.UacCancelled)
        {
            return InstallerRetryPolicy.UacCancelled;
        }
    }

    private static void Show(string message, uint icon)
        => MessageBoxW(IntPtr.Zero, message, "Atualização do Gerenciador ICP Brasil", icon | 0x10000);
}
