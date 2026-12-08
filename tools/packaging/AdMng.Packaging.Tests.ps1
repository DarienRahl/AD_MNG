# The tests of tools/packaging/AdMng.Packaging.psm1 - the functions the Store package's scripts and the release's zip
# step share (docs/dev/microsoft-store.md D2, D3) - in plain PowerShell (no test framework): run by the CI job "msix"
# before it builds the package, and anywhere with `pwsh tools/packaging/AdMng.Packaging.Tests.ps1` (Linux too: the
# functions tested here touch no Windows tool). Exit code 0 when every case passes.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 3.0
Import-Module (Join-Path $PSScriptRoot 'AdMng.Packaging.psm1') -Force

$script:cases = 0
$script:failures = [Collections.Generic.List[string]]::new()

function Expect([string]$Case, [bool]$Condition, $Detail = '') {
    $script:cases++
    if (-not $Condition) { $script:failures.Add("$Case$(if ("$Detail") { " - got $Detail" })") }
}

function Refusal([scriptblock]$Action) {
    try { $result = & $Action; "accepted as $($result | Out-String)".Trim() } catch { $_.Exception.Message }
}

$work = Join-Path ([IO.Path]::GetTempPath()) ("admng-packaging-tests-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
try {
    # Select-ProgramFiles: the zip's rule (D2) - the top-level files of the folder without symbols, then the added files.
    $publish = New-Item -ItemType Directory -Path (Join-Path $work 'publish')
    foreach ($name in 'AdMng.exe', 'AdMng.pdb', 'powershell.config.json', 'D3DCompiler_47_cor3.dll', 'AdMng.PowerShell.dll-Help.xml') {
        Set-Content -LiteralPath (Join-Path $publish $name) -Value $name
    }
    New-Item -ItemType Directory -Path (Join-Path $publish 'runtimes/win-x64/lib') -Force | Out-Null
    Set-Content -LiteralPath (Join-Path $publish 'runtimes/win-x64/lib/native.dll') -Value 'x'
    $legal = foreach ($name in 'LICENSE', 'NOTICE') { $file = Join-Path $work $name; Set-Content -LiteralPath $file -Value $name; $file }

    $selected = @(Select-ProgramFiles -Folder $publish -Add $legal)
    Expect 'Select-ProgramFiles takes the top-level files without .pdb, then the added files' `
        (($selected.Name -join ',') -ceq 'AdMng.exe,AdMng.PowerShell.dll-Help.xml,D3DCompiler_47_cor3.dll,powershell.config.json,LICENSE,NOTICE') `
        ($selected.Name -join ',')
    Expect 'Select-ProgramFiles gives files with their full paths' (@($selected | Where-Object { -not (Test-Path -LiteralPath $_.FullName) }).Count -eq 0)
    Expect 'Select-ProgramFiles without added files' ((@(Select-ProgramFiles -Folder $publish).Name -join ',') -ceq 'AdMng.exe,AdMng.PowerShell.dll-Help.xml,D3DCompiler_47_cor3.dll,powershell.config.json')
    $twice = Refusal { Select-ProgramFiles -Folder $publish -Add (Join-Path $publish 'AdMng.exe') }
    Expect 'Select-ProgramFiles refuses a file name twice' ($twice -like '*AdMng.exe*twice*') $twice
    $missing = Refusal { Select-ProgramFiles -Folder $publish -Add (Join-Path $work 'NOPE') }
    Expect 'Select-ProgramFiles refuses an added file that does not exist' ($missing -like '*NOPE*') $missing
    $noFolder = Refusal { Select-ProgramFiles -Folder (Join-Path $work 'nothing') }
    Expect 'Select-ProgramFiles refuses a folder that does not exist' ($noFolder -like '*nothing*') $noFolder
    # The order is ordinal, case-insensitive (NTFS's own order, which the zip step had before it used the function), not
    # the order a culture or the file system gives: there "a_b" comes before "ab", here after it.
    $order = New-Item -ItemType Directory -Path (Join-Path $work 'order')
    foreach ($name in 'c.txt', 'a_b.txt', 'B.txt', 'ab.txt', 'A.txt') { Set-Content -LiteralPath (Join-Path $order $name) -Value $name }
    $sorted = (@(Select-ProgramFiles -Folder $order).Name -join ',')
    Expect 'Select-ProgramFiles sorts the program files by name, ordinal and case-insensitive' ($sorted -ceq 'A.txt,ab.txt,a_b.txt,B.txt,c.txt') $sorted

    # ConvertTo-PackageVersion: as package_version of check_msix.py (D3).
    foreach ($case in @(
            @('1.2.3', '1.2.3.0', $true), @('0.17.0', '0.17.0.0', $false), @('65535.65535.65535', '65535.65535.65535.0', $true),
            @('1.0.0-rc.1', $null, $false), @('0.18.0-beta', $null, $false))) {
        $version = ConvertTo-PackageVersion $case[0]
        Expect "the package version of $($case[0]) is $($case[1]) (Store: $($case[2]))" `
            ($version.Package -ceq $case[1] -and $version.Store -eq $case[2]) "$($version.Package) $($version.Store)"
    }
    foreach ($case in @(@('1.65536.0', '65535'), @('70000.0.0', '65535'), @('1.2', 'X.Y.Z'), @('1.2.3.4', 'X.Y.Z'), @('01.2.3', 'X.Y.Z'), @('a.b.c', 'X.Y.Z'))) {
        $refused = Refusal { ConvertTo-PackageVersion $case[0] }
        Expect "the package version of $($case[0]) is refused ($($case[1]))" ($refused -like "*$($case[1])*" -and $refused -like "*$($case[0])*") $refused
    }

    # The package family name (D3), against two families Windows itself gives.
    $microsoft = 'CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US'
    $windows = 'CN=Microsoft Windows, O=Microsoft Corporation, L=Redmond, S=Washington, C=US'
    Expect 'the publisher id of Microsoft Corporation' ((Get-PublisherId $microsoft) -ceq '8wekyb3d8bbwe') (Get-PublisherId $microsoft)
    Expect 'the publisher id of Microsoft Windows' ((Get-PublisherId $windows) -ceq 'cw5n1h2txyewy') (Get-PublisherId $windows)
    Expect 'the family name of Windows Calculator' ((Get-PackageFamilyName 'Microsoft.WindowsCalculator' $microsoft) -ceq 'Microsoft.WindowsCalculator_8wekyb3d8bbwe')

    # Get-IdentityNameProblem: the Identity Name rules of the schema, as identity_name_problem of check_msix.py (the
    # Windows 8 page of Identity lists them all) - $null for a valid name, else why it is not.
    foreach ($case in @(
            @('12345Example.SternikAD', $null), @('AdMng.CiTest', $null), @('a-b', $null), @('Console.Tools', $null),
            @('com10.Tools', $null), @('Example.xnSternik', $null), @('Examplexn--Sternik', $null),
            @('ab', '3 to 50'), @(('a' * 51), '3 to 50'), @('Example_SternikAD', 'underscore'), @('Sternik AD', 'letters, digits'),
            @('CON', 'device name'), @('lpt1', 'device name'), @('con.Tools', "begins with 'con.'"), @('COM9.Tools', "begins with 'com9.'"),
            @('Lpt1.x', "begins with 'lpt1.'"), @('xn--sternik', "begins with 'xn--'"), @('XN--Sternik', "begins with 'xn--'"),
            @('Example.SternikAD.', 'ends with a period'), @('...', 'ends with a period'),
            @('Example.xn--SternikAD', "contains '.xn--'"), @('Example.XN--SternikAD', "contains '.xn--'"))) {
        $problem = Get-IdentityNameProblem $case[0]
        if ($null -eq $case[1]) { Expect "the identity name '$($case[0])' is valid" ($null -eq $problem) $problem }
        else { Expect "the identity name '$($case[0])' is refused ($($case[1]))" ($null -ne $problem -and $problem -clike "*$($case[1])*") $problem }
    }

    # Get-MsixIdentity: identity.json all null -> the CI test identity; all set -> checked, the family computed.
    $repository = New-Item -ItemType Directory -Path (Join-Path $work 'repository')
    New-Item -ItemType Directory -Path (Join-Path $repository 'packaging/msix') | Out-Null
    Set-Content -LiteralPath (Join-Path $repository 'Directory.Build.props') -Value '<Project><PropertyGroup><Company>Example &amp; Co</Company><VersionPrefix>0.17.0</VersionPrefix></PropertyGroup></Project>'
    $identityFile = Join-Path $repository 'packaging/msix/identity.json'
    $keys = 'displayName', 'identityName', 'publisher', 'publisherDisplayName', 'packageFamilyName', 'storeId'
    $null6 = [ordered]@{}; foreach ($key in $keys) { $null6[$key] = $null }
    $null6 | ConvertTo-Json | Set-Content -LiteralPath $identityFile
    $ci = Get-MsixIdentity -RepositoryRoot $repository
    Expect 'an identity.json of nulls gives the CI test identity' ($ci.IsCiTest -and $ci.IdentityName -ceq 'AdMng.CiTest' -and $ci.Publisher -ceq 'CN=AdMng CI Test' `
            -and $ci.DisplayName -ceq 'Sternik AD (CI test)' -and $ci.PublisherDisplayName -ceq 'Example & Co') ($ci | Out-String)
    Expect 'the CI test identity has the family name Windows gave it on the CI runner (M2)' ($ci.PackageFamilyName -ceq 'AdMng.CiTest_k1agkkzm36n6t') $ci.PackageFamilyName
    Expect 'Get-ProjectProperty reads VersionPrefix' ((Get-ProjectProperty -RepositoryRoot $repository -Name VersionPrefix) -ceq '0.17.0')

    $calculator = [ordered]@{ displayName = 'Calculator'; identityName = 'Microsoft.WindowsCalculator'; publisher = $microsoft
        publisherDisplayName = 'Microsoft Corporation'; packageFamilyName = 'Microsoft.WindowsCalculator_8wekyb3d8bbwe'; storeId = '9WZDNCRFHVN5' }
    $calculator | ConvertTo-Json | Set-Content -LiteralPath $identityFile
    $store = Get-MsixIdentity -RepositoryRoot $repository
    Expect 'a Store identity is read as it is' (-not $store.IsCiTest -and $store.IdentityName -ceq 'Microsoft.WindowsCalculator' -and $store.Publisher -ceq $microsoft `
            -and $store.PackageFamilyName -ceq 'Microsoft.WindowsCalculator_8wekyb3d8bbwe' -and $store.DisplayName -ceq 'Calculator') ($store | Out-String)
    foreach ($case in @(
            @{ Case = 'an identity set in part'; Change = @{ storeId = $null }; Fragment = 'storeId' },
            @{ Case = 'a mistyped family name'; Change = @{ packageFamilyName = 'Microsoft.WindowsCalculator_8wekyb3d8bbew' }; Fragment = '8wekyb3d8bbwe' },
            @{ Case = 'an identity name with an underscore'; Change = @{ identityName = 'Microsoft_WindowsCalculator' }; Fragment = 'identityName' },
            @{ Case = 'a publisher that is not CN=...'; Change = @{ publisher = 'Microsoft' }; Fragment = 'CN=' },
            # The rules of check_msix.py identity, which release.sh check runs first (D3).
            @{ Case = 'a reserved device name as identity name'; Change = @{ identityName = 'CON' }; Fragment = 'identityName' },
            @{ Case = 'a reserved device name in lower case'; Change = @{ identityName = 'com1' }; Fragment = 'identityName' },
            @{ Case = 'an identity name of two characters'; Change = @{ identityName = 'ab' }; Fragment = 'identityName' },
            @{ Case = 'an identity name that begins with a device name and a period'; Change = @{ identityName = 'con.Tools' }; Fragment = 'identityName' },
            @{ Case = 'an identity name that ends with a period'; Change = @{ identityName = 'Microsoft.WindowsCalculator.' }; Fragment = 'identityName' },
            @{ Case = 'an empty value'; Change = @{ displayName = ' ' }; Fragment = 'displayName' },
            @{ Case = 'a value with spaces around it'; Change = @{ publisherDisplayName = ' Microsoft Corporation' }; Fragment = 'publisherDisplayName' },
            @{ Case = 'a value that is no string'; Change = @{ storeId = 12 }; Fragment = 'storeId' },
            @{ Case = 'a Store ID of another form'; Change = @{ storeId = '9wzdncrfhvn5' }; Fragment = 'storeId' },
            @{ Case = 'a display name over 256 characters'; Change = @{ displayName = 'x' * 257 }; Fragment = 'displayName' },
            @{ Case = 'a publisher over 8192 characters'; Change = @{ publisher = 'CN=' + 'x' * 8190 }; Fragment = 'publisher' },
            @{ Case = 'an unknown key'; Change = @{ storeUrl = 'https://apps.microsoft.com/detail/9WZDNCRFHVN5' }; Fragment = 'storeUrl' })) {
        $values = [ordered]@{}; foreach ($key in $keys) { $values[$key] = $calculator[$key] }
        foreach ($key in $case.Change.Keys) { $values[$key] = $case.Change[$key] }
        $values | ConvertTo-Json | Set-Content -LiteralPath $identityFile
        $refused = Refusal { Get-MsixIdentity -RepositoryRoot $repository }
        Expect "Get-MsixIdentity refuses $($case.Case)" ($refused -clike "*$($case.Fragment)*" -and $refused -like '*identity.json*') $refused
    }
    # Keys are matched exactly (an [ordered] dictionary would fold the two names into one, so the text is written here).
    Set-Content -LiteralPath $identityFile -Value (($calculator | ConvertTo-Json).TrimEnd().TrimEnd('}') + ', "storeID": "9WZDNCRFHVN5" }')
    $refused = Refusal { Get-MsixIdentity -RepositoryRoot $repository }
    Expect 'Get-MsixIdentity refuses a key that differs in case only' ($refused -clike '*storeID*' -and $refused -like '*identity.json*') $refused
    Set-Content -LiteralPath $identityFile -Value '{ "displayName": null }'
    $refused = Refusal { Get-MsixIdentity -RepositoryRoot $repository }
    Expect 'Get-MsixIdentity refuses missing keys' ($refused -like '*identityName*') $refused

    # Resolve-PackageBuild: what build-msix.ps1 packs - the version (VersionPrefix, -Version, or a validation candidate's
    # of D30), the package version, the identity and the file name.
    $null6 | ConvertTo-Json | Set-Content -LiteralPath $identityFile
    $build = Resolve-PackageBuild -RepositoryRoot $repository
    Expect 'Resolve-PackageBuild packs VersionPrefix with the CI test identity' ($build.Version -ceq '0.17.0' -and $build.Package -ceq '0.17.0.0' `
            -and -not $build.Store -and $build.Identity.IsCiTest -and $build.FileName -ceq 'AdMng-0.17.0-win-x64.msix' -and -not $build.ValidationCandidate) ($build | Out-String)
    $build = Resolve-PackageBuild -RepositoryRoot $repository -Version 1.2.3
    Expect 'Resolve-PackageBuild packs the version given' ($build.Package -ceq '1.2.3.0' -and $build.Store -and $build.FileName -ceq 'AdMng-1.2.3-win-x64.msix') ($build | Out-String)
    $build = Resolve-PackageBuild -RepositoryRoot $repository -Version 1.0.65525
    Expect 'Resolve-PackageBuild packs 1.0.65525, below the validation candidates' ($build.Package -ceq '1.0.65525.0') ($build | Out-String)
    $refused = Refusal { Resolve-PackageBuild -RepositoryRoot $repository -Version 1.0.0-rc.1 }
    Expect 'Resolve-PackageBuild refuses a version with a suffix' ($refused -like '*suffix*') $refused
    foreach ($reserved in '1.0.65535', '1.0.65526') {
        $refused = Refusal { Resolve-PackageBuild -RepositoryRoot $repository -Version $reserved }
        Expect "Resolve-PackageBuild refuses $reserved, a validation candidate's version, as a release version (D30)" ($refused -like "*$reserved*validation candidate*D30*") $refused
    }
    $refused = Refusal { Resolve-PackageBuild -RepositoryRoot $repository -ValidationCandidate 1 }
    Expect 'Resolve-PackageBuild builds no validation candidate with the CI test identity' ($refused -like '*Store identity*') $refused
    $calculator | ConvertTo-Json | Set-Content -LiteralPath $identityFile
    $build = Resolve-PackageBuild -RepositoryRoot $repository -ValidationCandidate 1
    Expect 'the first validation candidate is 1.0.65535 with the Store identity (D30)' ($build.Version -ceq '1.0.65535' -and $build.Package -ceq '1.0.65535.0' `
            -and $build.Store -and -not $build.Identity.IsCiTest -and $build.ValidationCandidate -eq 1 `
            -and $build.FileName -ceq 'AdMng-1.0.65535-validation-win-x64.msix') ($build | Out-String)
    $build = Resolve-PackageBuild -RepositoryRoot $repository -ValidationCandidate 10
    Expect 'the tenth validation candidate is 1.0.65526' ($build.Package -ceq '1.0.65526.0' -and $build.FileName -ceq 'AdMng-1.0.65526-validation-win-x64.msix') ($build | Out-String)
    foreach ($attempt in 0, 11, -1) {
        $refused = Refusal { Resolve-PackageBuild -RepositoryRoot $repository -ValidationCandidate $attempt }
        Expect "Resolve-PackageBuild refuses the validation candidate $attempt (1 to 10)" ($refused -like '*1 to 10*') $refused
    }
    $refused = Refusal { Resolve-PackageBuild -RepositoryRoot $repository -ValidationCandidate 1 -Version 1.0.0 }
    Expect 'Resolve-PackageBuild refuses a version beside a validation candidate (it has its own)' ($refused -like '*-Version*') $refused

    # Expand-ManifestTemplate: every placeholder filled, the values escaped for XML.
    $template = '<Package><Identity Name="@IDENTITY_NAME@" Publisher="@PUBLISHER@" Version="@VERSION@" /><DisplayName>@DISPLAY_NAME@</DisplayName><P>@PUBLISHER_DISPLAY_NAME@</P></Package>'
    $values = @{ IdentityName = 'AdMng.CiTest'; Publisher = 'CN=AdMng CI Test'; Version = '0.17.0.0'; DisplayName = 'Sternik AD (CI test)'; PublisherDisplayName = 'Example & "Co" <x>' }
    $filled = Expand-ManifestTemplate -Template $template -Values $values
    Expect 'Expand-ManifestTemplate fills the placeholders and escapes the values' `
        ($filled -ceq '<Package><Identity Name="AdMng.CiTest" Publisher="CN=AdMng CI Test" Version="0.17.0.0" /><DisplayName>Sternik AD (CI test)</DisplayName><P>Example &amp; &quot;Co&quot; &lt;x&gt;</P></Package>') $filled
    Expect 'the filled template is XML with the values' (([xml]$filled).Package.P -ceq 'Example & "Co" <x>')
    $refused = Refusal { Expand-ManifestTemplate -Template ($template + '@OTHER@') -Values $values }
    Expect 'Expand-ManifestTemplate refuses a placeholder it does not know' ($refused -like '*@OTHER@*') $refused
    $refused = Refusal { Expand-ManifestTemplate -Template $template.Replace('@VERSION@', '1.0.0.0') -Values $values }
    Expect 'Expand-ManifestTemplate refuses a template without one of the five' ($refused -like '*@VERSION@*') $refused

    # New-MakeAppxMapping: the mapping file of makeappx (source and package path of each file, quoted).
    $mapping = New-MakeAppxMapping -Files @(
        [pscustomobject]@{ Source = 'C:\publish\AdMng.exe'; Target = 'AdMng.exe' },
        [pscustomobject]@{ Source = 'C:\repo\packaging\msix\Assets\StoreLogo.scale-100.png'; Target = 'Assets\StoreLogo.scale-100.png' })
    Expect 'New-MakeAppxMapping writes [Files] and one quoted pair per file' `
        ($mapping -ceq "[Files]`n`"C:\publish\AdMng.exe`" `"AdMng.exe`"`n`"C:\repo\packaging\msix\Assets\StoreLogo.scale-100.png`" `"Assets\StoreLogo.scale-100.png`"`n") $mapping
    $refused = Refusal { New-MakeAppxMapping -Files @([pscustomobject]@{ Source = 'C:\a"b'; Target = 'x' }) }
    Expect 'New-MakeAppxMapping refuses a quote in a path' ($refused -like '*quote*') $refused
    $refused = Refusal { New-MakeAppxMapping -Files @([pscustomobject]@{ Source = 'C:\a'; Target = 'x' }, [pscustomobject]@{ Source = 'C:\b'; Target = 'X' }) }
    Expect 'New-MakeAppxMapping refuses a package path twice' ($refused -like '*twice*') $refused

    # Compare-PackageFiles: the installed files against the packed ones; what makeappx and signtool add is apart.
    $expected = 'AdMng.exe', 'LICENSE', 'AppxManifest.xml', 'resources.pri', 'Assets\StoreLogo.scale-100.png'
    $present = 'AdMng.exe', 'LICENSE', 'AppxManifest.xml', 'resources.pri', 'Assets\StoreLogo.scale-100.png', 'AppxBlockMap.xml',
        'AppxSignature.p7x', 'AppxMetadata\CodeIntegrity.cat'
    $same = Compare-PackageFiles -Expected $expected -Present $present
    Expect 'Compare-PackageFiles: the packed files and what makeappx and signtool add' (-not $same.Missing -and -not $same.Extra `
            -and ($same.Added -join ',') -ceq 'AppxBlockMap.xml,AppxSignature.p7x,AppxMetadata\CodeIntegrity.cat') ($same | Out-String)
    $other = Compare-PackageFiles -Expected $expected -Present (@($present | Where-Object { $_ -ne 'LICENSE' }) + 'notes.txt')
    Expect 'Compare-PackageFiles names a missing and an extra file' (($other.Missing -join ',') -ceq 'LICENSE' -and ($other.Extra -join ',') -ceq 'notes.txt') ($other | Out-String)
    $noManifest = Compare-PackageFiles -Expected $expected -Present @($present | Where-Object { $_ -ne 'AppxManifest.xml' })
    Expect 'Compare-PackageFiles misses the manifest like any packed file' (($noManifest.Missing -join ',') -ceq 'AppxManifest.xml') ($noManifest | Out-String)

    # Invoke-BoundedProcess: how the install test starts the packaged program through its alias (D8) - its output and
    # exit code, and a bound after which it is stopped. The child is this PowerShell with a script (pwsh, or dotnet with
    # pwsh.dll where PowerShell runs as a .NET tool).
    $shell = [Environment]::ProcessPath
    $shellArguments = @(if ([IO.Path]::GetFileNameWithoutExtension($shell) -eq 'dotnet') { Join-Path $PSHOME 'pwsh.dll' }) + '-NoProfile', '-File'
    $child = Join-Path (New-Item -ItemType Directory -Path (Join-Path $work 'with space')) 'child.ps1'
    Set-Content -LiteralPath $child -Value @'
[Console]::Out.WriteLine("out " + (($args | ForEach-Object { "[$_]" }) -join '|'))
[Console]::Error.WriteLine("err")
exit 3
'@
    $streams = @{ WorkingDirectory = $work; StandardOutput = (Join-Path $work 'child-out.txt'); StandardError = (Join-Path $work 'child-err.txt') }
    # Backslashes before a quote are doubled, those elsewhere stay: a\"b arrives as a\"b, not as a\b.
    $ran = Invoke-BoundedProcess -File $shell -Arguments ($shellArguments + $child + 'x' + 'two words' + 'say "hi"' + 'C:\dir with space\' + 'a\"b' + 'C:\x\"y z') -TimeoutSeconds 120 @streams
    Expect 'Invoke-BoundedProcess gives the exit code and the output (standard output, then standard error)' `
        (-not $ran.TimedOut -and $ran.ExitCode -eq 3 -and $ran.ProcessId -gt 0 `
            -and $ran.Output -ceq "out [x]|[two words]|[say `"hi`"]|[C:\dir with space\]|[a\`"b]|[C:\x\`"y z]$([Environment]::NewLine)err") ($ran | Out-String)
    $marker = Join-Path $work 'child-marker.txt'
    Set-Content -LiteralPath $child -Value "Start-Sleep -Seconds 3; Set-Content -LiteralPath '$marker' -Value late"
    $stopped = Invoke-BoundedProcess -File $shell -Arguments ($shellArguments + $child) -TimeoutSeconds 1 @streams
    Start-Sleep -Seconds 8
    Expect 'Invoke-BoundedProcess stops a program that runs longer than its bound' `
        ($stopped.TimedOut -and $null -eq $stopped.ExitCode -and $stopped.Seconds -lt 30 -and -not (Test-Path -LiteralPath $marker)) ($stopped | Out-String)

    # Invoke-Tool: a tool that ends while a process it started still holds its output pipes (inherited, as a child
    # process inherits them) is not waited for beyond a short bound - its exit code counts, and what it wrote before it
    # ended is printed (on the runner, run 48014718894, the line 'started' had been lost with the rest).
    Set-Content -LiteralPath $child -Value @'
$info = [Diagnostics.ProcessStartInfo]::new([Environment]::ProcessPath)
if ([IO.Path]::GetFileNameWithoutExtension([Environment]::ProcessPath) -eq 'dotnet') { $info.ArgumentList.Add((Join-Path $PSHOME 'pwsh.dll')) }
foreach ($argument in '-NoProfile', '-Command', 'Start-Sleep -Seconds 20') { $info.ArgumentList.Add($argument) }
$info.UseShellExecute = $false
$null = [Diagnostics.Process]::Start($info)
[Console]::Out.WriteLine('started')
exit 0
'@
    $toolClock = [Diagnostics.Stopwatch]::StartNew()
    $tool = Invoke-Tool -File $shell -Arguments ($shellArguments + $child) -TimeoutSeconds 60
    $toolSeconds = $toolClock.Elapsed.TotalSeconds
    Expect 'Invoke-Tool returns the exit code of a tool whose child process holds its output, without waiting for that child' `
        ($tool.ExitCode -eq 0 -and -not $tool.Complete -and $toolSeconds -lt 15) "exit code $($tool.ExitCode) after $([math]::Round($toolSeconds, 1)) s"
    Expect 'Invoke-Tool prints what such a tool wrote before it ended' `
        ($tool.Output -cmatch '(?m)^started\r?$') "output '$($tool.Output)'"
    # The other paths of its line-by-line reading: the exit code of a failing tool, every line of both streams in order
    # (standard output first) also when there is more than a pipe holds (80 KB on standard output), and the bound.
    Set-Content -LiteralPath $child -Value @'
[Console]::Out.WriteLine('out')
[Console]::Error.WriteLine('err')
exit 3
'@
    $failing = Refusal { Invoke-Tool -File $shell -Arguments ($shellArguments + $child) -TimeoutSeconds 60 }
    Expect 'Invoke-Tool fails on an exit code other than 0' ($failing -like '*failed with exit code 3*') $failing
    $allowed = Invoke-Tool -File $shell -Arguments ($shellArguments + $child) -TimeoutSeconds 60 -AllowFailure
    Expect 'Invoke-Tool -AllowFailure returns the exit code and the output' `
        ($allowed.ExitCode -eq 3 -and $allowed.Complete -and $allowed.Output -ceq "out$([Environment]::NewLine)err") ($allowed | Out-String)
    Set-Content -LiteralPath $child -Value @'
foreach ($n in 1..80) { [Console]::Out.WriteLine(('{0:D2}' -f $n) + ('x' * 998)) }
[Console]::Error.WriteLine('warning')
'@
    $long = Invoke-Tool -File $shell -Arguments ($shellArguments + $child) -TimeoutSeconds 60
    $expectedOutput = ((1..80 | ForEach-Object { ('{0:D2}' -f $_) + ('x' * 998) }) + 'warning') -join [Environment]::NewLine
    Expect 'Invoke-Tool keeps every line of both streams in order, standard output first' `
        ($long.ExitCode -eq 0 -and $long.Complete -and $long.Output -ceq $expectedOutput) `
        "exit code $($long.ExitCode), complete $($long.Complete), $(@($long.Output -split '\r?\n').Count) lines"
    # A tool that writes UTF-16 (makepri does; makeappx, signtool and the kit write 8-bit text): read with the default
    # encoding, every other character is a NUL (CI run 48029096677 showed makepri's lines so); -ToolEncoding reads it.
    Set-Content -LiteralPath $child -Value @'
$bytes = [Text.Encoding]::Unicode.GetBytes("Index Pass Completed.`r`nResource Map Name: Zażółć gęślą`r`n")
$stream = [Console]::OpenStandardOutput()
$stream.Write($bytes, 0, $bytes.Length)
$stream.Flush()
'@
    $wide = Invoke-Tool -File $shell -Arguments ($shellArguments + $child) -TimeoutSeconds 60
    Expect 'Invoke-Tool reads UTF-16 output with the default encoding as text with NULs (what -ToolEncoding is for)' `
        ($wide.Output.Contains([char]0)) "output '$($wide.Output)'"
    $wide = Refusal { (Invoke-Tool -File $shell -Arguments ($shellArguments + $child) -TimeoutSeconds 60 -ToolEncoding ([Text.Encoding]::Unicode)).Output }
    Expect 'Invoke-Tool -ToolEncoding Unicode reads a tool that writes UTF-16' `
        ($wide -ceq "accepted as Index Pass Completed.$([Environment]::NewLine)Resource Map Name: Zażółć gęślą") "output '$wide'"
    # build-msix.ps1 passes it to every makepri call: without it only a CI log would show the NULs again, and no other
    # case would fail. The script's syntax tree is read, so a call written over several lines counts as well.
    $tokens = $parseErrors = $null
    $script = [Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'build-msix.ps1'), [ref]$tokens, [ref]$parseErrors)
    $makepriCalls = @($script.FindAll({
                param($node)
                $node -is [Management.Automation.Language.CommandAst] -and $node.GetCommandName() -eq 'Invoke-Tool' -and
                @($node.CommandElements | Where-Object { $_ -is [Management.Automation.Language.VariableExpressionAst] -and $_.VariablePath.UserPath -eq 'makepri' }).Count -gt 0
            }, $true))
    $unread = @($makepriCalls | Where-Object {
            -not @($_.CommandElements | Where-Object { $_ -is [Management.Automation.Language.CommandParameterAst] -and $_.ParameterName -eq 'ToolEncoding' }).Count
        })
    Expect 'build-msix.ps1 reads every makepri call with -ToolEncoding (makepri writes UTF-16)' `
        (-not $parseErrors -and $makepriCalls.Count -gt 0 -and -not $unread) `
        "$($makepriCalls.Count) makepri calls, without -ToolEncoding: $(($unread | ForEach-Object { "line $($_.Extent.StartLineNumber)" }) -join ', ')"
    # Both scripts need PowerShell 7 (Invoke-Tool uses ProcessStartInfo.ArgumentList, which .NET Framework lacks): the
    # Windows PowerShell 5.1 that Windows ships must refuse them at once, not at the first makepri call (section 9 step 5).
    foreach ($name in 'build-msix.ps1', 'test-msix-install.ps1') {
        $tokens = $parseErrors = $null
        $scriptAst = [Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot $name), [ref]$tokens, [ref]$parseErrors)
        $requirements = $scriptAst.ScriptRequirements
        Expect "$name requires PowerShell 7.2 or later (#Requires -Version)" `
            (-not $parseErrors -and $requirements -and $requirements.RequiredPSVersion -ge [version]'7.2') `
            "$(if ($requirements) { $requirements.RequiredPSVersion } else { 'no #Requires' })"
        # ... and keeps its comment-based help: a #Requires line directly above the <# #> block makes PowerShell's help
        # parser take both as one comment, and Get-Help shows only the syntax - no synopsis and no example, although
        # section 9 step 5 sends the owner to the example of build-msix.ps1 (MV review round 3).
        $help = $scriptAst.GetHelpContent()
        Expect "$name keeps its comment-based help (Get-Help shows its synopsis and its examples)" `
            ($help -and "$($help.Synopsis)".Trim() -and $help.Examples.Count -gt 0) `
            "$(if ($help) { "synopsis '$("$($help.Synopsis)".Trim())', $($help.Examples.Count) examples" } else { 'no help (GetHelpContent() is null)' })"
    }
    Set-Content -LiteralPath $child -Value "[Console]::Out.WriteLine('waiting'); Start-Sleep -Seconds 3; Set-Content -LiteralPath '$marker' -Value late"
    Remove-Item -LiteralPath $marker -ErrorAction SilentlyContinue
    $toolClock.Restart()
    $bounded = Refusal { Invoke-Tool -File $shell -Arguments ($shellArguments + $child) -TimeoutSeconds 1 }
    $toolSeconds = $toolClock.Elapsed.TotalSeconds
    Start-Sleep -Seconds 5
    Expect 'Invoke-Tool stops a tool that runs longer than its bound' `
        ($bounded -like '*did not end within 1 s*' -and $toolSeconds -lt 10 -and -not (Test-Path -LiteralPath $marker)) `
        "$bounded after $([math]::Round($toolSeconds, 1)) s"

    # The AppData matrix of probe P3 (docs/dev/microsoft-store.md D14, M3): the probe's appdata lines, where each file it
    # wrote is found from outside the package - in the real folder, in the package's folders, in both or nowhere -, the
    # outcome of Q8's rule (O1, O2, O3) and the listing of a folder.
    $report = "smoke test: package x`r`nappdata`tseed`tC:\a\AdMng-smoke-1\settings.json`tabc`t\\?\C:\a\AdMng-smoke-1\settings.json`r`n" +
        "appdata`tb`tC:\a\AdMng-smoke-1\correspondence\journal.txt`tdef`t-`nappdata`tbroken line`nSMOKE TEST PASSED"
    $lines = @(Read-AppDataReport -Text $report)
    Expect 'Read-AppDataReport takes the appdata lines and nothing else' `
        ($lines.Count -eq 2 -and $lines[0].Operation -ceq 'seed' -and $lines[0].Path -ceq 'C:\a\AdMng-smoke-1\settings.json' -and $lines[0].Sha256 -ceq 'abc' `
            -and $lines[0].FinalPath -ceq '\\?\C:\a\AdMng-smoke-1\settings.json' -and $lines[1].Operation -ceq 'b' -and $lines[1].FinalPath -ceq '-') `
        ($lines | ForEach-Object { "$($_.Operation)|$($_.Path)|$($_.Sha256)|$($_.FinalPath)" })
    Expect 'Read-AppDataReport of a text without appdata lines is empty' (@(Read-AppDataReport -Text "SMOKE TEST PASSED").Count -eq 0)

    $roaming = New-Item -ItemType Directory -Path (Join-Path $work 'Roaming')
    $packages = New-Item -ItemType Directory -Path (Join-Path $work 'Packages/AdMng.CiTest_k1agkkzm36n6t')
    $seededFolder = New-Item -ItemType Directory -Path (Join-Path $roaming 'AdMng-smoke-1')
    $private = New-Item -ItemType Directory -Path (Join-Path $packages 'LocalCache/Roaming/AdMng-smoke-1') -Force
    function Write-Probe([string]$Path, [string]$Text) {
        New-Item -ItemType Directory -Path (Split-Path -Parent $Path) -Force | Out-Null
        [IO.File]::WriteAllText($Path, $Text)
        (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
    }
    function Hash-Of([string]$Text) { [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($Text))).ToLowerInvariant() }
    $settings, $journal, $key, $image, $new = 'settings.json', 'journal.txt', 'journal.key', 'abc.png', 'new.txt' | ForEach-Object { Join-Path $seededFolder $_ }
    $seed = @(
        [pscustomobject]@{ Operation = 'seed'; Path = $settings; Sha256 = (Write-Probe $settings 'seed settings'); FinalPath = '-' }
        [pscustomobject]@{ Operation = 'seed'; Path = $journal; Sha256 = (Write-Probe $journal 'seed journal'); FinalPath = '-' }
        [pscustomobject]@{ Operation = 'seed'; Path = $key; Sha256 = (Write-Probe $key 'seed key'); FinalPath = '-' }
    )
    # c reached the real file; b went to the private copy (the real file keeps the seed); the key was only read; the image
    # is in both places; the new file is nowhere; a read the seed, and another read found other bytes.
    $probe = @(
        [pscustomobject]@{ Operation = 'a'; Path = $settings; Sha256 = $seed[0].Sha256; FinalPath = '-' }
        [pscustomobject]@{ Operation = 'a'; Path = $journal; Sha256 = (Hash-Of 'what else'); FinalPath = '-' }
        [pscustomobject]@{ Operation = 'c'; Path = $settings; Sha256 = (Write-Probe $settings 'probe settings'); FinalPath = '-' }
        [pscustomobject]@{ Operation = 'b'; Path = $journal; Sha256 = (Write-Probe (Join-Path $private 'journal.txt') 'probe journal'); FinalPath = '-' }
        [pscustomobject]@{ Operation = 'b'; Path = $key; Sha256 = $seed[2].Sha256; FinalPath = '-' }
        [pscustomobject]@{ Operation = 'd'; Path = $image; Sha256 = (Write-Probe $image 'image'); FinalPath = '-' }
        [pscustomobject]@{ Operation = 'e'; Path = $new; Sha256 = (Hash-Of 'lost'); FinalPath = '-' }
    )
    $null = Write-Probe (Join-Path $private 'abc.png') 'image'
    # The same name and bytes in the private copy of another probe folder (the fresh one) belong to that folder's file,
    # not to this one (CI run 48135339715 counted them as copies of d, g and a lock file of a, and so gave O2 for O1).
    $null = Write-Probe (Join-Path $packages 'LocalCache/Roaming/AdMng-smoke-fresh-1/settings.json') 'probe settings'
    $null = Write-Probe (Join-Path $packages 'LocalCache/Roaming/AdMng-smoke-fresh-1/new.txt') 'lost'
    $outcome = @(Get-AppDataOutcome -File $probe -Seed $seed -PackageFolder $packages)
    $by = @{}; foreach ($row in $outcome) { $by["$($row.Operation) $(Split-Path -Leaf $row.Path)"] = $row }
    Expect 'Get-AppDataOutcome: a read of the seed''s bytes' ($by['a settings.json'].Outcome -ceq 'read the seed') $by['a settings.json'].Outcome
    Expect 'Get-AppDataOutcome: a read of other bytes than the seed''s' ($by['a journal.txt'].Outcome -ceq 'read other bytes') $by['a journal.txt'].Outcome
    Expect 'Get-AppDataOutcome: a write that reached the real file' `
        ($by['c settings.json'].Outcome -ceq 'real' -and $by['c settings.json'].Real -ceq 'the probe''s bytes' -and $by['c settings.json'].Private.Count -eq 0) `
        "$($by['c settings.json'].Outcome) / $($by['c settings.json'].Real)"
    Expect 'Get-AppDataOutcome: a write found only in the package''s folder, the real file still the seed''s' `
        ($by['b journal.txt'].Outcome -ceq 'private' -and $by['b journal.txt'].Real -ceq 'the seed''s bytes' -and ($by['b journal.txt'].Private -join ',') -ceq (Join-Path 'LocalCache/Roaming/AdMng-smoke-1' 'journal.txt')) `
        "$($by['b journal.txt'].Outcome) / $($by['b journal.txt'].Real) / $($by['b journal.txt'].Private -join ',')"
    Expect 'Get-AppDataOutcome: a file the probe only read is unchanged and no write' `
        ($by['b journal.key'].Outcome -ceq 'unchanged' -and -not $by['b journal.key'].Written) $by['b journal.key'].Outcome
    Expect 'Get-AppDataOutcome: a write found in both places' ($by['d abc.png'].Outcome -ceq 'both' -and $by['d abc.png'].Written) $by['d abc.png'].Outcome
    Expect 'Get-AppDataOutcome: a write found nowhere is lost' ($by['e new.txt'].Outcome -ceq 'lost' -and $by['e new.txt'].Real -ceq 'missing') $by['e new.txt'].Outcome
    $inside = Join-Path $packages 'LocalState/AdMng-smoke-1/settings.json'
    $own = @(Get-AppDataOutcome -File @([pscustomobject]@{ Operation = 'g'; Path = $inside; Sha256 = (Write-Probe $inside 'local state'); FinalPath = '-' }) -Seed @() -PackageFolder $packages)
    Expect 'Get-AppDataOutcome: a file in the package''s own folder by its real path is real, not its own private copy' `
        ($own[0].Outcome -ceq 'real' -and $own[0].Private.Count -eq 0) "$($own[0].Outcome) $($own[0].Private -join ',')"

    # A probe file that is itself named AdMng-smoke-… (P4's temp file, P6's parent files): its path from that part on is
    # one name (CI run 48141573388 stopped here under strict mode: a one-element tail had become a string).
    $tempFile = Join-Path $work 'Temp/AdMng-smoke-visible-1.txt'
    $redirected = Join-Path $packages 'LocalCache/Local/AdMng-smoke-child-1.txt'
    $loose = @(Get-AppDataOutcome -PackageFolder $packages -Seed @() -File @(
            [pscustomobject]@{ Operation = 'P4'; Path = $tempFile; Sha256 = (Write-Probe $tempFile 'temp'); FinalPath = '-' }
            [pscustomobject]@{ Operation = 'P6'; Path = (Join-Path $work 'Local/AdMng-smoke-child-1.txt'); Sha256 = (Write-Probe $redirected 'parent'); FinalPath = '-' }))
    $looseText = ($loose | ForEach-Object { "$($_.Operation) $($_.Outcome) $($_.Private -join ',')" }) -join '; '
    Expect 'Get-AppDataOutcome: a probe file named AdMng-smoke-… itself, real and private' `
        ($looseText -ceq "P4 real ; P6 private $(Join-Path 'LocalCache/Local' 'AdMng-smoke-child-1.txt')") $looseText
    Remove-Item -LiteralPath $redirected

    function Row([string]$Operation, [string]$Outcome) { [pscustomobject]@{ Operation = $Operation; Outcome = $Outcome; Written = $Outcome -cne 'unchanged' } }
    foreach ($case in @(
            @('O3', @((Row b real), (Row b unchanged), (Row c real), (Row d real), (Row e real), (Row f real), (Row f real), (Row g real), (Row P4 private))),
            @('O1', @((Row b real), (Row c real), (Row d real), (Row e real), (Row f private), (Row f private))),
            @('O2', @((Row b real), (Row c private), (Row d private), (Row e real), (Row f private))),
            @('O2', @((Row b both), (Row c real), (Row d real), (Row e real), (Row f real))),
            @('other', @((Row b private), (Row c private), (Row d private), (Row e private), (Row f private))),
            @('other', @((Row b real), (Row c real), (Row d real), (Row e real), (Row f lost))),
            @('none', @((Row a 'read the seed'))))) {
        $verdict = Get-AppDataVerdict -Outcome $case[1]
        Expect "Get-AppDataVerdict: $($case[0]) for $(($case[1] | ForEach-Object { "$($_.Operation) $($_.Outcome)" }) -join ', ')" ($verdict.Verdict -ceq $case[0]) "$($verdict.Verdict): $($verdict.Text)"
    }

    $table = @(Format-AppDataMatrix -Outcome $outcome -Root ([ordered]@{ '<seeded>' = [string]$seededFolder; '<packages>' = [string]$packages }))
    Expect 'Format-AppDataMatrix writes one line per file with its root and outcome' `
        ($table.Count -eq $outcome.Count + 1 -and ($table -match '^\s*b\s+<seeded>[\\/]journal\.txt\s+private\b').Count -eq 1 -and ($table -match '^\s*e\s+<seeded>[\\/]new\.txt\s+lost\b').Count -eq 1) `
        ($table -join ' | ')

    $listing = @(Get-FolderListing -Folder $packages)
    Expect 'Get-FolderListing lists every file under the folder with its size, by relative path' `
        (($listing -join ',') -ceq ((@('LocalCache/Roaming/AdMng-smoke-1/abc.png (5 bytes)', 'LocalCache/Roaming/AdMng-smoke-1/journal.txt (13 bytes)',
                        'LocalCache/Roaming/AdMng-smoke-fresh-1/new.txt (4 bytes)', 'LocalCache/Roaming/AdMng-smoke-fresh-1/settings.json (14 bytes)',
                        'LocalState/AdMng-smoke-1/settings.json (11 bytes)') | ForEach-Object { $_.Replace('/', [IO.Path]::DirectorySeparatorChar) }) -join ',')) `
        ($listing -join ',')
    Expect 'Get-FolderListing of a folder that does not exist is empty' (@(Get-FolderListing -Folder (Join-Path $work 'gone')).Count -eq 0)
}
finally {
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}

foreach ($failure in $script:failures) { "  FAILED: $failure" }
"AdMng.Packaging tests: $($script:cases - $script:failures.Count) of $($script:cases) cases passed"
exit ([int]($script:failures.Count -gt 0))
