# M2 spike, temporary (docs/dev/microsoft-store.md D1, D8): what the Windows runner offers for the Store package -
# the Windows Kits tools and their usage texts, the App Certification Kit, sideloading, and a stand-in program (a tiny
# .NET Framework exe named AdMng.exe) packed with the real manifest template and pictures, signed with a throwaway
# certificate, installed, started through IApplicationActivationManager::ActivateApplication and through its alias,
# checked by the certification kit and removed. Every section reports and goes on; the script never fails the job.
param([string]$Work = (Join-Path $env:RUNNER_TEMP 'msix-spike'))

$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '../..')
New-Item -ItemType Directory -Force $Work | Out-Null
$clock = [Diagnostics.Stopwatch]::StartNew()

function Section([string]$Title, [scriptblock]$Body) {
    ''
    "===== $Title (at {0:N0} s)" -f $clock.Elapsed.TotalSeconds
    try { & $Body } catch { "SECTION FAILED: $($_.Exception.GetType().FullName): $($_.Exception.Message)"; $_.ScriptStackTrace }
}

function Invoke-Tool([string]$File, [string[]]$Arguments, [int]$Seconds = 120) {
    $info = [Diagnostics.ProcessStartInfo]::new($File)
    foreach ($argument in $Arguments) { $info.ArgumentList.Add($argument) }
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $info.UseShellExecute = $false
    $started = [Diagnostics.Stopwatch]::StartNew()
    $process = [Diagnostics.Process]::Start($info)
    $out = $process.StandardOutput.ReadToEndAsync()
    $err = $process.StandardError.ReadToEndAsync()
    if (-not $process.WaitForExit($Seconds * 1000)) {
        $process.Kill($true)
        "TIMED OUT after $Seconds s"
    }
    $process.WaitForExit()
    "> $([IO.Path]::GetFileName($File)) $($Arguments -join ' ')"
    $out.Result
    if ($err.Result) { "[stderr] $($err.Result)" }
    "[exit code $($process.ExitCode), {0:N1} s]" -f $started.Elapsed.TotalSeconds
}

$kits = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10'
$bin = Get-ChildItem (Join-Path $kits 'bin') -Directory -Filter '10.*' -ErrorAction SilentlyContinue |
    Where-Object { Test-Path (Join-Path $_.FullName 'x64\makeappx.exe') } |
    Sort-Object { [version]$_.Name } | Select-Object -Last 1
$makeappx = if ($bin) { Join-Path $bin.FullName 'x64\makeappx.exe' }
$makepri = if ($bin) { Join-Path $bin.FullName 'x64\makepri.exe' }
$signtool = if ($bin) { Join-Path $bin.FullName 'x64\signtool.exe' }
$appcert = Join-Path $kits 'App Certification Kit\appcert.exe'

Section 'Runner' {
    "Image $env:ImageOS $env:ImageVersion"
    $os = Get-CimInstance Win32_OperatingSystem
    "$($os.Caption) $($os.Version) build $($os.BuildNumber), SKU $($os.OperatingSystemSKU)"
    "UBR $((Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion').UBR)"
    "User $([Security.Principal.WindowsIdentity]::GetCurrent().Name), elevated: $(([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator))"
    "Session $((Get-Process -Id $PID).SessionId); explorer: $(@(Get-Process explorer -ErrorAction SilentlyContinue | ForEach-Object { "$($_.Id)/session $($_.SessionId)" }) -join ', ')"
    "UAC EnableLUA: $((Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System' -ErrorAction SilentlyContinue).EnableLUA)"
    Get-Service AppXSvc, ClipSVC, StateRepository, AppReadiness -ErrorAction SilentlyContinue | ForEach-Object { "service $($_.Name): $($_.Status), $($_.StartType)" }
    "PowerShell $($PSVersionTable.PSVersion), apartment $([Threading.Thread]::CurrentThread.GetApartmentState())"
}

