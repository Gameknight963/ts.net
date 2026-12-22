param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$scratch = [IO.Path]::GetFullPath((Join-Path ([IO.Path]::GetTempPath()) ('tsnet-replace-callback-' + [guid]::NewGuid().ToString('N'))))
[IO.Directory]::CreateDirectory($scratch) | Out-Null
try {
    if (-not $SkipBuild) {
        dotnet build (Join-Path $root 'compiler/Tsnet.Compiler.csproj') -c Release --no-restore -v quiet
        if ($LASTEXITCODE) { throw 'Compiler build failed' }
        dotnet build (Join-Path $root 'runtime/Tsnet.Runtime.csproj') -c Release --no-restore -v quiet
        if ($LASTEXITCODE) { throw 'Runtime build failed' }
    }
    $compiler = Join-Path $root 'compiler/bin/Release/net10.0/tsnetc.dll'
    $config = Join-Path $root 'compiler/bin/Release/net10.0/tsnetc.runtimeconfig.json'
    Copy-Item (Join-Path $root 'runtime/bin/Release/net10.0/Tsnet.Runtime.dll') $scratch
    $name = 'mlir-typed-replace-callback-arguments'
    $source = Join-Path $root "tests/$name.ts"
    & tsc.cmd $source --strict --target ES2022 --module commonjs --outDir (Join-Path $scratch 'node')
    if ($LASTEXITCODE) { throw 'TypeScript check failed' }
    $expected = (& node (Join-Path $scratch "node/$name.js")) -join "`n"
    if ($LASTEXITCODE) { throw 'Node failed' }

    foreach ($mode in @('default', 'typed')) {
        $arguments = @('--backend', 'mlir')
        if ($mode -eq 'typed') { $arguments += '--no-dynamic' }
        $ir = Join-Path $scratch "$mode.mlir"
        $assembly = Join-Path $scratch "$mode.dll"
        $arguments += @('--emit-mlir', $ir, $source, $assembly)
        & dotnet $compiler @arguments
        if ($LASTEXITCODE) { throw "Compilation failed: $mode" }
        $actual = (& dotnet exec --runtimeconfig $config $assembly) -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw "Output differs from Node: $mode" }
    }
    if ([IO.File]::ReadAllText((Join-Path $scratch 'typed.mlir')) -cne
        [IO.File]::ReadAllText((Join-Path $scratch 'default.mlir'))) {
        throw 'Default and --no-dynamic emitted different callback code.'
    }

    $captureName = 'mlir-replace-callback-captures'
    $captureSource = Join-Path $root "tests/$captureName.ts"
    & tsc.cmd $captureSource --strict --target ES2022 --module commonjs --outDir (Join-Path $scratch 'node-captures')
    if ($LASTEXITCODE) { throw 'Capture callback TypeScript check failed' }
    $captureExpected = (& node (Join-Path $scratch "node-captures/$captureName.js")) -join "`n"
    if ($LASTEXITCODE) { throw 'Capture callback Node run failed' }
    $ErrorActionPreference = 'Continue'
    & dotnet $compiler --backend mlir --no-dynamic $captureSource (Join-Path $scratch 'capture-typed.dll') 2> (Join-Path $scratch 'capture-rejection.txt')
    $typedExit = $LASTEXITCODE
    $ErrorActionPreference = 'Stop'
    $diagnostic = [IO.File]::ReadAllText((Join-Path $scratch 'capture-rejection.txt'))
    if (-not $typedExit -or $diagnostic -notmatch 'Dynamic code is disabled') {
        throw 'Capture callback unexpectedly used the capture-free typed path.'
    }
    & dotnet $compiler --backend mlir $captureSource (Join-Path $scratch 'capture-default.dll')
    if ($LASTEXITCODE) { throw 'Capture callback compatibility compilation failed' }
    $captureActual = (& dotnet exec --runtimeconfig $config (Join-Path $scratch 'capture-default.dll')) -join "`n"
    if ($LASTEXITCODE -or $captureActual -cne $captureExpected) {
        throw 'Capture callback compatibility output differs from Node'
    }
    Write-Output 'Capture-free replacement callbacks match Node; captured regex arguments retain compatibility.'
} finally {
    $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([IO.Path]::DirectorySeparatorChar) +
        [IO.Path]::DirectorySeparatorChar
    if (-not $scratch.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to clean outside the temp directory: $scratch"
    }
    Remove-Item -LiteralPath $scratch -Recurse -Force
}
