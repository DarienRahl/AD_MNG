# What the Microsoft Store package's scripts (build-msix.ps1, test-msix-install.ps1) and the release's zip step share
# (docs/dev/microsoft-store.md D1-D3, D8): the files of the program as the zip ships them, the package version, the
# package identity and its family name, the manifest template, the makeappx mapping file, the Windows SDK tools and
# the activation of an installed package. Tested by AdMng.Packaging.Tests.ps1.
Set-StrictMode -Version 3.0

# D3: the identity CI packs with while packaging/msix/identity.json is all null (the publisher display name is the
# project's Company, as Q6 decided for the Store's).
$script:CiTestIdentity = @{ IdentityName = 'AdMng.CiTest'; Publisher = 'CN=AdMng CI Test'; DisplayName = 'Sternik AD (CI test)' }
$script:IdentityKeys = 'displayName', 'identityName', 'publisher', 'publisherDisplayName', 'packageFamilyName', 'storeId'
$script:Placeholders = [ordered]@{
    '@IDENTITY_NAME@' = 'IdentityName'; '@PUBLISHER@' = 'Publisher'; '@PUBLISHER_DISPLAY_NAME@' = 'PublisherDisplayName'
    '@DISPLAY_NAME@' = 'DisplayName'; '@VERSION@' = 'Version'
}
# The Identity Name rules of the schema (the Windows 8 page of Identity lists them all), as check_msix.py applies them.
$script:ReservedNames = @('CON', 'PRN', 'AUX', 'NUL') + (1..9 | ForEach-Object { "COM$_"; "LPT$_" })
$script:ReservedPrefixes = @($script:ReservedNames | ForEach-Object { "$($_.ToLowerInvariant())." }) + 'xn--'
# D30: the versions of the validation candidates, 1.0.65535 down to 1.0.65526 (build-msix.ps1 -ValidationCandidate 1 to
# 10) - never a release's; check_msix.py reserves the same ten (VALIDATION_VERSIONS) and holds this line to it.
$script:ValidationVersions = @(1..10 | ForEach-Object { "1.0.$(65536 - $_)" })

function Select-ProgramFiles {
    <#
    .SYNOPSIS
    The files of the program as the zip ships them (D2, audit DLR-3): the top-level files of the folder without symbols
    (.pdb) - no runtimes\ subfolders -, then the files to add (LICENSE and NOTICE of the repository). The release's zip
    step and the Store package take their files from here, so both hold the same program.
    #>
    [CmdletBinding()]
    [OutputType([IO.FileInfo])]
    param([Parameter(Mandatory)][string]$Folder, [string[]]$Add = @())
    if (-not (Test-Path -LiteralPath $Folder -PathType Container)) { throw "The program folder $Folder does not exist." }
    $files = [Collections.Generic.List[IO.FileInfo]]::new()
    # Ordinal and case-insensitive, NTFS's own order (the zip's before the function existed), on every system and culture.
    [IO.FileInfo[]]$program = @(Get-ChildItem -LiteralPath $Folder -File | Where-Object { $_.Extension -ne '.pdb' })
    [Array]::Sort($program, [Comparison[IO.FileInfo]] { param($a, $b) [StringComparer]::OrdinalIgnoreCase.Compare($a.Name, $b.Name) })
    $files.AddRange($program)
    foreach ($path in $Add) {
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "The file $path to add to the program files does not exist." }
        $files.Add((Get-Item -LiteralPath $path))
    }
    $twice = @($files | Group-Object { $_.Name.ToUpperInvariant() } | Where-Object Count -GT 1)
    if ($twice) { throw "The program files name $($twice[0].Group[0].Name) twice." }
    $files
}

function ConvertTo-PackageVersion {
    <#
    .SYNOPSIS
    The manifest's Version for a release version (D3), as package_version of check_msix.py: X.Y.Z -> X.Y.Z.0 (Package),
    no package for a version with a suffix (Package $null), and whether the Store takes it (Store: not with a first part 0).
    #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][AllowEmptyString()][string]$Version)
    if ($Version -cnotmatch '^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(-[0-9A-Za-z.-]+)?$') {
        throw "Version '$Version' is not X.Y.Z (with an optional -suffix)."
    }
    $parts = @([long]$Matches[1], [long]$Matches[2], [long]$Matches[3])
    if (@($parts | Where-Object { $_ -gt 65535 }).Count) { throw "Version '$Version': a package version part is at most 65535." }
    if ($Matches[4]) { return [pscustomobject]@{ Package = $null; Store = $false } }
    [pscustomobject]@{ Package = ($parts -join '.') + '.0'; Store = $parts[0] -ne 0 }
}

