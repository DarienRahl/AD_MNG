# M2 spike, temporary (docs/dev/microsoft-store.md D1, D8): the scripts of the Store package on the Windows runner with a
# stand-in program, minutes after a push instead of after the Windows job - a tiny .NET Framework exe named AdMng.exe
# that answers --smoke-test like the program (the package identity on standard error and in the --smoke-report file,
# SMOKE TEST PASSED, exit code 0; 1 with --expect-packaged and no identity). build-msix.ps1 packs it with LICENSE and
# NOTICE, test-msix-install.ps1 installs, starts, checks and removes it. The first round of this job listed the tools of
# the image (CI run 47983326517, M2's As built).
param([string]$Work = (Join-Path $env:RUNNER_TEMP 'msix-spike'))

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$program = New-Item -ItemType Directory -Force -Path (Join-Path $Work 'program')
$probeSource = @'
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

public static class Probe
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetCurrentPackageFullName(ref uint length, StringBuilder name);

    public static int Main(string[] args)
    {
        string report = null;
        bool expectPackaged = false;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--smoke-report" && i + 1 < args.Length) { report = args[++i]; }
            else if (args[i] == "--expect-packaged") { expectPackaged = true; }
        }
        uint length = 1024;
        var name = new StringBuilder(1024);
        bool packaged = GetCurrentPackageFullName(ref length, name) == 0;
        string error = (packaged ? "smoke test: package " + name + ", program folder " + AppDomain.CurrentDomain.BaseDirectory
            : "smoke test: no package identity") + Environment.NewLine
            + "smoke test: current directory " + Environment.CurrentDirectory + ", arguments [" + string.Join("] [", args) + "]" + Environment.NewLine;
        int exit = expectPackaged && !packaged ? 1 : 0;
        string output = exit == 0 ? "SMOKE TEST PASSED" + Environment.NewLine : "SMOKE TEST FAILED (1 problems):" + Environment.NewLine;
        Console.Error.Write(error);
        Console.Out.Write(output);
        if (report != null) { File.WriteAllText(report, error + output); }
        Thread.Sleep(3000);
        return exit;
    }
}
'@
$source = Join-Path $Work 'probe.cs'
Set-Content -LiteralPath $source -Value $probeSource -Encoding utf8
& powershell.exe -NoProfile -NonInteractive -Command "Add-Type -Path '$source' -OutputAssembly '$(Join-Path $program 'AdMng.exe')' -OutputType WindowsApplication"
if ($LASTEXITCODE -ne 0) { throw "The stand-in program was not built (exit code $LASTEXITCODE)." }
Set-Content -LiteralPath (Join-Path $program 'AdMng.pdb') -Value 'symbols are not packed'

& (Join-Path $root 'tools/packaging/AdMng.Packaging.Tests.ps1')
if ($LASTEXITCODE -ne 0) { throw 'The packaging module tests failed.' }
$out = Join-Path $Work 'out'
& (Join-Path $root 'tools/packaging/build-msix.ps1') -ProgramFolder $program -AddFile (Join-Path $root 'LICENSE'), (Join-Path $root 'NOTICE') -OutputFolder $out
& (Join-Path $root 'tools/packaging/test-msix-install.ps1') -Package (Get-Item (Join-Path $out '*.msix')).FullName -ProgramFolder $program `
    -AddFile (Join-Path $root 'LICENSE'), (Join-Path $root 'NOTICE') -SmokeTimeoutSeconds 60
