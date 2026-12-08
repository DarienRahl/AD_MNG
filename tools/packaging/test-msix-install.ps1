#Requires -Version 7.2

<#
.SYNOPSIS
The install test of the Microsoft Store package (docs/dev/microsoft-store.md D8): a test-signed copy of exactly the
built package is installed on this computer, started the way Start starts it, smoke-tested with its package identity,
checked by the Windows App Certification Kit and removed again.

.DESCRIPTION
1. Reads the manifest from the package; fails when this computer's Windows build is newer than its MaxVersionTested (D4).
2. Creates a throwaway code-signing certificate whose subject is the manifest's Publisher (CurrentUser\My; its private
   key is never exported), trusts its public part (LocalMachine\TrustedPeople - needs an administrator, as on the CI
   runner) and signs a copy of the package; the package itself stays unsigned, as it is uploaded.
3. Add-AppxPackage; the package family name Windows gives must be the computed one (D3), and the installed files must
   be exactly the program files (Select-ProgramFiles, the same bytes) plus the package's own files.
4. The AppData matrix of probe P3 (D14, M3) is seeded: the unpackaged AdMng.exe of the program folder writes a settings
   file, a journal with its key and a message image into %APPDATA%\AdMng-smoke-<id> (--smoke-test --smoke-appdata seed),
   the state a computer has after using the zip edition.
5. The packaged smoke test, started through IApplicationActivationManager::ActivateApplication with --smoke-test
   --expect-packaged --smoke-report <ReportFolder>\msix-smoke.txt --smoke-appdata probe <seeded folder> (the report file
   is its only channel; the probes P1-P6 and P8 run in it), then through the alias AdMng.exe with redirected handles
   (msix-smoke-alias.txt). Both must exit with 0 and report a pass. Then, from outside the package, every file the probe
   wrote is looked for - in the real folder, among the package's own files (%LOCALAPPDATA%\Packages\<family>), in both or
   nowhere - and printed as one table with the outcome of Q8's rule (O1, O2, O3); informational until the owner decides
   Q8. The package's data folder is listed before the probe, after it and after the uninstall.
6. Remove-AppxPackage: the package, its alias and its data folder (%LOCALAPPDATA%\Packages\<family>) must be gone;
   what the probe wrote outside the package is listed again and then deleted. The certificate leaves both stores.
7. The Windows App Certification Kit on the signed copy (<ReportFolder>\wack-report.xml): a diagnostic that never fails
   the test (-SkipCertificationKit leaves it out).
Windows only; changes the computer (a package installed and removed, a certificate trusted and removed).

.EXAMPLE
tools/packaging/test-msix-install.ps1 -Package artifacts/msix/AdMng-0.17.0-win-x64.msix -ProgramFolder publish -AddFile LICENSE, NOTICE
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Package,
    # The program folder and the added files build-msix.ps1 packed: the installed files are compared with them.
    [Parameter(Mandatory)][string]$ProgramFolder,
    [string[]]$AddFile = @(),
    # Where the reports go (msix-smoke.txt, msix-smoke-alias.txt, msix-appdata.txt, wack-report.xml); default: the package's folder.
    [string]$ReportFolder,
    # Each smoke run; the smoke test stops itself after 120 s (its fail-safe), a run takes 45-55 s on the CI runner.
    [int]$SmokeTimeoutSeconds = 180,
    [switch]$SkipCertificationKit
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 3.0
Import-Module (Join-Path $PSScriptRoot 'AdMng.Packaging.psm1') -Force
$clock = [Diagnostics.Stopwatch]::StartNew()
$Package = (Resolve-Path -LiteralPath $Package).Path
if (-not $ReportFolder) { $ReportFolder = Split-Path -Parent $Package }
$ReportFolder = (New-Item -ItemType Directory -Path $ReportFolder -Force).FullName
$facts = [ordered]@{}