Section 'Windows Kits' {
    Get-ChildItem (Join-Path $kits 'bin') -ErrorAction SilentlyContinue | ForEach-Object { "bin\$($_.Name)" }
    foreach ($folder in Get-ChildItem (Join-Path $kits 'bin') -Directory -Filter '10.*' -ErrorAction SilentlyContinue) {
        foreach ($arch in 'x64', 'x86', 'arm64') {
            foreach ($tool in 'makeappx.exe', 'makepri.exe', 'signtool.exe') {
                $file = Join-Path $folder.FullName "$arch\$tool"
                if (Test-Path $file) { '{0}\{1}\{2}: {3}' -f $folder.Name, $arch, $tool, (Get-Item $file).VersionInfo.FileVersion }
                else { '{0}\{1}\{2}: missing' -f $folder.Name, $arch, $tool }
            }
        }
    }
    "Chosen folder: $($bin.FullName)"
    foreach ($name in 'makeappx.exe', 'makepri.exe', 'signtool.exe', 'appcert.exe') {
        $command = Get-Command $name -ErrorAction SilentlyContinue
        "on PATH: $name -> $(if ($command) { $command.Source } else { 'no' })"
    }
    "App Certification Kit folder: $(Test-Path (Join-Path $kits 'App Certification Kit'))"
    Get-ChildItem (Join-Path $kits 'App Certification Kit') -ErrorAction SilentlyContinue |
        Select-Object -First 60 | ForEach-Object { '  {0,12:N0}  {1}  {2}' -f $_.Length, $_.Name, $_.VersionInfo.FileVersion }
    Get-ChildItem (Join-Path $kits 'Extension SDKs\WindowsDesktop') -ErrorAction SilentlyContinue | ForEach-Object { "Extension SDK WindowsDesktop $($_.Name)" }
}

Section 'Usage texts' {
    if ($makeappx) {
        Invoke-Tool $makeappx @('/?')
        Invoke-Tool $makeappx @('pack', '/?')
    }
    if ($makepri) {
        Invoke-Tool $makepri @('createconfig', '/?')
        Invoke-Tool $makepri @('new', '/?')
    }
    if ($signtool) { Invoke-Tool $signtool @('sign', '/?') }
    if (Test-Path $appcert) { Invoke-Tool $appcert @('/?') -Seconds 60 }
}

Section 'Sideloading and packages' {
    foreach ($key in 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock', 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Appx') {
        "$key"
        $item = Get-ItemProperty $key -ErrorAction SilentlyContinue
        if ($item) { $item.PSObject.Properties | Where-Object Name -NotLike 'PS*' | ForEach-Object { "  $($_.Name) = $($_.Value)" } } else { '  (none)' }
    }
    "Packages of this user: $(@(Get-AppxPackage).Count)"
    Get-AppxPackage | Select-Object -First 25 | ForEach-Object { "  $($_.PackageFamilyName) $($_.Version) $($_.SignatureKind)" }
    "Get-StartApps: $([bool](Get-Command Get-StartApps -ErrorAction SilentlyContinue))"
    if (Get-Command Get-StartApps -ErrorAction SilentlyContinue) {
        Get-StartApps | Where-Object AppID -Like '*!*' | Select-Object -First 15 | ForEach-Object { "  $($_.AppID)  $($_.Name)" }
    }
    "Invoke-CommandInDesktopPackage: $([bool](Get-Command Invoke-CommandInDesktopPackage -ErrorAction SilentlyContinue))"
}

# The stand-in program: reports what a packaged process sees, exits with 7 (3 with --expect-packaged and no identity).
$probeSource = @'
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

