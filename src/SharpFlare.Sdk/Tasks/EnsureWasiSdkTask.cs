using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace SharpFlare.Sdk.Tasks;

/// <summary>
/// Resolves <c>WASI_SDK_PATH</c> for .NET 12 NativeAOT WASI builds, automatically downloading
/// and caching the official <c>wasi-sdk</c> release under <c>~/.wasi-sdk/&lt;version&gt;</c> when unset.
/// </summary>
public sealed class EnsureWasiSdkTask : Microsoft.Build.Utilities.Task
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(10) };

    public string ExplicitWasiSdkPath { get; set; } = string.Empty;

    [Required]
    public string WasiSdkVersion { get; set; } = "34.0";

    public bool AutoDownload { get; set; } = true;

    [Output]
    public string ResolvedWasiSdkPath { get; set; } = string.Empty;

    public override bool Execute()
    {
        try
        {
            var exeSuffix = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? ".exe" : string.Empty;

            if (!string.IsNullOrWhiteSpace(ExplicitWasiSdkPath))
            {
                var fullExplicit = Path.GetFullPath(ExplicitWasiSdkPath);
                var explicitClang = Path.Combine(fullExplicit, "bin", "clang" + exeSuffix);
                if (!File.Exists(explicitClang))
                {
                    Log.LogError($"SharpFlare: WASI_SDK_PATH '{fullExplicit}' does not contain '{explicitClang}'.");
                    return false;
                }
                ResolvedWasiSdkPath = fullExplicit;
                return true;
            }

            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (string.IsNullOrWhiteSpace(home))
            {
                home = Path.GetTempPath();
            }

            var cacheRoot = Path.Combine(home, ".wasi-sdk");
            var installDir = Path.Combine(cacheRoot, WasiSdkVersion);
            var clangPath = Path.Combine(installDir, "bin", "clang" + exeSuffix);

            if (File.Exists(clangPath))
            {
                ResolvedWasiSdkPath = installDir;
                return true;
            }

            if (!AutoDownload)
            {
                Log.LogError($"SharpFlare: WASI_SDK_PATH is not set and WASI SDK {WasiSdkVersion} was not found at '{installDir}'.");
                return false;
            }

            Directory.CreateDirectory(cacheRoot);
            var lockPath = Path.Combine(cacheRoot, $"wasi-sdk-{WasiSdkVersion}.lock");
            using var lockStream = AcquireFileLock(lockPath);

            if (File.Exists(clangPath))
            {
                ResolvedWasiSdkPath = installDir;
                return true;
            }

            var major = WasiSdkVersion.Split('.')[0];
            var osName = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                ? "windows"
                : (RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? "macos" : "linux");
            var archName = RuntimeInformation.OSArchitecture == Architecture.Arm64 && osName != "windows"
                ? "arm64"
                : "x86_64";

            var url = $"https://github.com/WebAssembly/wasi-sdk/releases/download/wasi-sdk-{major}/wasi-sdk-{WasiSdkVersion}-{archName}-{osName}.tar.gz";
            Log.LogMessage(MessageImportance.High, $"SharpFlare: Acquiring WASI SDK {WasiSdkVersion} from '{url}'...");

            var stagingDir = Path.Combine(cacheRoot, $".staging-{WasiSdkVersion}-{Guid.NewGuid():N}");
            var archivePath = stagingDir + ".tar.gz";
            Directory.CreateDirectory(stagingDir);

            try
            {
                using (var response = Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult())
                {
                    response.EnsureSuccessStatusCode();
                    using var fs = new FileStream(archivePath, FileMode.Create, FileAccess.Write, FileShare.None);
                    response.Content.CopyToAsync(fs).GetAwaiter().GetResult();
                }

                var psi = new ProcessStartInfo("tar")
                {
                    Arguments = $"-xzf \"{archivePath}\" -C \"{stagingDir}\" --strip-components=1",
                    UseShellExecute = false,
                    RedirectStandardError = true,
                    RedirectStandardOutput = true,
                };
                using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start 'tar' to extract WASI SDK.");
                var stderr = proc.StandardError.ReadToEnd();
                proc.WaitForExit();
                if (proc.ExitCode != 0)
                {
                    Log.LogError($"SharpFlare: Failed to extract WASI SDK archive (exit code {proc.ExitCode}): {stderr}");
                    return false;
                }

                if (Directory.Exists(installDir))
                {
                    Directory.Delete(installDir, recursive: true);
                }
                Directory.Move(stagingDir, installDir);
            }
            finally
            {
                try { if (File.Exists(archivePath)) File.Delete(archivePath); } catch { }
                try { if (Directory.Exists(stagingDir)) Directory.Delete(stagingDir, recursive: true); } catch { }
            }

            ResolvedWasiSdkPath = installDir;
            Log.LogMessage(MessageImportance.High, $"SharpFlare: Installed WASI SDK {WasiSdkVersion} at '{installDir}'.");
            return true;
        }
        catch (Exception ex)
        {
            Log.LogErrorFromException(ex, showStackTrace: true);
            return false;
        }
    }

    private static FileStream AcquireFileLock(string lockPath)
    {
        var deadline = DateTime.UtcNow.AddMinutes(10);
        while (true)
        {
            try
            {
                return new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) when (DateTime.UtcNow < deadline)
            {
                Thread.Sleep(250);
            }
        }
    }
}