function Write-Annotation([string]$Kind, [string]$Message) {
    if ($env:GITHUB_ACTIONS -eq 'true') { "::$Kind::$Message" } else { "$($Kind.ToUpperInvariant()): $Message" }
}

# 1. The manifest and this computer's Windows build (D4).
$manifest = Read-PackageManifest -Package $Package
$ns = [Xml.XmlNamespaceManager]::new($manifest.NameTable)
$ns.AddNamespace('m', 'http://schemas.microsoft.com/appx/manifest/foundation/windows10')
$identityNode = $manifest.SelectSingleNode('/m:Package/m:Identity', $ns)
$name, $publisher, $version = $identityNode.GetAttribute('Name'), $identityNode.GetAttribute('Publisher'), $identityNode.GetAttribute('Version')
$applicationId = $manifest.SelectSingleNode('/m:Package/m:Applications/m:Application', $ns).GetAttribute('Id')
$maxTested = [version]$manifest.SelectSingleNode('/m:Package/m:Dependencies/m:TargetDeviceFamily', $ns).GetAttribute('MaxVersionTested')
$family = Get-PackageFamilyName $name $publisher
$windows = [Environment]::OSVersion.Version
$ubr = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion' -ErrorAction SilentlyContinue).UBR
$facts['Windows'] = "$((Get-CimInstance Win32_OperatingSystem).Caption) $($windows.Major).$($windows.Minor).$($windows.Build).$ubr"
$facts['Package'] = '{0} ({1:N1} MiB), {2} {3}, family {4}' -f (Split-Path -Leaf $Package), ((Get-Item -LiteralPath $Package).Length / 1MB), $name, $version, $family
if ($windows.Build -gt $maxTested.Build) {
    throw "This computer runs Windows build $($windows.Build), newer than MaxVersionTested $maxTested of packaging/msix/AppxManifest.xml: raise it to 10.0.$($windows.Build).0 once this test passes (D4)."
}