public static class Probe
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetCurrentPackageFamilyName(ref uint length, StringBuilder name);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetCurrentPackageFullName(ref uint length, StringBuilder name);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetCurrentPackagePath(ref uint length, StringBuilder path);

    public static int Main(string[] args)
    {
        var lines = new StringBuilder();
        lines.AppendLine("args (" + args.Length + "): [" + string.Join("] [", args) + "]");
        lines.AppendLine("command line: " + Environment.CommandLine);
        lines.AppendLine("current directory: " + Environment.CurrentDirectory);
        lines.AppendLine("base directory: " + AppDomain.CurrentDomain.BaseDirectory);
        lines.AppendLine("temp: " + Path.GetTempPath());
        uint length = 1024;
        var text = new StringBuilder(1024);
        int code = GetCurrentPackageFamilyName(ref length, text);
        bool packaged = code == 0;
        lines.AppendLine("package family name: " + (packaged ? text.ToString() : "none (error " + code + ")"));
        length = 1024; text = new StringBuilder(1024); code = GetCurrentPackageFullName(ref length, text);
        lines.AppendLine("package full name: " + (code == 0 ? text.ToString() : "none (error " + code + ")"));
        length = 1024; text = new StringBuilder(1024); code = GetCurrentPackagePath(ref length, text);
        lines.AppendLine("package path: " + (code == 0 ? text.ToString() : "none (error " + code + ")"));
        if (packaged)
        {
            try
            {
                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "probe-write.txt"), "x");
                lines.AppendLine("a file in the program folder: written");
            }
            catch (Exception e)
            {
                lines.AppendLine("a file in the program folder: " + e.GetType().Name);
            }
        }
        string report = null;
        bool expectPackaged = false;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--smoke-report" && i + 1 < args.Length) { report = args[++i]; }
            else if (args[i] == "--expect-packaged") { expectPackaged = true; }
        }
        int exit = expectPackaged && !packaged ? 3 : 7;
        lines.AppendLine("exit code: " + exit);
        Console.Out.Write(lines.ToString());
        Console.Error.WriteLine("probe: a line on standard error");
        if (report != null) { File.WriteAllText(report, lines.ToString()); }
        Thread.Sleep(5000);
        return exit;
    }
}
'@

$activationSource = @'
using System;
using System.Runtime.InteropServices;

