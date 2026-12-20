param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$scratch = [IO.Path]::GetFullPath((Join-Path ([IO.Path]::GetTempPath()) ('tsnet-literal-replace-' + [guid]::NewGuid().ToString('N'))))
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
    $name = 'mlir-typed-literal-regexp-replace'
    $source = Join-Path $root "tests/$name.ts"
    & tsc.cmd $source --strict --target ES2022 --module commonjs --outDir (Join-Path $scratch 'node')
    if ($LASTEXITCODE) { throw 'TypeScript check failed' }
    [IO.File]::WriteAllText((Join-Path $scratch 'node/package.json'), '{"type":"commonjs"}')
    $expected = (& node (Join-Path $scratch "node/$name.js")) -join "`n"
    if ($LASTEXITCODE) { throw 'Node failed' }

    $defaultIr = Join-Path $scratch 'default.mlir'
    $defaultDll = Join-Path $scratch 'default.dll'
    & dotnet $compiler --backend mlir --emit-mlir $defaultIr $source $defaultDll
    if ($LASTEXITCODE) { throw 'Default compilation failed' }
    $actual = (& dotnet exec --runtimeconfig $config $defaultDll) -join "`n"
    if ($LASTEXITCODE -or $actual -cne $expected) { throw 'Default output differs from Node' }

    $typedIr = Join-Path $scratch 'typed.mlir'
    $typedDll = Join-Path $scratch 'typed.dll'
    & dotnet $compiler --backend mlir --no-dynamic --emit-mlir $typedIr $source $typedDll
    if ($LASTEXITCODE) { throw 'Typed compilation failed' }
    $typed = (& dotnet exec --runtimeconfig $config $typedDll) -join "`n"
    if ($LASTEXITCODE -or $typed -cne $expected) { throw 'Typed output differs from Node' }
    if ([IO.File]::ReadAllText($typedIr) -cne [IO.File]::ReadAllText($defaultIr)) {
        throw 'Modes emitted different code'
    }
    $ir = [IO.File]::ReadAllText($typedIr)
    if ($ir -notmatch 'func.call @__tsnet_replace_global_literal' -or
        $ir -notmatch 'func.call @__tsnet_regexp_create' -or
        $ir -notmatch 'func.call @__tsnet_replace_regexp') {
        throw 'Literal reuse or fresh constructor fallback was not emitted'
    }
    Write-Output 'Literal and fallback replacements match Node with identical typed MLIR'
} finally {
    $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([IO.Path]::DirectorySeparatorChar) +
        [IO.Path]::DirectorySeparatorChar
    if (-not $scratch.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to clean outside the temp directory: $scratch"
    }
    Remove-Item -LiteralPath $scratch -Recurse -Force
}
