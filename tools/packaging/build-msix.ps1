#Requires -Version 7.2

<#
.SYNOPSIS
Builds the Microsoft Store package of Sternik AD, AdMng-<version>-win-x64.msix (docs/dev/microsoft-store.md D1-D3, D6).

.DESCRIPTION
Packs exactly the zip's program - the files Select-ProgramFiles takes from the program folder, with the files to add
(LICENSE and NOTICE) - with the filled manifest packaging/msix/AppxManifest.xml, the pictures of packaging/msix/Assets
and their resources.pri. Windows only: makepri and makeappx of the newest Windows SDK on the computer.

The identity comes from packaging/msix/identity.json, or is the CI test identity while that file is all null (D3); the
version is VersionPrefix of Directory.Build.props unless -Version is given, X.Y.Z -> X.Y.Z.0. A version with a suffix
gets no package. The package is not signed: the Store signs it (D11); test-msix-install.ps1 signs a copy to install it.

-ValidationCandidate n builds the package the owner uploads to a draft submission before the first release (D30,
section 9 step 5 of docs/dev/microsoft-store.md): with the Store identity and the version 1.0.(65536 - n) - 1.0.65535
for the first -, which no release ever has (a deleted draft may keep the package's full name, and Partner Center
refuses the same full name with other content). A second candidate with other content takes the next number (up to 10).

.EXAMPLE
tools/packaging/build-msix.ps1 -ProgramFolder publish -AddFile LICENSE, NOTICE

Writes artifacts/msix/AdMng-<version>-win-x64.msix (the default OutputFolder, which git ignores).

.EXAMPLE
tools/packaging/build-msix.ps1 -ProgramFolder publish -AddFile LICENSE, NOTICE -ValidationCandidate 1 -OutputFolder artifacts/msix-validation