namespace MsixSpike
{
    [ComImport, Guid("2e941141-7f97-4756-ba1d-9decde894a3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IApplicationActivationManager
    {
        [PreserveSig]
        int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string appUserModelId,
            [MarshalAs(UnmanagedType.LPWStr)] string arguments, int options, out uint processId);
    }

    [ComImport, Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C")]
    internal class ApplicationActivationManager { }

    public static class Activation
    {
        [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, uint id);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetExitCodeProcess(IntPtr handle, out uint code);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);

        public static string Run(string appUserModelId, string arguments, int seconds)
        {
            var manager = (IApplicationActivationManager)new ApplicationActivationManager();
            int result = manager.ActivateApplication(appUserModelId, arguments, 2 /* AO_NOERRORUI */, out uint id);
            if (result < 0) { return $"ActivateApplication failed: 0x{result:X8}"; }
            IntPtr handle = OpenProcess(0x00100000 /* SYNCHRONIZE */ | 0x1000 /* QUERY_LIMITED_INFORMATION */, false, id);
            if (handle == IntPtr.Zero) { return $"process {id}; OpenProcess failed: {Marshal.GetLastWin32Error()}"; }
            try
            {
                uint wait = WaitForSingleObject(handle, (uint)seconds * 1000);
                if (wait != 0) { return $"process {id}; still running after {seconds} s (wait result {wait})"; }
                GetExitCodeProcess(handle, out uint code);
                return $"process {id}; exit code {code}";
            }
            finally { CloseHandle(handle); }
        }
    }
}
'@

$identity = @{ Name = 'AdMng.CiTest'; Publisher = 'CN=AdMng CI Test'; Display = 'Sternik AD (CI test)'; PublisherDisplay = 'Sternik AD CI' }
$version = ([xml](Get-Content (Join-Path $root 'Directory.Build.props'))).Project.PropertyGroup.VersionPrefix + '.0'
$stage = Join-Path $Work 'stage'
$priRoot = Join-Path $Work 'pri'
$package = Join-Path $Work 'spike.msix'
$signed = Join-Path $Work 'spike-signed.msix'
$installed = $null
$certificate = $null

Section 'Stand-in program' {
    New-Item -ItemType Directory -Force $stage, $priRoot | Out-Null
    $source = Join-Path $Work 'probe.cs'
    Set-Content -LiteralPath $source -Value $probeSource -Encoding utf8
    $exe = Join-Path $stage 'AdMng.exe'
    & powershell.exe -NoProfile -NonInteractive -Command "Add-Type -Path '$source' -OutputAssembly '$exe' -OutputType WindowsApplication"
    "powershell.exe exit code $LASTEXITCODE; AdMng.exe $((Get-Item $exe).Length) bytes"
    Copy-Item (Join-Path $root 'LICENSE'), (Join-Path $root 'NOTICE') $stage
}

Section 'Manifest and resources.pri' {
    $manifest = (Get-Content -Raw (Join-Path $root 'packaging/msix/AppxManifest.xml')).
        Replace('@IDENTITY_NAME@', $identity.Name).Replace('@PUBLISHER@', $identity.Publisher).
        Replace('@PUBLISHER_DISPLAY_NAME@', $identity.PublisherDisplay).Replace('@DISPLAY_NAME@', $identity.Display).
        Replace('@VERSION@', $version)
    foreach ($folder in $stage, $priRoot) {
        Set-Content -LiteralPath (Join-Path $folder 'AppxManifest.xml') -Value $manifest -Encoding utf8 -NoNewline
        Copy-Item -Recurse (Join-Path $root 'packaging/msix/Assets') $folder
    }
    Invoke-Tool $makepri @('createconfig', '/cf', (Join-Path $priRoot 'priconfig.xml'), '/dq', 'lang-en-US', '/pv', '10.0.0', '/o')
    Get-Content (Join-Path $priRoot 'priconfig.xml')
    Invoke-Tool $makepri @('new', '/pr', $priRoot, '/cf', (Join-Path $priRoot 'priconfig.xml'), '/mn', (Join-Path $priRoot 'AppxManifest.xml'),
        '/of', (Join-Path $Work 'resources.pri'), '/o')
    Invoke-Tool $makepri @('dump', '/if', (Join-Path $Work 'resources.pri'), '/of', (Join-Path $Work 'resources-dump.xml'), '/o')
    Get-Content (Join-Path $Work 'resources-dump.xml') -ErrorAction SilentlyContinue | Select-Object -First 80
}

Section 'Pack' {
    "Without resources.pri:"
    Invoke-Tool $makeappx @('pack', '/d', $stage, '/p', (Join-Path $Work 'spike-no-pri.msix'), '/o')
    Copy-Item (Join-Path $Work 'resources.pri') $stage
    "With resources.pri:"
    Invoke-Tool $makeappx @('pack', '/d', $stage, '/p', $package, '/o')
    "Package {0:N0} bytes" -f (Get-Item $package).Length
}

Section 'Sign' {
    $script:certificate = New-SelfSignedCertificate -Type Custom -Subject $identity.Publisher -KeyUsage DigitalSignature `
        -FriendlyName 'Sternik AD CI test package signing (throwaway)' -CertStoreLocation 'Cert:\CurrentUser\My' `
        -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}')
    "Certificate $($certificate.Thumbprint) $($certificate.Subject)"
    $cer = Join-Path $Work 'ci-test.cer'
    Export-Certificate -Cert $certificate -FilePath $cer | Out-Null
    Import-Certificate -FilePath $cer -CertStoreLocation 'Cert:\LocalMachine\TrustedPeople' | Out-Null
    Copy-Item $package $signed
    Invoke-Tool $signtool @('sign', '/fd', 'SHA256', '/sha1', $certificate.Thumbprint, $signed)
    Invoke-Tool $signtool @('verify', '/pa', '/v', $signed)
}

Section 'Install' {
    $time = Measure-Command { Add-AppxPackage -Path $signed }
    "Add-AppxPackage {0:N1} s" -f $time.TotalSeconds
    $script:installed = Get-AppxPackage -Name $identity.Name
    $installed | Format-List Name, PackageFullName, PackageFamilyName, InstallLocation, SignatureKind, Status, IsDevelopmentMode | Out-String
    Get-ChildItem $installed.InstallLocation -Recurse -File | ForEach-Object { '  {0,10:N0}  {1}' -f $_.Length, $_.FullName.Substring($installed.InstallLocation.Length) }
    $alias = Join-Path $env:LOCALAPPDATA 'Microsoft\WindowsApps\AdMng.exe'
    "Alias $alias exists: $(Test-Path $alias)"
    if (Get-Command Get-StartApps -ErrorAction SilentlyContinue) {
        Get-StartApps | Where-Object AppID -Like "$($installed.PackageFamilyName)*" | ForEach-Object { "Start: $($_.AppID) $($_.Name)" }
    }
}

