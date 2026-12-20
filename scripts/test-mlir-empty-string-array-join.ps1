param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$scratch = [IO.Path]::GetFullPath((Join-Path ([IO.Path]::GetTempPath()) ('tsnet-empty-join-' + [guid]::NewGuid().ToString('N'))))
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
    $names = @('mlir-typed-empty-string-array-join', 'mlir-typed-empty-string-array-join-mixed',
        'mlir-typed-empty-string-array-join-escape', 'mlir-typed-empty-string-array-join-extracted')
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
        & dotnet $compiler --backend mlir --emit-mlir $defaultIr $source $defaultDll
        if ($LASTEXITCODE) { throw "Default compilation failed: $name" }
        $actual = (& dotnet exec --runtimeconfig $config $defaultDll) -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw "Default output differs from Node: $name" }

        $typedIr = Join-Path $scratch "$name.typed.mlir"
        $typedDll = Join-Path $scratch "$name.typed.dll"
        if ($name -ne $names[0]) {
            $ErrorActionPreference = 'Continue'
            $diagnostic = & dotnet $compiler --backend mlir --no-dynamic --emit-mlir $typedIr $source $typedDll 2>&1
            $rejected = $LASTEXITCODE -ne 0
            $ErrorActionPreference = 'Stop'
            if (-not $rejected) { throw "Mixed or escaping array entered typed storage: $name" }
            Write-Output "$name stays on the compatibility path"
            continue
        }
        & dotnet $compiler --backend mlir --no-dynamic --emit-mlir $typedIr $source $typedDll
        if ($LASTEXITCODE) { throw "Typed compilation failed: $name" }
        $typed = (& dotnet exec --runtimeconfig $config $typedDll) -join "`n"
        if ($LASTEXITCODE -or $typed -cne $expected) { throw "Typed output differs from Node: $name" }
        $ir = [IO.File]::ReadAllText($typedIr)
        if ($ir -cne [IO.File]::ReadAllText($defaultIr)) { throw "Modes emitted different code: $name" }
        if (-not $ir.Contains('func.call @__tsnet_join_string_array(')) {
            throw 'The inferred array did not use typed string join'
        }
        Write-Output "$name matches Node in both modes with identical MLIR"
    }
} finally {
    $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([IO.Path]::DirectorySeparatorChar) +
        [IO.Path]::DirectorySeparatorChar
    if (-not $scratch.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to clean outside the temp directory: $scratch"
    }
    Remove-Item -LiteralPath $scratch -Recurse -Force
}
