param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$scratch = [IO.Path]::GetFullPath((Join-Path ([IO.Path]::GetTempPath()) ('tsnet-string-foreach-' + [guid]::NewGuid().ToString('N'))))
[IO.Directory]::CreateDirectory($scratch) | Out-Null
try {
    if (-not $SkipBuild) {
        dotnet build (Join-Path $root 'compiler/Tsnet.Compiler.csproj') -c Release --no-restore -v quiet
        if ($LASTEXITCODE) { throw 'Compiler build failed' }
    }
    $compiler = Join-Path $root 'compiler/bin/Release/net10.0/tsnetc.dll'
    $config = Join-Path $root 'compiler/bin/Release/net10.0/tsnetc.runtimeconfig.json'
    Copy-Item (Join-Path $root 'runtime/bin/Release/net10.0/Tsnet.Runtime.dll') $scratch
    $nodeDir = Join-Path $scratch 'node'
    [IO.Directory]::CreateDirectory($nodeDir) | Out-Null
    [IO.File]::WriteAllText((Join-Path $nodeDir 'package.json'), '{"type":"commonjs"}')

    foreach ($name in @('mlir-typed-string-foreach', 'mlir-typed-string-foreach-sparse',
        'mlir-typed-string-foreach-mutate', 'mlir-typed-string-foreach-three-args',
        'mlir-typed-string-foreach-alias', 'mlir-typed-string-foreach-prototype',
        'mlir-typed-string-foreach-capture', 'mlir-typed-string-foreach-capture-unguarded',
        'mlir-typed-string-foreach-capture-array-alias')) {
        $source = Join-Path $root "tests/$name.ts"
        & tsc.cmd $source --strict --target ES2022 --module commonjs --outDir $nodeDir
        if ($LASTEXITCODE) { throw "$name failed TypeScript checking" }
        $expected = (& node (Join-Path $nodeDir "$name.js")) -join "`n"
        if ($LASTEXITCODE) { throw "$name failed on Node" }

        $default = Join-Path $scratch "$name.default.dll"
        & dotnet $compiler --backend mlir $source $default
        if ($LASTEXITCODE) { throw "$name failed in default mode" }
        $actual = (& dotnet exec --runtimeconfig $config $default) -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw "$name default output differs from Node" }

        $typed = Join-Path $scratch "$name.typed.dll"
        if ($name -in @('mlir-typed-string-foreach', 'mlir-typed-string-foreach-capture')) {
            $defaultIr = Join-Path $scratch 'default.mlir'
            $typedIr = Join-Path $scratch 'typed.mlir'
            & dotnet $compiler --backend mlir --emit-mlir $defaultIr $source $default
            if ($LASTEXITCODE) { throw 'Default MLIR emission failed' }
            & dotnet $compiler --backend mlir --no-dynamic --emit-mlir $typedIr $source $typed
            if ($LASTEXITCODE) { throw "$name was rejected" }
            $ir = [IO.File]::ReadAllText($typedIr)
            if ($ir -cne [IO.File]::ReadAllText($defaultIr) -or
                $ir -notmatch 'func.call @__tsnet_string_array_iteration_length' -or
                $ir -notmatch 'func.call @__tsnet_read_string_array_iteration' -or
                $ir -match 'func.call @__tsnet_array_for_each') {
                throw 'Typed loop or paired-mode code generation differs'
            }
            $typedOutput = (& dotnet exec --runtimeconfig $config $typed) -join "`n"
            if ($LASTEXITCODE -or $typedOutput -cne $expected) { throw 'Typed output differs from Node' }
        } else {
            $previousErrorAction = $ErrorActionPreference
            try {
                $ErrorActionPreference = 'Continue'
                $diagnostic = & dotnet $compiler --backend mlir --no-dynamic $source $typed 2>&1
                $exitCode = $LASTEXITCODE
            } finally {
                $ErrorActionPreference = $previousErrorAction
            }
            if ($exitCode -eq 0 -or ($diagnostic -join "`n") -notmatch 'Dynamic code is disabled') {
                throw "$name did not retain its compatibility fallback"
            }
        }
    }
    Write-Output 'Dense typed forEach and compatibility fallbacks match Node'
} finally {
    $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([IO.Path]::DirectorySeparatorChar) +
        [IO.Path]::DirectorySeparatorChar
    if (-not $scratch.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to clean outside the temp directory: $scratch"
    }
    Remove-Item -LiteralPath $scratch -Recurse -Force
}
