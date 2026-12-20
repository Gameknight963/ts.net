param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$scratch = [IO.Path]::GetFullPath((Join-Path ([IO.Path]::GetTempPath()) ('tsnet-dead-functions-' + [guid]::NewGuid().ToString('N'))))
[IO.Directory]::CreateDirectory($scratch) | Out-Null
try {
    if (-not $SkipBuild) {
        dotnet build (Join-Path $root 'compiler/Tsnet.Compiler.csproj') -c Release --no-restore -v quiet
        if ($LASTEXITCODE) { throw 'Compiler build failed' }
    }
    $compiler = Join-Path $root 'compiler/bin/Release/net10.0/tsnetc.dll'
    $config = Join-Path $root 'compiler/bin/Release/net10.0/tsnetc.runtimeconfig.json'
    Copy-Item (Join-Path $root 'runtime/bin/Release/net10.0/Tsnet.Runtime.dll') $scratch
    $source = Join-Path $root 'tests/mlir-dead-module-functions.ts'
    $nodeDir = Join-Path $scratch 'node'
    & tsc.cmd $source --strict --target ES2022 --module commonjs --outDir $nodeDir
    if ($LASTEXITCODE) { throw 'TypeScript check failed' }
    [IO.File]::WriteAllText((Join-Path $nodeDir 'package.json'), '{"type":"commonjs"}')
    $expected = (& node (Join-Path $nodeDir 'mlir-dead-module-functions.js')) -join "`n"
    if ($LASTEXITCODE) { throw 'Node failed' }

    $strict = Join-Path $scratch 'strict.dll'
    $default = Join-Path $scratch 'default.dll'
    $strictIr = Join-Path $scratch 'strict.mlir'
    $defaultIr = Join-Path $scratch 'default.mlir'
    & dotnet $compiler --backend mlir --no-dynamic --emit-mlir $strictIr $source $strict
    if ($LASTEXITCODE) { throw 'Dead private functions were not removed' }
    & dotnet $compiler --backend mlir --emit-mlir $defaultIr $source $default
    if ($LASTEXITCODE) { throw 'Default compilation failed' }
    if ([IO.File]::ReadAllText($strictIr) -cne [IO.File]::ReadAllText($defaultIr)) {
        throw 'The two modes emitted different MLIR'
    }
    if ([IO.File]::ReadAllText($strictIr) -match 'deadOuter|deadInner') {
        throw 'A dead function remains in the generated code'
    }
    foreach ($assembly in @($strict, $default)) {
        $actual = (& dotnet exec --runtimeconfig $config $assembly) -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw 'Output differs from Node' }
    }

    $import = Join-Path $root 'tests/mlir-dead-module-import.ts'
    & tsc.cmd $import --strict --target ES2022 --module commonjs --outDir $nodeDir
    if ($LASTEXITCODE) { throw 'Imported module TypeScript check failed' }
    $expectedImport = (& node (Join-Path $nodeDir 'mlir-dead-module-import.js')) -join "`n"
    if ($LASTEXITCODE) { throw 'Imported module Node run failed' }
    $importStrict = Join-Path $scratch 'import-strict.dll'
    $importDefault = Join-Path $scratch 'import-default.dll'
    $importStrictIr = Join-Path $scratch 'import-strict.mlir'
    $importDefaultIr = Join-Path $scratch 'import-default.mlir'
    & dotnet $compiler --backend mlir --no-dynamic --emit-mlir $importStrictIr $import $importStrict
    if ($LASTEXITCODE) { throw 'Imported module with dead function was rejected' }
    & dotnet $compiler --backend mlir --emit-mlir $importDefaultIr $import $importDefault
    if ($LASTEXITCODE) { throw 'Imported module default compilation failed' }
    if ([IO.File]::ReadAllText($importStrictIr) -cne [IO.File]::ReadAllText($importDefaultIr)) {
        throw 'Imported module modes emitted different MLIR'
    }
    foreach ($assembly in @($importStrict, $importDefault)) {
        $actualImport = (& dotnet exec --runtimeconfig $config $assembly) -join "`n"
        if ($LASTEXITCODE -or $actualImport -cne $expectedImport) { throw 'Imported module output differs from Node' }
    }

    foreach ($name in @('mlir-dead-exported-function', 'mlir-dead-script-function', 'mlir-dead-eval-function')) {
        $rejected = Join-Path $root "tests/$name.ts"
        $previousErrorAction = $ErrorActionPreference
        try {
            $ErrorActionPreference = 'Continue'
            $diagnostic = & dotnet $compiler --backend mlir --no-dynamic $rejected (Join-Path $scratch "$name.dll") 2>&1
            $exitCode = $LASTEXITCODE
        } finally {
            $ErrorActionPreference = $previousErrorAction
        }
        if ($exitCode -eq 0 -or ($diagnostic -join "`n") -notmatch 'Dynamic code is disabled') {
            throw "$name lost its observable-function guard"
        }
    }
    Write-Output 'Dead private functions are omitted; observable functions remain guarded'
} finally {
    $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([IO.Path]::DirectorySeparatorChar) +
        [IO.Path]::DirectorySeparatorChar
    if (-not $scratch.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to clean outside the temp directory: $scratch"
    }
    Remove-Item -LiteralPath $scratch -Recurse -Force
}