function Get-PublisherId {
    <#
    .SYNOPSIS
    The 13 characters after the underscore of a package family name (D3): the first 8 bytes of SHA-256 over the UTF-16LE
    publisher, read as 65 bits (a zero bit appended) in 13 groups of 5 over 0-9 and a-z without i, l, o and u.
    #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Publisher)
    $alphabet = '0123456789abcdefghjkmnpqrstvwxyz'
    $hash = [Security.Cryptography.SHA256]::HashData([Text.Encoding]::Unicode.GetBytes($Publisher))
    $bits = ''
    foreach ($byte in $hash[0..7]) { $bits += [Convert]::ToString($byte, 2).PadLeft(8, '0') }
    $bits += '0'
    -join (0..12 | ForEach-Object { $alphabet[[Convert]::ToInt32($bits.Substring($_ * 5, 5), 2)] })
}

function Get-PackageFamilyName {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$IdentityName, [Parameter(Mandatory)][string]$Publisher)
    "${IdentityName}_$(Get-PublisherId $Publisher)"
}

function Get-ProjectProperty {
    <# .SYNOPSIS A property of Directory.Build.props (VersionPrefix, Company). #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$RepositoryRoot, [Parameter(Mandatory)][string]$Name)
    $props = [xml](Get-Content -Raw -LiteralPath (Join-Path $RepositoryRoot 'Directory.Build.props'))
    $node = $props.SelectSingleNode("/Project/PropertyGroup/$Name")
    if (-not $node -or -not $node.InnerText.Trim()) { throw "Directory.Build.props has no $Name." }
    $node.InnerText.Trim()
}

function Get-MsixIdentity {
    <#
    .SYNOPSIS
    The identity of the package (D3): packaging/msix/identity.json when the owner has set it from Partner Center, checked
    by the rules of check_msix.py identity (release.sh check runs that first; keep the two alike) - its family name
    computed, never trusted; the CI test identity while all six are null.
    #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$RepositoryRoot)
    $file = Join-Path $RepositoryRoot 'packaging/msix/identity.json'
    $values = Get-Content -Raw -LiteralPath $file | ConvertFrom-Json -AsHashtable
    if ($values -isnot [Collections.IDictionary]) { throw "$file is not a JSON object with the six keys $($script:IdentityKeys -join ', ')." }
    $missing = @($script:IdentityKeys | Where-Object { -not $values.Contains($_) })
    if ($missing) { throw "$file has no $($missing -join ', ') (tools/packaging/check_msix.py identity says what is wrong)." }
    $unknown = @($values.Keys | Where-Object { $script:IdentityKeys -cnotcontains $_ })
    if ($unknown) { throw "$file has the unknown key $($unknown -join ', ') (the keys are $($script:IdentityKeys -join ', '))." }
    foreach ($key in $script:IdentityKeys) {
        $value = $values[$key]
        if ($null -ne $value -and $value -isnot [string]) { throw "$file`: $key must be a string or null, not $($value | ConvertTo-Json -Compress)." }
        if ($value -is [string] -and (-not $value.Trim() -or $value -cne $value.Trim())) { throw "$file`: $key is empty or has spaces around it." }
    }
    $unset = @($script:IdentityKeys | Where-Object { $null -eq $values[$_] })
    if ($unset.Count -eq $script:IdentityKeys.Count) {
        $ci = $script:CiTestIdentity
        return [pscustomobject]@{
            IsCiTest = $true; IdentityName = $ci.IdentityName; Publisher = $ci.Publisher; DisplayName = $ci.DisplayName
            PublisherDisplayName = Get-ProjectProperty -RepositoryRoot $RepositoryRoot -Name Company
            PackageFamilyName = Get-PackageFamilyName $ci.IdentityName $ci.Publisher; StoreId = $null
        }
    }
    if ($unset) { throw "$file is set in part ($($unset -join ', ') still null): set all six from Partner Center or none." }
    $name = [string]$values.identityName
    if ($problem = Get-IdentityNameProblem $name) { throw "$file`: identityName '$name' $problem." }
    $publisher = [string]$values.publisher
    if (-not $publisher.StartsWith('CN=', [StringComparison]::Ordinal)) { throw "$file`: publisher '$publisher' is not the CN=... of Partner Center." }
    if ($publisher.Length -gt 8192) { throw "$file`: publisher has $($publisher.Length) characters, at most 8192." }
    foreach ($key in 'displayName', 'publisherDisplayName') {
        if ($values[$key].Length -gt 256) { throw "$file`: $key has $($values[$key].Length) characters, at most 256." }
    }
    $family = Get-PackageFamilyName $name $publisher
    if ($values.packageFamilyName -cne $family) {
        throw "$file`: packageFamilyName is $($values.packageFamilyName), the identity gives $family (one of the three is mistyped)."
    }
    if ($values.storeId -cnotmatch '^[0-9A-Z]{12}$') { throw "$file`: storeId '$($values.storeId)' is not a Store ID (12 upper-case letters and digits)." }
    [pscustomobject]@{
        IsCiTest = $false; IdentityName = $name; Publisher = $publisher; DisplayName = [string]$values.displayName
        PublisherDisplayName = [string]$values.publisherDisplayName; PackageFamilyName = $family; StoreId = [string]$values.storeId
    }
}

