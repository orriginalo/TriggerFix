using System.Diagnostics;
using System.Security.Cryptography;
using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Exceptions;

namespace TriggerFix;

internal sealed record DriverSetup(string Name, string Url, string Sha256)
{
    public static readonly DriverSetup ViGEmBus = new(
        "ViGEmBus",
        "https://github.com/nefarius/ViGEmBus/releases/download/v1.22.0/ViGEmBus_1.22.0_x64_x86_arm64.exe",
        "89220A7865076B342892F98865F3499FB7C4CFD673159E89D352C360FD014C6A");

    public static readonly DriverSetup HidHide = new(
        "HidHide",
        "https://github.com/nefarius/HidHide/releases/download/v1.5.230.0/HidHide_1.5.230_x64.exe",
        "F4BBBCB82E6258641B887C74BC81C4C5F66E4AA811808DFC304347687B7605F6");

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(3) };

    public static bool BusAvailable()
    {
        try
        {
            using var client = new ViGEmClient();
            return true;
        }
        catch (VigemBusNotFoundException)
        {
            return false;
        }
    }

    public static string? HidHideConfigPath()
    {
        string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "Nefarius Software Solutions", "HidHide");
        return new[] { Path.Combine(root, "x64", "HidHideClient.exe"), Path.Combine(root, "HidHideClient.exe") }
            .FirstOrDefault(File.Exists);
    }

    public async Task<bool> InstallAsync(IProgress<string> progress)
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("TriggerFix-");
        string path = Path.Combine(temp.FullName, Name + ".exe");
        try
        {
            progress.Report($"Загрузка {Name}…");
            using (var response = await Http.GetAsync(Url))
            {
                response.EnsureSuccessStatusCode();
                await using var destination = File.Create(path);
                await response.Content.CopyToAsync(destination);
            }

            progress.Report($"Проверка установщика {Name}…");
            // Hold the read lock while verifying and running the installer.
            await using var downloaded = File.OpenRead(path);
            string actual = Convert.ToHexString(await SHA256.HashDataAsync(downloaded));
            if (!actual.Equals(Sha256, StringComparison.Ordinal))
                throw new InvalidDataException("Контрольная сумма установщика не совпала.");
            await VerifySignatureAsync(path);

            progress.Report($"Подтвердите установку {Name} в запросе Windows.");
            var launch = new ProcessStartInfo(path, "/exenoui /qn /norestart")
            {
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = Environment.SystemDirectory,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            using var installer = Process.Start(launch) ?? throw new InvalidOperationException("Установщик не запустился.");
            await installer.WaitForExitAsync();
            return installer.ExitCode switch
            {
                0 => false,
                3010 or 1641 => true,
                _ => throw new InvalidOperationException($"Установщик завершился с кодом {installer.ExitCode}.")
            };
        }
        finally
        {
            try { temp.Delete(recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Debug.WriteLine(ex); }
        }
    }

    private static async Task VerifySignatureAsync(string path)
    {
        var launch = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,
            "WindowsPowerShell", "v1.0", "powershell.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true
        };
        launch.ArgumentList.Add("-NoProfile");
        launch.ArgumentList.Add("-NonInteractive");
        launch.ArgumentList.Add("-Command");
        launch.ArgumentList.Add("if ((Get-AuthenticodeSignature -LiteralPath $env:TRIGGERFIX_INSTALLER).Status -eq 'Valid') { exit 0 }; exit 1");
        launch.Environment["TRIGGERFIX_INSTALLER"] = path;
        using var verifier = Process.Start(launch) ?? throw new InvalidOperationException("Проверка подписи не запустилась.");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try
        {
            await verifier.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            try { verifier.Kill(); }
            catch (InvalidOperationException) { }
            throw new TimeoutException("Windows не успела проверить подпись установщика.");
        }
        if (verifier.ExitCode != 0)
            throw new InvalidDataException("Windows не подтвердила подпись установщика.");
    }
}
