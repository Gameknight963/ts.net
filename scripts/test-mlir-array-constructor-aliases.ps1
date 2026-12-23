$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
$directory = Join-Path $env:TEMP "tsnet-array-constructor-aliases-$([guid]::NewGuid().ToString('N'))"
try {
    dotnet build compiler -c Release --no-restore --nologo -v quiet
    if ($LASTEXITCODE) { throw 'Compiler build failed' }
    dotnet build runtime -c Release --no-restore --nologo -v quiet
    if ($LASTEXITCODE) { throw 'Runtime build failed' }

    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $runtimeConfig = Join-Path $directory 'runtimeconfig.json'
    [IO.File]::WriteAllText($runtimeConfig,
        '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')
    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force

    $source = 'tests/mlir-array-constructor-alias-dead-use.ts'
    $nodeDirectory = Join-Path $directory 'node'
    tsc.cmd $source --strict --target ES2022 --module commonjs --outDir $nodeDirectory
    if ($LASTEXITCODE) { throw 'Node reference compilation failed for an erased constructor use' }
    [IO.File]::WriteAllText((Join-Path $nodeDirectory 'package.json'), '{"type":"commonjs"}')
    $expected = (& node (Join-Path $nodeDirectory 'mlir-array-constructor-alias-dead-use.js')) -join "`n"
    if ($LASTEXITCODE) { throw 'Node reference execution failed for an erased constructor use' }

    foreach ($mode in @('typed', 'default')) {
        $arguments = @('--backend', 'mlir')
        if ($mode -eq 'typed') { $arguments += '--no-dynamic' }
        $arguments += @('--emit-mlir', (Join-Path $directory "$mode.mlir"), $source,
            (Join-Path $directory "$mode.dll"))
        & dotnet compiler/bin/Release/net10.0/tsnetc.dll @arguments
        if ($LASTEXITCODE) { throw "$mode compilation failed for an erased constructor use" }
    }
    $typedMlir = [IO.File]::ReadAllText((Join-Path $directory 'typed.mlir'))
    if ($typedMlir -cne [IO.File]::ReadAllText((Join-Path $directory 'default.mlir'))) {
        throw 'Default and --no-dynamic compilation emitted different MLIR for an erased constructor use'
    }
    if ($typedMlir -match 'func\.call @__tsnet_builtin\(' -or $typedMlir -match 'unusedConstructorValue') {
        throw 'The erased constructor use left a dynamic builtin lookup or dead function in MLIR'
    }
    foreach ($mode in @('typed', 'default')) {
        $actual = (& dotnet exec --runtimeconfig $runtimeConfig (Join-Path $directory "$mode.dll")) -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw "$mode output differs from Node for an erased constructor use" }
    }

    $liveSource = 'tests/mlir-array-constructor-alias-live-use.ts'
    $liveNodeDirectory = Join-Path $directory 'live-node'
    tsc.cmd $liveSource --strict --target ES2022 --module commonjs --outDir $liveNodeDirectory
    if ($LASTEXITCODE) { throw 'Node reference compilation failed for a live constructor escape' }
    [IO.File]::WriteAllText((Join-Path $liveNodeDirectory 'package.json'), '{"type":"commonjs"}')
    $liveExpected = (& node (Join-Path $liveNodeDirectory 'mlir-array-constructor-alias-live-use.js')) -join "`n"
    if ($LASTEXITCODE) { throw 'Node reference execution failed for a live constructor escape' }
    $liveDefault = Join-Path $directory 'live-default.dll'
    & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --emit-mlir `
        (Join-Path $directory 'live-default.mlir') $liveSource $liveDefault
    if ($LASTEXITCODE) { throw 'Compatibility compilation failed for a live constructor escape' }
    $liveActual = (& dotnet exec --runtimeconfig $runtimeConfig $liveDefault) -join "`n"
    if ($LASTEXITCODE -or $liveActual -cne $liveExpected) {
        throw 'Compatibility output differs from Node for a live constructor escape'
    }
    $previousErrorAction = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic `
            --emit-mlir (Join-Path $directory 'live-typed.mlir') $liveSource `
            (Join-Path $directory 'live-typed.dll') 2>&1 | Out-Null
        $liveTypedExit = $LASTEXITCODE
    } finally { $ErrorActionPreference = $previousErrorAction }
    if ($liveTypedExit -eq 0) { throw '--no-dynamic accepted a live constructor escape' }

    'Erased constructor values use direct typed allocations; live escapes retain compatibility behavior.'
} finally {
    Pop-Location
    $resolvedDirectory = [IO.Path]::GetFullPath($directory)
    $resolvedParent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    if ($resolvedDirectory.StartsWith($resolvedParent, [StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $resolvedDirectory -Recurse -Force
    }
}