function Get-IdentityNameProblem {
    <#
    .SYNOPSIS
    Why a name cannot be the Identity Name of a package ($null when it can), as identity_name_problem of check_msix.py:
    3 to 50 letters, digits, periods and dashes; not a device name; not beginning with a device name and a period or
    with xn--, not ending with a period, not containing .xn-- - in any case of the letters (the schema's rules).
    #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][AllowEmptyString()][string]$Name)
    if ($Name.Contains('_')) { return 'has an underscore, which separates the fields of a package name (D3)' }
    if ($Name -cnotmatch '^[A-Za-z0-9.-]*$') { return 'may hold only letters, digits, periods and dashes' }
    if ($Name.Length -lt 3 -or $Name.Length -gt 50) { return "has $($Name.Length) characters, the schema allows 3 to 50" }
    if ($script:ReservedNames -contains $Name.ToUpperInvariant()) { return 'is a reserved device name' }
    $lower = $Name.ToLowerInvariant()
    $prefix = $script:ReservedPrefixes | Where-Object { $lower.StartsWith($_, [StringComparison]::Ordinal) } | Select-Object -First 1
    if ($prefix) { return "begins with '$prefix', which the schema of Identity refuses" }
    if ($Name.EndsWith('.')) { return 'ends with a period, which the schema of Identity refuses' }
    if ($lower.Contains('.xn--')) { return "contains '.xn--', which the schema of Identity refuses" }
    $null
}

function Resolve-PackageBuild {
    <#
    .SYNOPSIS
    What build-msix.ps1 packs: Version (VersionPrefix of Directory.Build.props, -Version, or with -ValidationCandidate
    the candidate's own), Package (X.Y.Z.0), Store (whether the Store takes the version), Identity (Get-MsixIdentity),
    FileName and ValidationCandidate (0 or the candidate's number).
    .DESCRIPTION
    A validation candidate (D30) is the package the owner uploads to a draft submission to see what Partner Center
    reports before the first release: candidate n (1 to 10) has the version 1.0.(65536 - n) - 1.0.65535 the first -,
    which no release ever has (check_msix.py version refuses them as VersionPrefix and this function as -Version): the
    Store refuses a package whose full name it already has with other content, and a deleted draft may keep its
    package's full name. It needs the Store identity (validating the CI test identity tells nothing), and is named
    AdMng-<version>-validation-win-x64.msix. A second candidate with other content takes the next number.
    #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$RepositoryRoot, [string]$Version, [int]$ValidationCandidate)
    $candidate = $PSBoundParameters.ContainsKey('ValidationCandidate')
    if ($candidate) {
        if ($ValidationCandidate -lt 1 -or $ValidationCandidate -gt $script:ValidationVersions.Count) {
            throw "A validation candidate is numbered 1 to $($script:ValidationVersions.Count), not $ValidationCandidate (D30)."
        }
        if ($Version) { throw "-Version and -ValidationCandidate exclude each other: a validation candidate has its own version (D30)." }
        $Version = $script:ValidationVersions[$ValidationCandidate - 1]
    }
    elseif (-not $Version) { $Version = Get-ProjectProperty -RepositoryRoot $RepositoryRoot -Name VersionPrefix }
    $packageVersion = ConvertTo-PackageVersion $Version
    if (-not $packageVersion.Package) { throw "Version $Version has a suffix: a pre-release gets no Store package (D3)." }
    if (-not $candidate -and $script:ValidationVersions -contains $Version) {
        throw "Version $Version is a validation candidate's version (D30: $($script:ValidationVersions[-1]) to $($script:ValidationVersions[0]) are never a release's); build the candidate with -ValidationCandidate."
    }
    $identity = Get-MsixIdentity -RepositoryRoot $RepositoryRoot
    if ($candidate -and $identity.IsCiTest) {
        throw 'A validation candidate needs the Store identity in packaging/msix/identity.json (D30): Partner Center checks the package against the reserved name.'
    }
    [pscustomobject]@{
        Version = $Version; Package = $packageVersion.Package; Store = $packageVersion.Store; Identity = $identity
        FileName = if ($candidate) { "AdMng-$Version-validation-win-x64.msix" } else { "AdMng-$Version-win-x64.msix" }
        ValidationCandidate = if ($candidate) { $ValidationCandidate } else { 0 }
    }
}

function Expand-ManifestTemplate {
    <#
    .SYNOPSIS
    packaging/msix/AppxManifest.xml with its five placeholders filled (D3); the values are escaped for XML. Values is a
    hashtable with IdentityName, Publisher, PublisherDisplayName, DisplayName and Version.
    #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Template, [Parameter(Mandatory)][hashtable]$Values)
    $found = @([regex]::Matches($Template, '@[A-Z_]+@') | ForEach-Object Value | Sort-Object -Unique)
    $unknown = @($found | Where-Object { -not $script:Placeholders.Contains($_) })
    if ($unknown) { throw "The manifest template has the unknown placeholder $($unknown -join ', ')." }
    $text = $Template
    foreach ($placeholder in $script:Placeholders.Keys) {
        if (-not $text.Contains($placeholder)) { throw "The manifest template lacks $placeholder." }
        $text = $text.Replace($placeholder, [Security.SecurityElement]::Escape([string]$Values[$script:Placeholders[$placeholder]]))
    }
    $text
}

function New-MakeAppxMapping {
    <#
    .SYNOPSIS
    The text of a makeappx mapping file ("[Files]", then "source" "path in the package" per line): the package is packed
    from the files where they lie, without copying the program.
    #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][object[]]$Files)
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $lines = [Text.StringBuilder]::new("[Files]`n")
    foreach ($file in $Files) {
        if ("$($file.Source)$($file.Target)".Contains('"')) { throw "A path with a quote cannot go into a makeappx mapping file: $($file.Source)" }
        if (-not $seen.Add($file.Target)) { throw "The package would hold $($file.Target) twice." }
        [void]$lines.Append("`"$($file.Source)`" `"$($file.Target)`"`n")
    }
    $lines.ToString()
}

function Compare-PackageFiles {
    <#
    .SYNOPSIS
    The files of an installed package (paths under its folder) against the packed ones: Missing and Extra, and Added -
    what makeappx and signtool put beside the packed files (AppxBlockMap.xml, AppxSignature.p7x, AppxMetadata\...).
    AppxManifest.xml is a packed file like any other.
    #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string[]]$Expected, [Parameter(Mandatory)][string[]]$Present)
    $added = @($Present | Where-Object { $_ -like 'Appx*' -and $_ -ne 'AppxManifest.xml' })
    $content = @($Present | Where-Object { $_ -notin $added })
    [pscustomobject]@{
        Missing = @($Expected | Where-Object { $_ -notin $content })
        Extra = @($content | Where-Object { $_ -notin $Expected })
        Added = $added
    }
}

function Find-WindowsSdkTool {
    <#
    .SYNOPSIS
    A tool of the newest Windows SDK on this computer (D1): %ProgramFiles(x86)%\Windows Kits\10\bin\10.*\x64\<name>.
    The GitHub runner image has makeappx, makepri and signtool of 10.0.26100 there (M2 As built).
    #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Name)
    $bin = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
    $tool = Get-ChildItem -LiteralPath $bin -Directory -Filter '10.*' -ErrorAction SilentlyContinue |
        Sort-Object { [version]$_.Name } -Descending |
        ForEach-Object { Join-Path $_.FullName "x64\$Name" } | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    if (-not $tool) { throw "$Name was not found under $bin\10.*\x64 - install the Windows SDK (docs/dev/microsoft-store.md D1)." }
    $tool
}

function Invoke-Tool {
    <#
    .SYNOPSIS
    Runs a tool with its arguments, prints what it wrote, and fails on an exit code other than 0 (unless -AllowFailure)
    or when it runs longer than TimeoutSeconds (then it is stopped with its child processes). Returns ExitCode, Output
    (what it printed of the tool's standard output, then of its standard error) and Complete (false when a process the
    tool started still held its output 5 s after the tool ended). ToolEncoding reads a tool that writes another
    encoding than the console's: makepri writes UTF-16 ([Text.Encoding]::Unicode), read otherwise as text with NULs
    (not named OutputEncoding, which would hide PowerShell's preference variable of that name in the function).
    Every call names its bound, so that a hanging tool ends its step and not the CI job (which would lose the package
    and the reports).
    #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$File, [string[]]$Arguments = @(), [Parameter(Mandatory)][int]$TimeoutSeconds, [switch]$AllowFailure, [Text.Encoding]$ToolEncoding)
    $info = [Diagnostics.ProcessStartInfo]::new($File)
    if ($ToolEncoding) {
        $info.StandardOutputEncoding = $ToolEncoding
        $info.StandardErrorEncoding = $ToolEncoding
    }
    foreach ($argument in $Arguments) { $info.ArgumentList.Add($argument) }
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $info.UseShellExecute = $false
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $process = [Diagnostics.Process]::Start($info)
    # The output is read line by line on this thread, so that what arrived is kept: a process the tool started and left
    # running can hold the inherited output pipes after the tool ended, and the rest is then waited for at most 5 s - it
    # cannot hold the step past the tool's own bound, and the lines the tool wrote before are still printed.
    $readers = $process.StandardOutput, $process.StandardError
    $lines = [Collections.Generic.List[string]]::new(), [Collections.Generic.List[string]]::new()
    $reads = @($readers[0].ReadLineAsync(), $readers[1].ReadLineAsync())
    $ended = $true
    $until = $null
    while ($true) {
        if ($null -eq $until) {
            if ($process.HasExited) { $until = $clock.Elapsed.TotalSeconds + 5 }
            elseif ($clock.Elapsed.TotalSeconds -ge $TimeoutSeconds) {
                $process.Kill($true)
                $process.WaitForExit()
                $ended = $false
                $until = $clock.Elapsed.TotalSeconds + 5
            }
        }
        $open = @($reads | Where-Object { $null -ne $_ })
        if (-not $open) {
            if ($null -ne $until) { break }
            $null = $process.WaitForExit(100)
            continue
        }
        if ($null -ne $until -and $clock.Elapsed.TotalSeconds -ge $until) { break }
        $null = [Threading.Tasks.Task]::WaitAny([Threading.Tasks.Task[]]$open, 100)
        foreach ($i in 0, 1) {
            if ($null -eq $reads[$i] -or -not $reads[$i].IsCompleted) { continue }
            $line = if ($reads[$i].IsCompletedSuccessfully) { $reads[$i].Result }
            if ($null -eq $line) { $reads[$i] = $null }
            else {
                $lines[$i].Add($line)
                $reads[$i] = $readers[$i].ReadLineAsync()
            }
        }
    }
    $complete = $null -eq $reads[0] -and $null -eq $reads[1]
    "> $([IO.Path]::GetFileName($File)) $($Arguments -join ' ')" | Out-Host
    $output = @(foreach ($stream in $lines) {
        $text = $stream -join [Environment]::NewLine
        if ($text.Trim()) { $text.TrimEnd() }
    }) -join [Environment]::NewLine
    if ($output) { $output | Out-Host }
    if (-not $complete) { '  (the output may be incomplete: a process the tool started still held its pipes 5 s after the tool ended)' | Out-Host }
    ('  exit code {0}, {1:N1} s' -f $process.ExitCode, $clock.Elapsed.TotalSeconds) | Out-Host
    if (-not $ended) { throw "$([IO.Path]::GetFileName($File)) did not end within $TimeoutSeconds s and was stopped." }
    if ($process.ExitCode -ne 0 -and -not $AllowFailure) { throw "$([IO.Path]::GetFileName($File)) failed with exit code $($process.ExitCode)." }
    [pscustomobject]@{ ExitCode = $process.ExitCode; Output = $output; Complete = $complete }
}

function Invoke-BoundedProcess {
    <#
    .SYNOPSIS
    Starts a program with its standard output and error redirected to two files and waits for it at most TimeoutSeconds;
    one that runs longer is stopped with its child processes. The result has ProcessId, ExitCode (null when stopped),
    TimedOut, Seconds and Output (the lines of standard output, then those of standard error). The install test starts
    the packaged program through its alias this way (D8). Each argument arrives as given: one with a space or a quote is
    quoted by the rules programs read their command line with (CommandLineToArgvW, .NET on every system).
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$File, [string[]]$Arguments = @(), [Parameter(Mandatory)][string]$WorkingDirectory,
        [Parameter(Mandatory)][string]$StandardOutput, [Parameter(Mandatory)][string]$StandardError, [int]$TimeoutSeconds = 300
    )
    $start = @{
        FilePath = $File; PassThru = $true; WorkingDirectory = $WorkingDirectory
        RedirectStandardOutput = $StandardOutput; RedirectStandardError = $StandardError
    }
    # Start-Process joins its arguments with spaces as they are, so each is quoted here: backslashes before a quote and
    # at the end are doubled, a quote gets a backslash.
    $quoted = foreach ($argument in $Arguments) {
        if ($argument -cmatch '^[^\s"]+$') { $argument }
        else { '"' + (($argument -replace '(\\*)"', '$1$1\"') -replace '(\\+)$', '$1$1') + '"' }
    }
    if ($quoted) { $start.ArgumentList = @($quoted) -join ' ' }
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $process = Start-Process @start
    # The handle at once: a process of Start-Process -PassThru whose handle was never opened while it ran has no exit
    # code once it has ended.
    $null = $process.Handle
    $ended = $process.WaitForExit($TimeoutSeconds * 1000)
    if (-not $ended) {
        try { $process.Kill($true) } catch [InvalidOperationException] { }
        $null = $process.WaitForExit(10000)
    }
    $seconds = $clock.Elapsed.TotalSeconds
    [pscustomobject]@{
        ProcessId = $process.Id
        ExitCode = if ($ended) { $process.ExitCode } else { $null }
        TimedOut = -not $ended
        Seconds = $seconds
        Output = @(Get-Content -LiteralPath $StandardOutput, $StandardError -ErrorAction SilentlyContinue) -join [Environment]::NewLine
    }
}

function Read-PackageManifest {
    <# .SYNOPSIS The AppxManifest.xml inside a package (.msix is a zip file). #>
    [CmdletBinding()]
    [OutputType([xml])]
    param([Parameter(Mandatory)][string]$Package)
    $zip = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $Package).Path)
    try {
        $entry = $zip.GetEntry('AppxManifest.xml')
        if (-not $entry) { throw "$Package has no AppxManifest.xml." }
        $reader = [IO.StreamReader]::new($entry.Open())
        try { [xml]$reader.ReadToEnd() } finally { $reader.Dispose() }
    }
    finally { $zip.Dispose() }
}

function Start-PackagedApplication {
    <#
    .SYNOPSIS
    Starts an installed packaged application the way Start does - IApplicationActivationManager::ActivateApplication with
    its application user model id (<family name>!<application id>) and the arguments - and waits for the process it
    returns (D8). The result has ProcessId, ExitCode, TimedOut (the process was then stopped with its child processes)
    and Seconds. Windows only.
    #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$AppUserModelId, [string]$Arguments = '', [int]$TimeoutSeconds = 300)
    if (-not ('AdMngPackaging.PackagedApplication' -as [type])) {
        Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AdMngPackaging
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

    public sealed class ActivationResult
    {
        public uint ProcessId { get; init; }
        public int? ExitCode { get; init; }
        public bool TimedOut { get; init; }
        public double Seconds { get; init; }
    }

    public static class PackagedApplication
    {
        private const int NoErrorUi = 0x2;              // AO_NOERRORUI
        private const uint Synchronize = 0x00100000;
        private const uint QueryLimitedInformation = 0x1000;
        private const uint Terminate = 0x0001;
        private const uint WaitTimeout = 0x102;

        [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, uint id);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetExitCodeProcess(IntPtr handle, out uint code);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool TerminateProcess(IntPtr handle, uint code);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);

        public static ActivationResult Run(string appUserModelId, string arguments, int timeoutSeconds)
        {
            var clock = Stopwatch.StartNew();
            var manager = (IApplicationActivationManager)new ApplicationActivationManager();
            Marshal.ThrowExceptionForHR(manager.ActivateApplication(appUserModelId, arguments, NoErrorUi, out uint id));
            IntPtr handle = OpenProcess(Synchronize | QueryLimitedInformation | Terminate, false, id);
            if (handle == IntPtr.Zero)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), $"The process {id} that ActivateApplication started cannot be opened.");
            }

            try
            {
                if (WaitForSingleObject(handle, (uint)timeoutSeconds * 1000) == WaitTimeout)
                {
                    // Stopped with its child processes, as Invoke-BoundedProcess stops the run through the alias; the
                    // handle held here keeps the id from being reused meanwhile.
                    try
                    {
                        using var process = Process.GetProcessById((int)id);
                        process.Kill(entireProcessTree: true);
                    }
                    catch (Exception)
                    {
                        // It ended meanwhile, or a child could not be stopped: the process itself is stopped below.
                    }

                    TerminateProcess(handle, 1);
                    WaitForSingleObject(handle, 10000);
                    return new ActivationResult { ProcessId = id, TimedOut = true, Seconds = clock.Elapsed.TotalSeconds };
                }

                if (!GetExitCodeProcess(handle, out uint code))
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                }

                return new ActivationResult { ProcessId = id, ExitCode = unchecked((int)code), Seconds = clock.Elapsed.TotalSeconds };
            }
            finally
            {
                CloseHandle(handle);
            }
        }
    }
}
'@
    }
    [AdMngPackaging.PackagedApplication]::Run($AppUserModelId, $Arguments, $TimeoutSeconds)
}

function Read-AppDataReport {
    <#
    .SYNOPSIS
    The files of the AppData probe (docs/dev/microsoft-store.md D14, probe P3): every line "appdata<TAB>operation<TAB>path
    <TAB>SHA-256<TAB>final path" of a smoke report (SmokeTest.AppData.cs writes them) as an object with Operation, Path,
    Sha256 and FinalPath; other lines are left out.
    #>
    [CmdletBinding()]
    param([AllowEmptyString()][Parameter(Mandatory)][string]$Text)
    foreach ($line in $Text -split '\r?\n') {
        $fields = $line.Split("`t")
        if ($fields.Count -eq 5 -and $fields[0] -ceq 'appdata') {
            [pscustomobject]@{ Operation = $fields[1]; Path = $fields[2]; Sha256 = $fields[3].ToLowerInvariant(); FinalPath = $fields[4] }
        }
    }
}

function Get-AppDataOutcome {
    <#
    .SYNOPSIS
    Where each file of the AppData probe is, seen from outside the package (D14, P3): Outcome is "real" (the real path holds
    the probe's bytes), "private" (only a copy under the package's folder does: a file with the probe's bytes whose path
    ends as this one does from its first AdMng-smoke-… folder or file on - so the same name in another probe folder is not
    taken for it), "both", "lost"
    (neither), "unchanged" (the probe only read it: the seed's bytes) or, for the reads of operation a, "read the seed" /
    "read other bytes" / "not seeded". Real says what the real path holds (the probe's bytes, the seed's bytes, other
    bytes, missing), Private the copies found, relative to PackageFolder, and Written whether the probe wrote the file.
    #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][AllowEmptyCollection()][object[]]$File, [AllowEmptyCollection()][object[]]$Seed = @(), [Parameter(Mandatory)][string]$PackageFolder)
    $seeded = @{}
    foreach ($entry in $Seed) { $seeded[$entry.Path.ToLowerInvariant()] = $entry.Sha256.ToLowerInvariant() }
    # A folder the account may not read (the package's AC folder holds such) is passed over, not an error.
    $copies = @(if (Test-Path -LiteralPath $PackageFolder) { Get-ChildItem -LiteralPath $PackageFolder -Recurse -File -Force -ErrorAction SilentlyContinue })
    $hashOf = { param($path) try { (Get-FileHash -LiteralPath $path -Algorithm SHA256 -ErrorAction Stop).Hash.ToLowerInvariant() } catch { $null } }
    $root = (Resolve-Path -LiteralPath $PackageFolder -ErrorAction SilentlyContinue).Path
    foreach ($entry in $File) {
        $sha = $entry.Sha256.ToLowerInvariant()
        $parts = $entry.Path.Split([char[]]@('\', '/'))
        $first = [Array]::FindIndex($parts, [Predicate[string]] { param($part) $part.StartsWith('AdMng-smoke-', [StringComparison]::OrdinalIgnoreCase) })
        # @(): the output of an if statement is unrolled, and a one-part tail would be a string.
        $tail = @(if ($first -ge 0) { $parts[$first..($parts.Count - 1)] } else { $parts[-1] })
        $seedSha = $seeded[$entry.Path.ToLowerInvariant()]
        $realSha = if (Test-Path -LiteralPath $entry.Path -PathType Leaf) { & $hashOf $entry.Path }
        $real = if ($null -eq $realSha) { 'missing' } elseif ($realSha -ceq $sha) { 'the probe''s bytes' } elseif ($realSha -ceq $seedSha) { 'the seed''s bytes' } else { 'other bytes' }
        $private = @(foreach ($copy in $copies) {
                $copyParts = $copy.FullName.Split([char[]]@('\', '/'))
                $ends = $copyParts.Count -gt $tail.Count -and (($copyParts[($copyParts.Count - $tail.Count)..($copyParts.Count - 1)] -join '/') -ieq ($tail -join '/'))
                if ($ends -and $copy.FullName -ine $entry.Path -and (& $hashOf $copy.FullName) -ceq $sha) {
                    $copy.FullName.Substring($root.Length).TrimStart('\', '/')
                }
            })
        $written = $entry.Operation -cne 'a' -and $sha -cne $seedSha
        $outcome = if ($entry.Operation -ceq 'a') {
            if ($null -eq $seedSha) { 'not seeded' } elseif ($seedSha -ceq $sha) { 'read the seed' } else { 'read other bytes' }
        }
        elseif (-not $written) { 'unchanged' }
        elseif ($realSha -ceq $sha) { if ($private.Count) { 'both' } else { 'real' } }
        elseif ($private.Count) { 'private' }
        else { 'lost' }
        [pscustomobject]@{
            Operation = $entry.Operation; Path = $entry.Path; Sha256 = $sha; FinalPath = $entry.FinalPath
            Outcome = $outcome; Real = $real; Private = $private; Written = $written
        }
    }
}

function Get-AppDataVerdict {
    <#
    .SYNOPSIS
    The outcome of Q8's rule for the AppData probe (D14): O1 when every write of b-e into the seeded folder reached the real
    files and every write of f into the fresh folder stayed private; O2 when the writes of b-e split between the real and
    the private place; O3 when every write of b-e and f reached the real folders; "other" for anything else and "none"
    without a write. The result has Verdict and Text.
    #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][AllowEmptyCollection()][object[]]$Outcome)
    $seeded = @($Outcome | Where-Object { $_.Written -and $_.Operation -cin 'b', 'c', 'd', 'e' } | ForEach-Object Outcome)
    $fresh = @($Outcome | Where-Object { $_.Written -and $_.Operation -ceq 'f' } | ForEach-Object Outcome)
    $count = { param($list, $value) @($list | Where-Object { $_ -ceq $value }).Count }
    $verdict, $text = if (-not $seeded.Count -and -not $fresh.Count) { 'none', 'the probe wrote nothing' }
    elseif ((& $count $seeded 'real') -eq $seeded.Count -and (& $count $fresh 'real') -eq $fresh.Count) {
        'O3', 'every write reached the real folders, the seeded and the fresh one'
    }
    elseif ((& $count $seeded 'real') -eq $seeded.Count -and $fresh.Count -and (& $count $fresh 'private') -eq $fresh.Count) {
        'O1', 'the writes into the seeded folder reached the real files, those into the fresh folder stayed private'
    }
    elseif ((& $count $seeded 'real') -and ((& $count $seeded 'private') -or (& $count $seeded 'both'))) {
        'O2', 'the writes into the seeded folder split between the real files and private copies'
    }
    elseif ((& $count $seeded 'both') -and -not (& $count $seeded 'private')) {
        'O2', 'some writes into the seeded folder are in both places'
    }
    else { 'other', "seeded folder: $($seeded -join ', '); fresh folder: $($fresh -join ', ')" }
    [pscustomobject]@{ Verdict = $verdict; Text = $text }
}

function Format-AppDataMatrix {
    <#
    .SYNOPSIS
    The table of the AppData probe as the install test prints it (D14, P3): a header, then one line per file - the
    operation, the path with its root replaced by its label (Root: label -> folder, the longest that matches), the outcome,
    what the real path holds and the private copies found.
    #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][AllowEmptyCollection()][object[]]$Outcome, [Collections.IDictionary]$Root = @{})
    $roots = @($Root.GetEnumerator() | Sort-Object { $_.Value.Length } -Descending)
    '  {0,-4} {1,-64} {2,-16} {3,-18} {4}' -f 'op', 'file', 'outcome', 'real path holds', 'private copies (under the package''s folder)'
    foreach ($row in $Outcome) {
        $shown = $row.Path
        foreach ($entry in $roots) {
            if ($row.Path.StartsWith([string]$entry.Value, [StringComparison]::OrdinalIgnoreCase)) { $shown = $entry.Key + $row.Path.Substring(([string]$entry.Value).Length); break }
        }
        '  {0,-4} {1,-64} {2,-16} {3,-18} {4}' -f $row.Operation, $shown, $row.Outcome, $row.Real, $(if ($row.Private.Count) { $row.Private -join '; ' } else { '-' })
    }
}

function Get-FolderListing {
    <#
    .SYNOPSIS
    Every file under a folder as "relative path (n bytes)", by path, then a line for each folder the account may not read;
    nothing when the folder does not exist.
    #>
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Folder)
    if (-not (Test-Path -LiteralPath $Folder)) { return }
    $root = (Resolve-Path -LiteralPath $Folder).Path
    $denied = @()
    Get-ChildItem -LiteralPath $root -Recurse -File -Force -ErrorAction SilentlyContinue -ErrorVariable denied | Sort-Object { $_.FullName } |
        ForEach-Object { '{0} ({1} bytes)' -f $_.FullName.Substring($root.Length).TrimStart('\', '/'), $_.Length }
    foreach ($problem in $denied) { "(not listed: $($problem.Exception.Message))" }
}

Export-ModuleMember -Function Select-ProgramFiles, ConvertTo-PackageVersion, Get-PublisherId, Get-PackageFamilyName,
    Get-ProjectProperty, Get-MsixIdentity, Get-IdentityNameProblem, Resolve-PackageBuild, Expand-ManifestTemplate, New-MakeAppxMapping, Compare-PackageFiles, Find-WindowsSdkTool, Invoke-Tool,
    Invoke-BoundedProcess, Read-PackageManifest, Start-PackagedApplication, Read-AppDataReport, Get-AppDataOutcome, Get-AppDataVerdict,
    Format-AppDataMatrix, Get-FolderListing
