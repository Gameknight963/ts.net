param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$scratch = [IO.Path]::GetFullPath((Join-Path ([IO.Path]::GetTempPath()) ('tsnet-spread-order-' + [guid]::NewGuid().ToString('N'))))
[IO.Directory]::CreateDirectory($scratch) | Out-Null
try {
    if (-not $SkipBuild) {
        dotnet build (Join-Path $root 'compiler/Tsnet.Compiler.csproj') -c Release --no-restore -v quiet
        if ($LASTEXITCODE) { throw 'Compiler build failed' }
    }
    $compiler = Join-Path $root 'compiler/bin/Release/net10.0/tsnetc.dll'
    $config = Join-Path $root 'compiler/bin/Release/net10.0/tsnetc.runtimeconfig.json'
    Copy-Item (Join-Path $root 'runtime/bin/Release/net10.0/Tsnet.Runtime.dll') $scratch
    $names = @('mlir-typed-spread-record-order', 'mlir-spread-record-getter')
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
        if ($name -eq 'mlir-spread-record-getter') {
            if (-not $typedExit) { throw 'Getter spread should require compatibility mode' }
            continue
        }
        if ($typedExit) { throw "Typed compilation failed: $name" }
        $typed = (& dotnet exec --runtimeconfig $config $typedDll) -join "`n"
        if ($LASTEXITCODE -or $typed -cne $expected) { throw "Typed output differs from Node: $name" }
        if ([IO.File]::ReadAllText($typedIr) -cne [IO.File]::ReadAllText($defaultIr)) {
            throw "Modes emitted different code: $name"
        }
        Write-Output "$name matches Node in both modes"
    }
} finally {
    $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([IO.Path]::DirectorySeparatorChar) +
        [IO.Path]::DirectorySeparatorChar
    if (-not $scratch.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to clean outside the temp directory: $scratch"
    }
    Remove-Item -LiteralPath $scratch -Recurse -Force
}
