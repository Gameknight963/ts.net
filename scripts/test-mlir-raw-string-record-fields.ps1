param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$scratch = [IO.Path]::GetFullPath((Join-Path ([IO.Path]::GetTempPath()) ('tsnet-raw-record-strings-' + [guid]::NewGuid().ToString('N'))))
[IO.Directory]::CreateDirectory($scratch) | Out-Null
try {
    if (-not $SkipBuild) {
        $native = Join-Path $root 'artifacts/mlir-native/build/Release/tsnet_mlir.dll'
        & cmake --build (Join-Path $root 'artifacts/mlir-native/build') --config Release --parallel 2
        if ($LASTEXITCODE) { throw 'Native backend build failed' }
        dotnet build (Join-Path $root 'compiler/Tsnet.Compiler.csproj') -c Release --no-restore -v quiet "-p:TsnetMlirNativeLibrary=$native"
        if ($LASTEXITCODE) { throw 'Compiler build failed' }
    }
    $compiler = Join-Path $root 'compiler/bin/Release/net10.0/tsnetc.dll'
    $config = Join-Path $root 'compiler/bin/Release/net10.0/tsnetc.runtimeconfig.json'
    Copy-Item (Join-Path $root 'compiler/bin/Release/net10.0/Tsnet.Runtime.dll') $scratch
    $names = @(
        'mlir-raw-string-record-fields',
        'mlir-raw-string-record-fields-mutable',
        'mlir-raw-string-record-fields-result-mutable',
        'mlir-raw-string-record-fields-result-read',
        'mlir-raw-string-record-fields-computed',
        'mlir-raw-string-record-fields-captured-row',
        'mlir-raw-string-record-fields-shared-function'
    )
    $sources = @($names | ForEach-Object { Join-Path $root "tests/$_.ts" })
    & tsc.cmd @sources --strict --target ES2022 --module commonjs --outDir (Join-Path $scratch 'node')
    if ($LASTEXITCODE) { throw 'TypeScript check failed' }
    [IO.File]::WriteAllText((Join-Path $scratch 'node/package.json'), '{"type":"commonjs"}')

    foreach ($name in $names) {
        $source = Join-Path $root "tests/$name.ts"
        $expected = (& node (Join-Path $scratch "node/$name.js")) -join "`n"
        if ($LASTEXITCODE) { throw "Node failed: $name" }
        $defaultIr = Join-Path $scratch "$name.default.mlir"
        $defaultDll = Join-Path $scratch "$name.default.dll"
        & dotnet $compiler --emit-mlir $defaultIr $source $defaultDll
        if ($LASTEXITCODE) { throw "Default compilation failed: $name" }
        $actual = (& dotnet exec --runtimeconfig $config $defaultDll) -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw "Default output differs from Node: $name" }

        $typedIr = Join-Path $scratch "$name.typed.mlir"
        $typedDll = Join-Path $scratch "$name.typed.dll"
        $ErrorActionPreference = 'Continue'
        & dotnet $compiler --no-dynamic --emit-mlir $typedIr $source $typedDll 2> (Join-Path $scratch "$name.err")
        $typedExit = $LASTEXITCODE
        $ErrorActionPreference = 'Stop'
        if ($name -eq 'mlir-raw-string-record-fields' -and $typedExit) {
            throw 'The closed record field was rejected'
        }
        if (-not $typedExit) {
            $typed = (& dotnet exec --runtimeconfig $config $typedDll) -join "`n"
            if ($LASTEXITCODE -or $typed -cne $expected) { throw "Typed output differs from Node: $name" }
            $ir = [IO.File]::ReadAllText($typedIr)
            if ($ir -cne [IO.File]::ReadAllText($defaultIr)) { throw "Modes emitted different code: $name" }
            if ($name -eq 'mlir-raw-string-record-fields') {
                if (-not $ir.Contains('"\6C\69\6E\65\73" = memref<?x!tsnet.string>')) {
                    throw 'Closed record field did not use raw string storage'
                }
                $unoptimized = Join-Path $scratch "$name.unoptimized.dll"
                & dotnet $compiler --no-dynamic --no-optimize $source $unoptimized
                if ($LASTEXITCODE) { throw 'Unoptimized typed compilation failed' }
                $plain = (& dotnet exec --runtimeconfig $config $unoptimized) -join "`n"
                if ($LASTEXITCODE -or $plain -cne $expected) { throw 'Unoptimized typed output differs from Node' }
            }
            elseif ($ir.Contains('"\6C\69\6E\65\73" = memref<?x!tsnet.string>')) {
                throw "A field with unproved uses received raw string storage: $name"
            }
        }
        Write-Output "$name matches Node"
    }
} finally {
    $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([IO.Path]::DirectorySeparatorChar) +
        [IO.Path]::DirectorySeparatorChar
    if (-not $scratch.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to clean outside the temp directory: $scratch"
    }
    Remove-Item -LiteralPath $scratch -Recurse -Force
}
