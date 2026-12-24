param(
    [Parameter(Mandatory)][string]$Platform,
    [Parameter(Mandatory)][string]$Path
)

$ErrorActionPreference = 'Stop'
"## Windows tests ($Platform)" | Add-Content $env:GITHUB_STEP_SUMMARY
if (!(Test-Path -LiteralPath $Path)) {
    'No TRX report was produced. See **Run tests** for the test runner output.' | Add-Content $env:GITHUB_STEP_SUMMARY
    throw 'Missing test report.'
}

$run = ([xml](Get-Content -Raw -LiteralPath $Path)).TestRun
$results = @($run.Results.UnitTestResult | Where-Object { $_.outcome })
# VSTest can report zero skipped tests in Counters even with NotExecuted results.
$groups = [ordered]@{
    Failed  = @($results | Where-Object outcome -notin 'Passed', 'NotExecuted')
    Skipped = @($results | Where-Object outcome -eq 'NotExecuted')
    Passed  = @($results | Where-Object outcome -eq 'Passed')
}

@(
    ''
    '| Total | Passed | Failed | Skipped |'
    '| ---: | ---: | ---: | ---: |'
    "| $($results.Count) | $($groups.Passed.Count) | $($groups.Failed.Count) | $($groups.Skipped.Count) |"
    ''
) | Add-Content $env:GITHUB_STEP_SUMMARY

if (!$results.Count) { throw 'No tests were discovered.' }

# Bound large assertion diffs and stack traces to fit the GitHub summary limit.
foreach ($group in $groups.Keys) {
    $items = $groups[$group]
    if (!$items.Count) { continue }
    $expanded = if ($group -eq 'Failed') { ' open' } else { '' }
    $lines = foreach ($item in $items | Sort-Object testName) {
        $item.testName
        if ($item.Output.ErrorInfo) {
            $item.Output.ErrorInfo.Message
            $item.Output.ErrorInfo.StackTrace
            ''
        } elseif ($group -ne 'Passed' -and $item.Output.StdOut) {
            $item.Output.StdOut
        }
    }
    $text = [Net.WebUtility]::HtmlEncode($lines -join "`n")
    if ($text.Length -gt 100000) { $text = $text.Substring(0, 100000) + "`n… See Run tests for the full output." }
    @(
        "<details$expanded><summary>$group ($($items.Count))</summary>"
        ''
        "<pre>$text</pre>"
        '</details>'
        ''
    ) | Add-Content $env:GITHUB_STEP_SUMMARY
}
