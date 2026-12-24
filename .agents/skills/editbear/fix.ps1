# Only invoke for a trusted, restored project that builds the edited source.
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
if ($args.Count -lt 3 -or $args[-1] -cne '--apply') {
    [Console]::Error.WriteLine('Use fix.ps1 [--build-only] Project [-c Release] [--filter Filter] [-m:4] File.cs [--in Method] --replace Old New --apply')
    exit 1
}

$buildOnly = $args[0] -ceq '--build-only'
$targetIndex = [int]$buildOnly
$target = [string]$args[$targetIndex]
$test = [IO.Path]::Combine($PSScriptRoot, 'test.ps1')
# Resolve relative to the shell even when Set-Location left the process directory unchanged.
$path = [IO.Path]::Combine($PWD.ProviderPath, $target)
$exists = [IO.Directory]::Exists($path) -or [IO.File]::Exists($path)
if (!$target -or !$exists -or $target -match '^[-@]|\.(dll|exe)$' -or ![IO.File]::Exists($test)) {
    [Console]::Error.WriteLine('Supply an existing test project or build target and keep test.ps1 beside fix.ps1.')
    exit 1
}

# Keep the build enabled and forward the rest of the edit verbatim.
$start = $targetIndex + 1
$options = @{}
while ($start -lt $args.Count) {
    $key = [string]$args[$start]
    # -File and an unquoted script invocation can split -m:4 at the colon.
    if ($key -cin '-m', '-m:') {
        $start++
        $key = '-m:' + $args[$start]
    }

    $workers = $key -clike '-m:*'
    if ($workers -and ($options.ContainsKey('-m') -or $key -cnotmatch '\A-m:[1-9][0-9]{0,3}\z' -or [int]$key.Substring(3) -gt 1024)) {
        [Console]::Error.WriteLine('Supply one MSBuild worker limit from -m:1 to -m:1024.')
        exit 1
    }
    if ($workers) {
        $options['-m'] = $key
        $start++
        continue
    }
    if ($buildOnly -and $key -ceq '--filter') {
        [Console]::Error.WriteLine('Use --filter only with tests.')
        exit 1
    }
    if ($key -cnotin '-c', '--filter') {
        break
    }

    $value = [string]$args[$start + 1]
    if ($options.ContainsKey($key) -or !$value -or $value.StartsWith('-')) {
        [Console]::Error.WriteLine("Supply one value for $key.")
        exit 1
    }
    $options[$key] = $value
    $start += 2
}

$checks = $args[0..($start - 1)]
$edit = $args[$start..($args.Count - 1)]
$dll = [IO.Path]::Combine($PSScriptRoot, 'EditBear.dll')
$exe = [IO.Path]::Combine($PSScriptRoot, 'EditBear.exe')
if ([IO.File]::Exists($dll)) {
    dotnet $dll --summary edit @edit
} elseif ([IO.File]::Exists($exe)) {
    & $exe --summary edit @edit
} else {
    [Console]::Error.WriteLine('Run fix.ps1 beside the built EditBear.dll or EditBear.exe.')
    exit 1
}

if ($LASTEXITCODE -eq 0) {
    & $test @checks
}
exit $LASTEXITCODE