$work = Join-Path ([IO.Path]::GetTempPath()) ('admng-msix-test-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
$certificate = $null
$installed = $null
$failures = [Collections.Generic.List[string]]::new()
# What the probes of the packaged run write outside the package (D14-D16, M3): the seeded and the fresh folder, the temp
# file and folder of P4, the child's file and the parent's files of P6 - all named AdMng-smoke-<id>, listed after the uninstall and
# then deleted.
$probeId = [guid]::NewGuid().ToString('N')
$seeded = Join-Path $env:APPDATA "AdMng-smoke-$probeId"
$temp = [IO.Path]::GetTempPath().TrimEnd('\')
$probePaths = @($seeded, (Join-Path $env:APPDATA "AdMng-smoke-fresh-$probeId"), (Join-Path $temp "AdMng-smoke-visible-$probeId.txt"),
    (Join-Path $temp "AdMng-smoke-visible-$probeId"), (Join-Path $temp "AdMng-smoke-child-$probeId.txt"),
    (Join-Path $env:LOCALAPPDATA "AdMng-smoke-child-$probeId.txt"), (Join-Path $env:APPDATA "AdMng-smoke-child-$probeId.txt"))
$packageData = Join-Path $env:LOCALAPPDATA "Packages\$family"
try {
    # 2. A throwaway certificate whose subject is the manifest's Publisher, trusted on this computer; a signed copy.
    $certificate = New-SelfSignedCertificate -Type Custom -Subject $publisher -KeyUsage DigitalSignature `
        -FriendlyName 'Sternik AD package install test (throwaway)' -CertStoreLocation 'Cert:\CurrentUser\My' `
        -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}') -NotAfter (Get-Date).AddDays(1)
    $cer = Join-Path $work 'install-test.cer'
    Export-Certificate -Cert $certificate -FilePath $cer | Out-Null
    Import-Certificate -FilePath $cer -CertStoreLocation 'Cert:\LocalMachine\TrustedPeople' | Out-Null
    $signed = Join-Path $work (Split-Path -Leaf $Package)
    Copy-Item -LiteralPath $Package -Destination $signed
    $null = Invoke-Tool (Find-WindowsSdkTool signtool.exe) @('sign', '/fd', 'SHA256', '/sha1', $certificate.Thumbprint, $signed) -TimeoutSeconds 60

    # 3. Install; the family name and the files.
    $time = Measure-Command { Add-AppxPackage -Path $signed }
    $facts['Install'] = '{0:N1} s' -f $time.TotalSeconds
    $installed = Get-AppxPackage -Name $name | Where-Object Publisher -CEQ $publisher
    if (-not $installed) { throw "Add-AppxPackage ended, but Get-AppxPackage does not list $name." }
    "Installed $($installed.PackageFullName) in $($installed.InstallLocation) (signature kind $($installed.SignatureKind))"
    if ($installed.PackageFamilyName -cne $family) {
        $failures.Add("Windows gives the family name $($installed.PackageFamilyName), the identity computes $family (D3).")
    }
    $location = $installed.InstallLocation
    $program = @(Select-ProgramFiles -Folder $ProgramFolder -Add $AddFile)
    $own = @('AppxManifest.xml', 'resources.pri') + @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../packaging/msix/Assets') -File | ForEach-Object { "Assets\$($_.Name)" })
    $expected = @($program.Name) + $own
    $present = @(Get-ChildItem -LiteralPath $location -Recurse -File | ForEach-Object { $_.FullName.Substring($location.Length).TrimStart('\') })
    $compared = Compare-PackageFiles -Expected $expected -Present $present
    $machinery = $compared.Added
    foreach ($file in $compared.Missing) { $failures.Add("The installed package lacks $file.") }
    foreach ($file in $compared.Extra) { $failures.Add("The installed package holds $file, which is not packed on purpose.") }
    foreach ($file in $program) {
        $copy = Join-Path $location $file.Name
        if ((Test-Path -LiteralPath $copy) -and (Get-FileHash -LiteralPath $copy).Hash -ne (Get-FileHash -LiteralPath $file.FullName).Hash) {
            $failures.Add("The installed $($file.Name) is not the program's file (other bytes, D2).")
        }
    }
    "Files: $($program.Count) program files with the bytes of the program folder, $($own.Count) files of the package, and $($machinery -join ', ')"
    $facts['Files'] = '{0} program files ({1:N1} MiB), {2} of the package, {3} added by makeappx and signtool' -f $program.Count, (($program | Measure-Object Length -Sum).Sum / 1MB), $own.Count, $machinery.Count

    # 4. The seed of the AppData matrix (D14, P3): the unpackaged program writes, through its own classes, what the zip
    #    edition leaves on a computer - a settings file, a journal with its key and an old entry, a message image.
    $seedRun = Invoke-BoundedProcess -File (Join-Path $ProgramFolder 'AdMng.exe') -Arguments '--smoke-test', '--smoke-appdata', 'seed', $seeded `
        -WorkingDirectory $work -StandardOutput (Join-Path $work 'seed-out.txt') -StandardError (Join-Path $work 'seed-err.txt') -TimeoutSeconds 120
    "--- the seed of the AppData matrix (process $($seedRun.ProcessId), unpackaged; standard output, then standard error) ---"
    $seedRun.Output.TrimEnd()
    '---'
    $seed = @(Read-AppDataReport -Text $seedRun.Output | Where-Object Operation -CEQ 'seed')
    $probing = -not $seedRun.TimedOut -and $seedRun.ExitCode -eq 0 -and $seed.Count -gt 0
    if (-not $probing) { $failures.Add("The seed of the AppData matrix did not pass (exit code $($seedRun.ExitCode), $($seed.Count) files): the packaged run probes no AppData (P3).") }
    "The package's data folder $packageData before the packaged run:"
    Get-FolderListing -Folder $packageData | ForEach-Object { "  $_" }

    # 5a. The packaged smoke test as Start starts it: ActivateApplication with the arguments; the report file is its
    #     only channel (no standard handles). With the seed, it runs the probes P3, P4 and P6 too.
    $report = Join-Path $ReportFolder 'msix-smoke.txt'
    Remove-Item -LiteralPath $report -ErrorAction SilentlyContinue
    $arguments = "--smoke-test --expect-packaged --smoke-report `"$report`"" + $(if ($probing) { " --smoke-appdata probe `"$seeded`"" })
    "ActivateApplication $family!$applicationId $arguments"
    $run = Start-PackagedApplication -AppUserModelId "$family!$applicationId" -Arguments $arguments -TimeoutSeconds $SmokeTimeoutSeconds
    $text = if (Test-Path -LiteralPath $report) { Get-Content -Raw -LiteralPath $report } else { '' }
    "--- msix-smoke.txt (process $($run.ProcessId)) ---"
    $text.TrimEnd()
    '---'
    $facts['Smoke test, ActivateApplication'] = if ($run.TimedOut) { "stopped after $SmokeTimeoutSeconds s" } else { 'exit code {0}, {1:N0} s' -f $run.ExitCode, $run.Seconds }
    # Both runs must pass and run from this package: its identity line names the installed package's full name.
    $identityLine = "(?m)^smoke test: package $([regex]::Escape($installed.PackageFullName)),"
    if ($run.TimedOut -or $run.ExitCode -ne 0 -or $text -notmatch '(?m)^SMOKE TEST PASSED' -or $text -notmatch $identityLine) {
        $failures.Add("The packaged smoke test through ActivateApplication did not pass ($($facts['Smoke test, ActivateApplication']); report $report).")
    }
    foreach ($probe in 'P1', 'P2', 'P6', 'P8') {
        if ($text -match "(?m)^smoke test: $probe (.+)$") { $facts["Probe $probe"] = $Matches[1].Trim() }
    }

    # 5b. The AppData matrix (D14, P3) and the temp file (D15, P4), seen from outside the package: where each file the probe
    #     wrote is - the real path, the package's own folder, both or nowhere. Informational until the owner decides Q8.
    # An error here (the table is informational) is one failure; the alias run below still runs.
    if ($probing) {
        try {
            $probed = @(Read-AppDataReport -Text $text)
            if (-not $probed.Count) {
                $failures.Add('The packaged run reported no file of the AppData probe (P3, P4, P6).')
            }
            else {
                $matrix = @(Get-AppDataOutcome -File $probed -Seed $seed -PackageFolder $packageData)
                $verdict = Get-AppDataVerdict -Outcome $matrix
                $table = @(
                    'AppData matrix (probes P3, P4 and P6, seen from outside the package; informational until Q8 is decided):'
                    Format-AppDataMatrix -Outcome $matrix -Root ([ordered]@{
                            '<seeded>' = $seeded; '<fresh>' = $probePaths[1]; '<package data>' = $packageData; '%TEMP%' = $temp
                            '%LOCALAPPDATA%' = $env:LOCALAPPDATA; '%APPDATA%' = $env:APPDATA
                        })
                    "  Q8's rule: $($verdict.Verdict) - $($verdict.Text)"
                    foreach ($row in $matrix | Where-Object { $_.FinalPath -cne '-' -and $_.FinalPath -ine "\\?\$($_.Path)" }) {
                        "  final path of $($row.Operation) $($row.Path): $($row.FinalPath)"
                    }
                    "The package's data folder $packageData after the packaged run:"
                    Get-FolderListing -Folder $packageData | ForEach-Object { "  $_" }
                )
                ''
                $table
                # The table goes with the reports into the artifact (msix-appdata.txt).
                Set-Content -LiteralPath (Join-Path $ReportFolder 'msix-appdata.txt') -Value $table -Encoding utf8
                $facts['AppData matrix (P3)'] = "$($verdict.Verdict) - $($verdict.Text)"
                foreach ($operation in 'g', 'P4') {
                    $rows = @($matrix | Where-Object Operation -CEQ $operation)
                    if ($rows.Count) { $facts["Probe $operation (seen from outside)"] = ($rows | ForEach-Object { "$($_.Outcome) $(Split-Path -Leaf $_.Path)" }) -join ', ' }
                }
            }
        }
        catch {
            $failures.Add("The AppData matrix could not be made: $($_.Exception.Message) (line $($_.InvocationInfo.ScriptLineNumber)).")
        }
    }

    # 5c. Through the alias AdMng.exe with redirected handles, as an operator starts it from a console (D5).
    $alias = Join-Path $env:LOCALAPPDATA 'Microsoft\WindowsApps\AdMng.exe'
    $aliasReport = Join-Path $ReportFolder 'msix-smoke-alias.txt'
    if (-not (Test-Path -LiteralPath $alias)) {
        $failures.Add("The alias $alias is missing after the install (D5).")
    }
    else {
        "$alias --smoke-test --expect-packaged"
        $aliasRun = Invoke-BoundedProcess -File $alias -Arguments '--smoke-test', '--expect-packaged' -WorkingDirectory $work `
            -StandardOutput (Join-Path $work 'alias-out.txt') -StandardError (Join-Path $work 'alias-err.txt') -TimeoutSeconds $SmokeTimeoutSeconds
        [IO.File]::WriteAllText($aliasReport, $aliasRun.Output)
        "--- msix-smoke-alias.txt (process $($aliasRun.ProcessId); standard output, then standard error) ---"
        $aliasRun.Output.TrimEnd()
        '---'
        $facts['Smoke test, alias'] = if ($aliasRun.TimedOut) { "stopped after $SmokeTimeoutSeconds s" } else { 'exit code {0}, {1:N0} s' -f $aliasRun.ExitCode, $aliasRun.Seconds }
        if ($aliasRun.TimedOut -or $aliasRun.ExitCode -ne 0 -or $aliasRun.Output -notmatch '(?m)^SMOKE TEST PASSED' -or $aliasRun.Output -notmatch $identityLine) {
            $failures.Add("The packaged smoke test through the alias did not pass ($($facts['Smoke test, alias']); report $aliasReport).")
        }
    }
}
finally {
    # 6. Remove the package and check what is left; the certificate leaves both stores.
    if ($installed) {
        $time = Measure-Command { Remove-AppxPackage -Package $installed.PackageFullName }
        $facts['Uninstall'] = '{0:N1} s' -f $time.TotalSeconds
        if (Get-AppxPackage -Name $name | Where-Object Publisher -CEQ $publisher) { $failures.Add("$name is still installed after Remove-AppxPackage.") }
        if (Test-Path -LiteralPath (Join-Path $env:LOCALAPPDATA 'Microsoft\WindowsApps\AdMng.exe')) { $failures.Add('The alias AdMng.exe is left after Remove-AppxPackage.') }
        # D8 step 7: the package's data folder goes with it (gone at once in every CI run; a few seconds allowed).
        $data = Join-Path $env:LOCALAPPDATA "Packages\$family"
        for ($wait = 0; $wait -lt 10 -and (Test-Path -LiteralPath $data); $wait++) { Start-Sleep -Seconds 1 }
        if (Test-Path -LiteralPath $data) {
            $facts['Left after uninstall'] = "$data (the package's data folder)"
            $failures.Add("The package's data folder $data is left after Remove-AppxPackage (D8 step 7).")
            Get-FolderListing -Folder $data | ForEach-Object { "  $_" }
        }
        else { $facts['Left after uninstall'] = 'nothing of the package (its data folder is gone)' }
    }

    # What the probes wrote outside the package, after the uninstall (D14: the real folders stay); then deleted.
    $left = @(foreach ($path in $probePaths) {
            if (Test-Path -LiteralPath $path -PathType Container) { '{0} ({1} files)' -f $path, @(Get-ChildItem -LiteralPath $path -Recurse -File -Force).Count }
            elseif (Test-Path -LiteralPath $path) { $path }
        })
    if ($left.Count) {
        'What the probes wrote outside the package, after the uninstall:'
        $left | ForEach-Object { "  $_" }
        $facts['Probe files after uninstall'] = $left -join '; '
    }
    foreach ($path in $probePaths) { Remove-Item -LiteralPath $path -Recurse -Force -ErrorAction SilentlyContinue }

    # 7. The Windows App Certification Kit on the signed copy, while its certificate is still trusted: a diagnostic.
    $kit = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\App Certification Kit\appcert.exe'
    if ($SkipCertificationKit) {
        $facts['Certification kit'] = 'skipped'
    }
    elseif (-not (Test-Path -LiteralPath $kit)) {
        $facts['Certification kit'] = 'not on this computer'
    }
    elseif (Test-Path -LiteralPath (Join-Path $work (Split-Path -Leaf $Package))) {
        try {
            $xml = Join-Path $ReportFolder 'wack-report.xml'
            $kitClock = [Diagnostics.Stopwatch]::StartNew()
            $null = Invoke-Tool $kit @('reset') -TimeoutSeconds 120
            $null = Invoke-Tool $kit @('test', '-appxpackagepath', (Join-Path $work (Split-Path -Leaf $Package)), '-reportoutputpath', $xml) -TimeoutSeconds 300 -AllowFailure
            [xml]$wack = Get-Content -Raw -LiteralPath $xml
            "Windows App Certification Kit: $($wack.REPORT.OVERALL_RESULT)"
            foreach ($test in $wack.SelectNodes('//TEST')) {
                $result = $test.SelectSingleNode('RESULT').InnerText
                '  {0,-8} {1}' -f $result, $test.NAME
                $messages = @($test.SelectNodes('.//MESSAGE'))
                foreach ($message in $messages) { "           $($message.TEXT)" }
                # One annotation per test that did not pass; its messages are in this log and in wack-report.xml.
                if ($result -ne 'PASS') {
                    Write-Annotation 'warning' ('Windows App Certification Kit, {0}: {1} with {2} message(s), listed in the log of this step and in wack-report.xml' -f $test.NAME, $result, $messages.Count)
                }
            }
            $facts['Certification kit'] = '{0} ({1}), {2:N0} s - wack-report.xml' -f $wack.REPORT.OVERALL_RESULT,
                ((@($wack.SelectNodes('//TEST')) | Group-Object { $_.SelectSingleNode('RESULT').InnerText } | ForEach-Object { "$($_.Count) $($_.Name)" }) -join ', '), $kitClock.Elapsed.TotalSeconds
        }
        catch {
            $facts['Certification kit'] = "did not finish: $($_.Exception.Message)"
            Write-Annotation 'warning' "Windows App Certification Kit: $($_.Exception.Message)"
        }
    }

    if ($certificate) {
        Get-ChildItem 'Cert:\LocalMachine\TrustedPeople' | Where-Object Thumbprint -EQ $certificate.Thumbprint | Remove-Item
        Remove-Item "Cert:\CurrentUser\My\$($certificate.Thumbprint)" -DeleteKey
    }
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
    $facts['Time'] = '{0:N0} s' -f $clock.Elapsed.TotalSeconds
    ''
    'Install test of the Store package:'
    foreach ($fact in $facts.GetEnumerator()) { '  {0,-32} {1}' -f $fact.Key, $fact.Value }
    if ($env:GITHUB_STEP_SUMMARY) {
        @('### Microsoft Store package: install test', '', '| | |', '|---|---|') + @($facts.GetEnumerator() | ForEach-Object { "| $($_.Key) | $($_.Value) |" }) |
            Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY
    }
}

foreach ($failure in $failures) { Write-Annotation 'error' $failure }
if ($failures.Count) { throw "The install test of the Store package failed ($($failures.Count) problem(s))." }
'The install test of the Store package passed.'
