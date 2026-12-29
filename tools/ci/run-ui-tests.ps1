<#
.SYNOPSIS
    Runs one of the two shards of the WPF UI tests (CI job "ui-tests" of ci.yml and release.yml).
.DESCRIPTION
    The UI tests take 23 to 87 minutes on one runner, so they run on two, each with its own desktop (the focus and keyboard
    tests cannot share one). Shard 1 takes the tests whose class or folder, after "AdMng.App.UiTests.", starts with one of
    the letters below; shard 2 takes every other test, so a new test is never left out. Move a letter between the lists
    when the shards' times drift apart (the console log names the time of every test). The project must be built already.
#>
param(
    [Parameter(Mandatory)][ValidateSet(1, 2)][int]$Shard,
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$letters = 'A', 'B', 'C', 'F', 'G', 'H', 'L', 'U', 'W'
$prefix = 'AdMng.App.UiTests.'
if ($Shard -eq 1) {
    $filter = ($letters | ForEach-Object { "FullyQualifiedName~$prefix$_" }) -join '|'
}
else {
    $filter = ($letters | ForEach-Object { "FullyQualifiedName!~$prefix$_" }) -join '&'
}

"Shard ${Shard}: $filter"
# A filter that matches nothing would otherwise pass: TreatNoTestsAsError.
dotnet test tests/AdMng.App.UiTests -c $Configuration --no-build --filter $filter --logger 'trx' --results-directory TestResults `
    --logger 'console;verbosity=normal' -- RunConfiguration.TreatNoTestsAsError=true
exit $LASTEXITCODE
