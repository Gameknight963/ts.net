$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $root 'compiler/bin/Release/net10.0/tsnetc.dll'
$runtime = Join-Path $root 'runtime/bin/Release/net10.0/Tsnet.Runtime.dll'
if (-not (Test-Path -LiteralPath $compiler) -or -not (Test-Path -LiteralPath $runtime)) {
    throw 'Build the compiler and runtime before running this check.'
}

$work = Join-Path $env:TEMP "tsnetc-record-rebind-$PID-$([guid]::NewGuid().ToString('N'))"
[IO.Directory]::CreateDirectory($work) | Out-Null
try {
    $runtimeConfig = '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}'
    $source = Join-Path $root 'tests/mlir-typed-module-record-rebind.ts'
    $wideSource = Join-Path $root 'tests/mlir-typed-module-record-rebind-wide.ts'
    $compilerArgs = @('--backend', 'mlir')

    New-Item -ItemType Directory -Path "$work/node", "$work/wide-node" | Out-Null
    Set-Content -LiteralPath "$work/node/package.json" -Value '{"type":"commonjs"}' -NoNewline
    Set-Content -LiteralPath "$work/wide-node/package.json" -Value '{"type":"commonjs"}' -NoNewline
    & tsc.cmd $source --strict --target ES2022 --module commonjs --outDir "$work/node"
    if ($LASTEXITCODE) { throw 'TypeScript compilation failed for the exact-layout case.' }
    & tsc.cmd $wideSource --strict --target ES2022 --module commonjs --outDir "$work/wide-node"
    if ($LASTEXITCODE) { throw 'TypeScript compilation failed for the wider structural case.' }

    $expected = (& node "$work/node/mlir-typed-module-record-rebind.js") -join "`n"
    if ($LASTEXITCODE) { throw 'Node failed for the exact-layout case.' }
    $wideExpected = (& node "$work/wide-node/mlir-typed-module-record-rebind-wide.js") -join "`n"
    if ($LASTEXITCODE) { throw 'Node failed for the wider structural case.' }

    foreach ($mode in @('strict', 'default')) {
        $directory = Join-Path $work $mode
        [IO.Directory]::CreateDirectory($directory) | Out-Null
        $options = @()
        if ($mode -eq 'strict') { $options += '--no-dynamic' }
        $arguments = $compilerArgs + $options + @('--emit-mlir', "$work/$mode.mlir", $source, "$directory/App.dll")
        & dotnet $compiler @arguments
        if ($LASTEXITCODE) { throw "The exact-layout case failed to compile in $mode mode." }
        Copy-Item -LiteralPath $runtime -Destination $directory
        [IO.File]::WriteAllText((Join-Path $directory 'App.runtimeconfig.json'), $runtimeConfig)
        $actual = (& dotnet (Join-Path $directory 'App.dll')) -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw "The exact-layout case differed from Node in $mode mode." }
    }
    if ((Get-FileHash "$work/strict.mlir").Hash -ne (Get-FileHash "$work/default.mlir").Hash) {
        throw 'The exact-layout case emitted different MLIR with --no-dynamic enabled.'
    }

    $previousPreference = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $arguments = $compilerArgs + @('--no-dynamic', $wideSource, "$work/wide-strict.dll")
        $diagnostic = (& dotnet $compiler @arguments 2>&1) -join "`n"
        if ($LASTEXITCODE -eq 0 -or $diagnostic -notmatch 'Dynamic code is disabled') {
            throw 'The wider structural case should be rejected with --no-dynamic.'
        }
    } finally {
        $ErrorActionPreference = $previousPreference
    }

    $wideDirectory = Join-Path $work 'wide-default'
    [IO.Directory]::CreateDirectory($wideDirectory) | Out-Null
    $arguments = $compilerArgs + @($wideSource, "$wideDirectory/App.dll")
    & dotnet $compiler @arguments
    if ($LASTEXITCODE) { throw 'The wider structural case failed to compile in compatibility mode.' }
    Copy-Item -LiteralPath $runtime -Destination $wideDirectory
    [IO.File]::WriteAllText((Join-Path $wideDirectory 'App.runtimeconfig.json'), $runtimeConfig)
    $wideActual = (& dotnet (Join-Path $wideDirectory 'App.dll')) -join "`n"
    if ($LASTEXITCODE -or $wideActual -cne $wideExpected) {
        throw 'The wider structural case differed from Node in compatibility mode.'
    }

    'Exact record replacement matches Node; strict and default MLIR is identical.'
    'Wider structural replacement falls back in default mode and rejects with --no-dynamic.'
} finally {
    Remove-Item -LiteralPath $work -Recurse -Force
}
