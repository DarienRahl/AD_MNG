<#
.SYNOPSIS
    Prints the thirty slowest tests of the trx files under TestResults, and how long each test assembly ran (CI).
.DESCRIPTION
    A test that waits for its own timeout shows up here. A test step that ran out of time may have written no trx file,
    and its tests are then missing from the count.
#>
$runs = foreach ($file in Get-ChildItem TestResults -Filter *.trx -Recurse -ErrorAction SilentlyContinue) {
  # -LiteralPath: a second run of one assembly is named "...net10.0[1].trx", and in -Path the brackets are a wildcard.
  [xml]$trx = Get-Content -LiteralPath $file.FullName
  $tests = @(foreach ($result in $trx.GetElementsByTagName('UnitTestResult')) {
    [pscustomobject]@{ Seconds = [TimeSpan]::Parse($result.duration).TotalSeconds; Outcome = $result.outcome; Test = $result.testName }
  })
  $method = @($trx.GetElementsByTagName('TestMethod'))[0]
  $times = @($trx.GetElementsByTagName('Times'))[0]
  [pscustomobject]@{
    Assembly = if ($method) { [IO.Path]::GetFileNameWithoutExtension($method.codeBase) } else { $file.Name }
    Seconds = if ($times) { ([DateTimeOffset]::Parse($times.finish) - [DateTimeOffset]::Parse($times.start)).TotalSeconds } else { $null }
    Tests = $tests
  }
}
$rows = @($runs | ForEach-Object { $_.Tests })
"{0} tests, {1:N0} s in all" -f $rows.Count, (($rows | Measure-Object Seconds -Sum).Sum)
$runs | Sort-Object Seconds -Descending | ForEach-Object { '{0,8:N0} s  {1,6} tests  {2}' -f $_.Seconds, $_.Tests.Count, $_.Assembly }
$rows | Sort-Object Seconds -Descending | Select-Object -First 30 | ForEach-Object { '{0,8:N1} s  {1,-9} {2}' -f $_.Seconds, $_.Outcome, $_.Test }
