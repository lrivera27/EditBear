# Only invoke for a trusted, restored project. The SDK process supplies the exit status.
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$OutputEncoding = [Text.UTF8Encoding]::new($false)
$operation = 'test'
$options = [Collections.Generic.List[object]]::new([object[]]$args)
# PowerShell can split -m:4 into '-m' or '-m:' and a separate count. MSBuild needs one argument.
for ($index = 0; $index + 1 -lt $options.Count; $index++) {
    if ($options[$index] -cin '-m', '-m:' -and $options[$index + 1] -cmatch '\A[0-9]+\z') {
        $options[$index] = '-m:' + $options[$index + 1]
        $options.RemoveAt($index + 1)
    }
}

if ($options.Count -gt 0 -and $options[0] -ceq '--build-only') {
    $operation = 'build'
    # The normal logger starts before compilation. Minimal output can arrive only after the build.
    $options[0] = '-v:n'
}

$dll = [IO.Path]::Combine($PSScriptRoot, 'EditBear.dll')
$exe = [IO.Path]::Combine($PSScriptRoot, 'EditBear.exe')
if ([IO.File]::Exists($dll)) {
    $runner = 'dotnet'
    $report = @($dll, 'diagnostics', "--$operation")
} elseif ([IO.File]::Exists($exe)) {
    $runner = $exe
    $report = @('diagnostics', "--$operation")
} else {
    [Console]::Error.WriteLine('Run test.ps1 beside the built EditBear.dll or EditBear.exe.')
    exit 1
}

# Start the reporter on the first output line so its startup overlaps the build and tests.
$stream = { & $runner @report }.GetSteppablePipeline()
$batchSize = 128
$lines = 0
$batch = $null
try {
    & {
        dotnet $operation --no-restore --nologo --tl:off @args 2>&1
        "dotnet $operation exit code $LASTEXITCODE"
    } @options | . {
        process {
            if ($lines -eq 0) {
                $stream.Begin($true)
            }
            $lines++
            if ($lines -le $batchSize) {
                $stream.Process($_)
                return
            }

            # Amortize the native pipeline cost on long logs. Preserve line boundaries and the final status.
            if ($null -eq $batch) {
                $batch = [Collections.Generic.List[string]]::new($batchSize)
            }
            $batch.Add([string]$_)
            if ($batch.Count -eq $batchSize) {
                $stream.Process([string]::Join("`n", $batch))
                $batch.Clear()
            }
        }
    }
    if ($null -ne $batch -and $batch.Count -gt 0) {
        $stream.Process([string]::Join("`n", $batch))
    }
    $stream.End()
    exit $LASTEXITCODE
} finally {
    $stream.Dispose()
}
