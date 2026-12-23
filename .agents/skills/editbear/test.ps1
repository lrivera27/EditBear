# Only invoke for a trusted, restored project. The test process supplies the exit status.
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$dll = Join-Path $PSScriptRoot 'EditBear.dll'
$exe = Join-Path $PSScriptRoot 'EditBear.exe'
if (Test-Path -LiteralPath $dll -PathType Leaf) {
    $runner = 'dotnet'
    $report = @($dll, 'diagnostics', '--test')
} elseif (Test-Path -LiteralPath $exe -PathType Leaf) {
    $runner = $exe
    $report = @('diagnostics', '--test')
} else {
    throw 'Run test.ps1 beside the built EditBear.dll or EditBear.exe.'
}

& {
    dotnet test --no-restore --nologo --tl:off @args 2>&1
    "dotnet test exit code $LASTEXITCODE"
} @args | & $runner @report
exit $LASTEXITCODE
