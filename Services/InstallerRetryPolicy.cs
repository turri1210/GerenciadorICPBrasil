namespace GerenciadorIcpBrasil.Services;

internal static class InstallerRetryPolicy
{
    public const int RestartRequired = 3010;
    public const int UacCancelled = 1223;

    public static string Arguments(bool silent) => silent
        ? "/VERYSILENT /SUPPRESSMSGBOXES /SP- /NORESTART /LOG /RESTARTEXITCODE=3010"
        : "/NORESTART /LOG /RESTARTEXITCODE=3010";

    public static bool IsCancelled(int code) => code is 2 or 5 or UacCancelled;

    // Inno Setup 7 is a pre-installation block (e.g. the application could not be closed).
    // Do not relaunch after cancellation, a required reboot, or a potentially partial install.
    public static bool ShouldOpenInteractive(int silentExitCode) => silentExitCode == 7;

    public static int Run(Func<bool, int> launch, Action onSilentSuccess)
    {
        var silentExitCode = launch(true);
        if (silentExitCode == 0)
            onSilentSuccess();

        return ShouldOpenInteractive(silentExitCode) ? launch(false) : silentExitCode;
    }
}
