param([switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-null-literal-' + [guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($scratch) | Out-Null
Push-Location $root
try {
    if (-not $SkipBuild) {
        dotnet build compiler/Tsnet.Compiler.csproj -c Release --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Compiler build failed' }
        dotnet build runtime/Tsnet.Runtime.csproj -c Release --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Runtime build failed' }
    }
    $compiler = Join-Path $root 'compiler/bin/Release/net10.0/tsnetc.dll'
    $runtimeConfig = Join-Path $root 'compiler/bin/Release/net10.0/tsnetc.runtimeconfig.json'
    $source = 'tests/mlir-null-literal.ts'
    tsc.cmd $source --strict --target ES2022 --module commonjs --outDir "$scratch/node"
    if ($LASTEXITCODE) { throw 'Node reference compilation failed' }
    $expected = (& node "$scratch/node/mlir-null-literal.js") -join "`n"
    if ($LASTEXITCODE) { throw 'Node reference execution failed' }

    foreach ($mode in @('default', 'typed')) {
        $assembly = Join-Path $scratch "$mode.dll"
        $mlir = Join-Path $scratch "$mode.mlir"
        $arguments = @('--backend', 'mlir')
        if ($mode -eq 'typed') { $arguments += '--no-dynamic' }
        dotnet $compiler @arguments --emit-mlir $mlir $source $assembly
        if ($LASTEXITCODE) { throw "$mode compilation failed" }
        Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $scratch -Force
        $actual = (& dotnet exec --runtimeconfig $runtimeConfig $assembly) -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw "$mode output differs from Node`nNode:`n$expected`nts.net:`n$actual" }
    }
    if ([IO.File]::ReadAllText((Join-Path $scratch 'default.mlir')) -cne
        [IO.File]::ReadAllText((Join-Path $scratch 'typed.mlir'))) {
        throw 'Default and --no-dynamic emitted different MLIR'
    }
    "Node, --no-dynamic, and default: $expected"
}
finally {
    Pop-Location
    $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([IO.Path]::DirectorySeparatorChar)
    $target = [IO.Path]::GetFullPath($scratch)
    if (-not $target.StartsWith($tempRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Temporary test directory is outside the system temp directory'
    }
    Remove-Item -LiteralPath $target -Recurse -Force
}
