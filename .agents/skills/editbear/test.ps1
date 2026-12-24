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

# PowerShell 7 can forward complete lines in blocks without creating an object for every SDK message.
# Keep shell resolution for functions, aliases, wrappers and older PowerShell versions
$command = $null
if ($operation -eq 'build' -and $PSVersionTable.PSVersion.Major -ge 7) {
    $command = $ExecutionContext.SessionState.InvokeCommand.GetCommand('dotnet', [Management.Automation.CommandTypes]::All)
}

if ($command -is [Management.Automation.ApplicationInfo] -and (!$IsWindows -or $command.Path.EndsWith('.exe', [StringComparison]::OrdinalIgnoreCase))) {
    function New-EditBearBuildProcessInfo($name, $arguments) {
        $info = [Diagnostics.ProcessStartInfo]::new()
        $info.FileName = $name
        $info.WorkingDirectory = $PWD.ProviderPath
        $info.UseShellExecute = $false
        $info.CreateNoWindow = $true
        $info.RedirectStandardOutput = $true
        $info.StandardOutputEncoding = $OutputEncoding
        foreach ($arg in $arguments) {
            $info.ArgumentList.Add($arg)
        }
        return $info
    }

    $sdkArgs = @('build', '--no-restore', '--nologo', '--tl:off') + $options.ToArray()
    $sdk = New-EditBearBuildProcessInfo $command.Path $sdkArgs
    $sdk.RedirectStandardError = $true
    $sdk.StandardErrorEncoding = $OutputEncoding
    $process = [Diagnostics.Process]::Start($sdk)
    $reporter = $null
    try {
        if ($runner -eq 'dotnet') { $runner = $command.Path }
        $sink = New-EditBearBuildProcessInfo $runner $report
        $sink.RedirectStandardInput = $true
        $sink.StandardInputEncoding = $OutputEncoding
        $reporter = [Diagnostics.Process]::Start($sink)
        $response = $reporter.StandardOutput.ReadToEndAsync()
        $inputStream = $reporter.StandardInput
        $inputStream.AutoFlush = $false

        # Drain both channels without interleaving fragments of two different messages
        $width = 8192
        $channels = [Collections.Generic.List[object]]::new()
        $pending = [Collections.Generic.List[Threading.Tasks.Task]]::new()
        foreach ($reader in $process.StandardOutput, $process.StandardError) {
            $buffer = [char[]]::new($width)
            $channels.Add(@{ Stream = $reader; Buffer = $buffer; Tail = [Text.StringBuilder]::new() })
            $pending.Add($reader.ReadBlockAsync($buffer, 0, $width))
        }
        while ($pending.Count -gt 0) {
            $index = [Threading.Tasks.Task]::WaitAny($pending.ToArray())
            $length = $pending[$index].GetAwaiter().GetResult()
            $channel = $channels[$index]
            if ($length -eq 0) {
                $inputStream.WriteLine($channel.Tail.ToString())
                $pending.RemoveAt($index)
                $channels.RemoveAt($index)
                continue
            }

            $buffer = $channel.Buffer
            $end = [Array]::LastIndexOf($buffer, [char]10, $length - 1, $length) + 1
            if ($end -gt 0) {
                $inputStream.Write($channel.Tail.ToString())
                $null = $channel.Tail.Clear()
                $inputStream.Write($buffer, 0, $end)
            }
            $null = $channel.Tail.Append($buffer, $end, $length - $end)
            $pending[$index] = $channel.Stream.ReadBlockAsync($buffer, 0, $width)
        }
        $process.WaitForExit()
        $inputStream.WriteLine("dotnet $operation exit code $($process.ExitCode)")
        $inputStream.Close()
        $reporter.WaitForExit()
        $response.GetAwaiter().GetResult().TrimEnd() -split '\r?\n'
        exit $reporter.ExitCode
    } finally {
        if ($null -ne $reporter) { $reporter.Dispose() }
        $process.Dispose()
    }
}

# Start the reporter on the first output line for tests and shell-managed builds.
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