With the Store identity in packaging/msix/identity.json: artifacts/msix-validation/AdMng-1.0.65535-validation-win-x64.msix
(a folder of its own, so that the newest package of artifacts/msix stays the one to install-test).
#>
[CmdletBinding()]
param(
    # The program: the publish folder of the single-file publish (CI) or the unpacked release zip.
    [Parameter(Mandatory)][string]$ProgramFolder,
    # Files beside the program files: LICENSE and NOTICE for a publish folder; none for an unpacked zip (it has them).
    [string[]]$AddFile = @(),
    # X.Y.Z; default VersionPrefix.
    [string]$Version,
    # D30: the validation candidate's number, 1 to 10 - its version is 1.0.(65536 - n), never a release's.
    [ValidateRange(1, 10)][int]$ValidationCandidate,
    [string]$OutputFolder = 'artifacts/msix'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 3.0
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
Import-Module (Join-Path $PSScriptRoot 'AdMng.Packaging.psm1') -Force
$clock = [Diagnostics.Stopwatch]::StartNew()

# The version, the identity and the file name (D3, D30): VersionPrefix, -Version or the validation candidate's own.
$resolve = @{ RepositoryRoot = $root }
if ($Version) { $resolve.Version = $Version }
if ($PSBoundParameters.ContainsKey('ValidationCandidate')) { $resolve.ValidationCandidate = $ValidationCandidate }
$build = Resolve-PackageBuild @resolve
$identity = $build.Identity
"Package $($identity.IdentityName) $($build.Package) of $($identity.Publisher) ('$($identity.DisplayName)' by '$($identity.PublisherDisplayName)'), family $($identity.PackageFamilyName)$(if ($identity.IsCiTest) { ' - the CI test identity: packaging/msix/identity.json is not set yet' })"
if ($build.ValidationCandidate) {
    "Validation candidate $($build.ValidationCandidate) (D30): upload it to a draft submission, read what Partner Center reports, do not submit; its version $($build.Version) is never a release's."
}
if (-not $build.Store) {
    $message = "Version $($build.Package): the Store takes no package whose first part is 0 (app package requirements, Package version numbering) - this package installs by sideloading only."
    if ($identity.IsCiTest) { $message } elseif ($env:GITHUB_ACTIONS -eq 'true') { "::warning::$message" } else { Write-Warning $message }
}

$makepri = Find-WindowsSdkTool makepri.exe
$makeappx = Find-WindowsSdkTool makeappx.exe
foreach ($tool in $makepri, $makeappx) { "Tool $tool $((Get-Item -LiteralPath $tool).VersionInfo.FileVersion)" }

$program = @(Select-ProgramFiles -Folder $ProgramFolder -Add $AddFile)
$reserved = @($program | Where-Object { $_.Name -in 'AppxManifest.xml', 'resources.pri', 'Assets' -or $_.Name -like 'Appx*' -or $_.Name -like 'resources.*.pri' })
if ($reserved) { throw "The program files hold $($reserved[0].Name), a name of the package itself." }
$assets = @(Get-ChildItem -LiteralPath (Join-Path $root 'packaging/msix/Assets') -File | Sort-Object Name)

$work = Join-Path ([IO.Path]::GetTempPath()) ('admng-msix-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
try {
    # The manifest: the template with its five placeholders filled.
    $template = Get-Content -Raw -LiteralPath (Join-Path $root 'packaging/msix/AppxManifest.xml')
    $manifest = Expand-ManifestTemplate -Template $template -Values @{
        IdentityName = $identity.IdentityName; Publisher = $identity.Publisher; PublisherDisplayName = $identity.PublisherDisplayName
        DisplayName = $identity.DisplayName; Version = $build.Package
    }
    $manifestFile = Join-Path $work 'AppxManifest.xml'
    [IO.File]::WriteAllText($manifestFile, $manifest, [Text.UTF8Encoding]::new($false))

    # resources.pri (D6): makeappx refuses the manifest without it, because the manifest names Assets\Name.png and only
    # the qualified files (Name.scale-100.png, Name.targetsize-16_altform-unplated.png ...) exist. makepri indexes a
    # folder that holds Assets\ alone - never the program files -, and the configuration's <packaging> element is
    # removed: it would split the scales into resources.scale-*.pri files for resource packages, which a single .msix
    # does not have.
    $priRoot = New-Item -ItemType Directory -Path (Join-Path $work 'pri/Assets') -Force
    $assets | Copy-Item -Destination $priRoot
    $priConfig = Join-Path $work 'priconfig.xml'
    # Each tool has its bound (makepri took at most 0.1 s and makeappx 6-10 s in CI): a hanging one ends this step, not the
    # job. makepri writes UTF-16 (-ToolEncoding on every call; AdMng.Packaging.Tests.ps1 holds it).
    $wide = [Text.Encoding]::Unicode
    $null = Invoke-Tool $makepri @('createconfig', '/cf', $priConfig, '/dq', 'lang-en-US', '/pv', '10.0.0', '/o') -TimeoutSeconds 30 -ToolEncoding $wide
    $config = [xml](Get-Content -Raw -LiteralPath $priConfig)
    foreach ($packaging in @($config.SelectNodes('/resources/packaging'))) { [void]$packaging.ParentNode.RemoveChild($packaging) }
    $config.Save($priConfig)
    $pri = Join-Path $work 'resources.pri'
    $null = Invoke-Tool $makepri @('new', '/pr', (Join-Path $work 'pri'), '/cf', $priConfig, '/mn', $manifestFile, '/of', $pri, '/o') -TimeoutSeconds 30 -ToolEncoding $wide
    $split = @(Get-ChildItem -LiteralPath $work -Filter 'resources*.pri' | Where-Object Name -NE 'resources.pri')
    if ($split) { throw "makepri split the resources into $($split.Name -join ', ')." }
    $dump = Join-Path $work 'resources-dump.xml'
    $null = Invoke-Tool $makepri @('dump', '/if', $pri, '/of', $dump, '/o') -TimeoutSeconds 30 -ToolEncoding $wide
    $indexed = @(([xml](Get-Content -Raw -LiteralPath $dump)).SelectNodes('//Candidate/Value') | ForEach-Object { $_.InnerText })
    $notIndexed = @($assets | Where-Object { "Assets\$($_.Name)" -notin $indexed })
    if ($notIndexed) { throw "resources.pri has no candidate for $($notIndexed.Name -join ', ')." }
    "resources.pri: $($indexed.Count) candidates, every picture of Assets among them"

    # The package, packed from a mapping file: the program files where they lie, then the package's own files.
    $files = @($program | ForEach-Object { [pscustomobject]@{ Source = $_.FullName; Target = $_.Name } })
    $files += [pscustomobject]@{ Source = $manifestFile; Target = 'AppxManifest.xml' }
    $files += [pscustomobject]@{ Source = $pri; Target = 'resources.pri' }
    $files += @($assets | ForEach-Object { [pscustomobject]@{ Source = $_.FullName; Target = "Assets\$($_.Name)" } })
    $mapping = Join-Path $work 'mapping.txt'
    [IO.File]::WriteAllText($mapping, (New-MakeAppxMapping -Files $files), [Text.UTF8Encoding]::new($false))
    New-Item -ItemType Directory -Path $OutputFolder -Force | Out-Null
    $package = Join-Path (Resolve-Path -LiteralPath $OutputFolder).Path $build.FileName
    $null = Invoke-Tool $makeappx @('pack', '/f', $mapping, '/p', $package, '/o') -TimeoutSeconds 120

    $programSize = ($program | Measure-Object Length -Sum).Sum
    'Built {0} - {1:N1} MiB from {2} program files ({3:N1} MiB), the manifest, resources.pri and {4} pictures, in {5:N0} s' -f `
        $package, ((Get-Item -LiteralPath $package).Length / 1MB), $program.Count, ($programSize / 1MB), $assets.Count, $clock.Elapsed.TotalSeconds
}
finally {
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}