Section 'ActivateApplication' {
    Add-Type -TypeDefinition $activationSource
    $report = Join-Path $Work 'activate-report.txt'
    $arguments = "--smoke-test --expect-packaged --smoke-report `"$report`" `"two words`""
    "Arguments: $arguments"
    [MsixSpike.Activation]::Run("$($installed.PackageFamilyName)!AdMng", $arguments, 60)
    "Report:"
    Get-Content $report -ErrorAction SilentlyContinue
}

Section 'Alias with redirected handles' {
    $alias = Join-Path $env:LOCALAPPDATA 'Microsoft\WindowsApps\AdMng.exe'
    $report = Join-Path $Work 'alias-report.txt'
    $process = Start-Process -FilePath $alias -ArgumentList '--smoke-test', '--expect-packaged', '--smoke-report', "`"$report`"" -PassThru -Wait `
        -RedirectStandardOutput (Join-Path $Work 'alias-out.txt') -RedirectStandardError (Join-Path $Work 'alias-err.txt') -WorkingDirectory $Work
    "Exit code: $($process.ExitCode)"
    'stdout:'; Get-Content (Join-Path $Work 'alias-out.txt') -ErrorAction SilentlyContinue
    'stderr:'; Get-Content (Join-Path $Work 'alias-err.txt') -ErrorAction SilentlyContinue
    'report:'; Get-Content $report -ErrorAction SilentlyContinue
}

Section 'The installed exe started directly' {
    $process = Start-Process -FilePath (Join-Path $installed.InstallLocation 'AdMng.exe') -ArgumentList '--expect-packaged' -PassThru -Wait `
        -RedirectStandardOutput (Join-Path $Work 'direct-out.txt') -RedirectStandardError (Join-Path $Work 'direct-err.txt')
    "Exit code: $($process.ExitCode)"
    Get-Content (Join-Path $Work 'direct-out.txt') -ErrorAction SilentlyContinue
}

Section 'Uninstall' {
    $time = Measure-Command { Remove-AppxPackage -Package $installed.PackageFullName }
    "Remove-AppxPackage {0:N1} s; still installed: $([bool](Get-AppxPackage -Name $identity.Name))" -f $time.TotalSeconds
    "Alias left: $(Test-Path (Join-Path $env:LOCALAPPDATA 'Microsoft\WindowsApps\AdMng.exe'))"
    "Package data folder left: $(Test-Path (Join-Path $env:LOCALAPPDATA "Packages\$($installed.PackageFamilyName)"))"
}

Section 'App Certification Kit' {
    if (-not (Test-Path $appcert)) { 'appcert.exe is not on the image'; return }
    Invoke-Tool $appcert @('reset') -Seconds 120
    $xml = Join-Path $Work 'wack-report.xml'
    Invoke-Tool $appcert @('test', '-appxpackagepath', $signed, '-reportoutputpath', $xml) -Seconds 900
    if (Test-Path $xml) {
        [xml]$wack = Get-Content $xml
        "Overall: $($wack.REPORT.OVERALL_RESULT)"
        foreach ($test in $wack.SelectNodes('//TEST')) {
            '  {0,-8} {1}' -f $test.RESULT.'#cdata-section', $test.NAME
            foreach ($message in $test.SelectNodes('.//MESSAGE')) { "           $($message.TEXT)" }
        }
    }
}

Section 'Clean-up' {
    if ($certificate) {
        Get-ChildItem 'Cert:\LocalMachine\TrustedPeople' | Where-Object Thumbprint -EQ $certificate.Thumbprint | Remove-Item
        Remove-Item "Cert:\CurrentUser\My\$($certificate.Thumbprint)" -DeleteKey
        "certificate removed from both stores"
    }
}
"Spike done after {0:N0} s" -f $clock.Elapsed.TotalSeconds
exit 0
