$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    dotnet build compiler -c Release --no-restore --nologo -v quiet
    if ($LASTEXITCODE) { throw 'Compiler build failed' }
    dotnet build runtime -c Release --no-restore --nologo -v quiet
    if ($LASTEXITCODE) { throw 'Runtime build failed' }

    $directory = Join-Path $env:TEMP "tsnet-module-record-state-$([guid]::NewGuid().ToString('N'))"
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $runtimeConfig = '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}'

    $source = 'tests/mlir-typed-module-record-state.ts'
    $nodeDirectory = Join-Path $directory 'node'
    tsc.cmd $source --strict --target ES2022 --module commonjs --outDir $nodeDirectory
    if ($LASTEXITCODE) { throw 'Node reference compilation failed' }
    $expected = (& node (Join-Path $nodeDirectory 'mlir-typed-module-record-state.js')) -join "`n"
    if ($LASTEXITCODE) { throw 'Node reference execution failed' }

    foreach ($mode in @('typed', 'default')) {
        $arguments = @('--backend', 'mlir')
        if ($mode -eq 'typed') { $arguments += '--no-dynamic' }
        $arguments += @('--emit-mlir', (Join-Path $directory "$mode.mlir"), $source,
            (Join-Path $directory "$mode.dll"))
        & dotnet compiler/bin/Release/net10.0/tsnetc.dll @arguments
        if ($LASTEXITCODE) { throw "$mode compilation failed" }
    }

    $typedMlir = [IO.File]::ReadAllText((Join-Path $directory 'typed.mlir'))
    if ($typedMlir -cne [IO.File]::ReadAllText((Join-Path $directory 'default.mlir'))) {
        throw 'Default and --no-dynamic compilation emitted different MLIR'
    }
    if ($typedMlir -notmatch 'tsnet\.static_write' -or $typedMlir -notmatch 'tsnet\.clr_record_read' -or
        $typedMlir -match 'func\.call @__tsnet_frame_') {
        throw 'Expected static record storage and direct record field access without a lexical frame'
    }

    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force
    foreach ($mode in @('typed', 'default')) {
        [IO.File]::WriteAllText((Join-Path $directory "$mode.runtimeconfig.json"), $runtimeConfig)
        $actual = (& dotnet (Join-Path $directory "$mode.dll")) -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) {
            throw "$mode output differs from Node`nExpected:`n$expected`nActual:`n$actual"
        }
    }

    $dynamicSource = 'tests/mlir-dynamic-module-record-state.ts'
    $previous = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $diagnostic = (& dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic `
            $dynamicSource (Join-Path $directory 'dynamic-typed.dll') 2>&1) -join "`n"
        $status = $LASTEXITCODE
    } finally { $ErrorActionPreference = $previous }
    if ($status -eq 0 -or $diagnostic -notmatch 'Dynamic code is disabled') {
        throw 'Dynamic enumeration unexpectedly passed with --no-dynamic'
    }

    tsc.cmd $dynamicSource --strict --target ES2022 --module commonjs --outDir (Join-Path $directory 'dynamic-node')
    if ($LASTEXITCODE) { throw 'Dynamic Node reference compilation failed' }
    $dynamicExpected = (& node (Join-Path $directory 'dynamic-node/mlir-dynamic-module-record-state.js')) -join "`n"
    & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir $dynamicSource (Join-Path $directory 'dynamic-default.dll')
    if ($LASTEXITCODE) { throw 'Dynamic compatibility compilation failed' }
    [IO.File]::WriteAllText((Join-Path $directory 'dynamic-default.runtimeconfig.json'), $runtimeConfig)
    $dynamicActual = (& dotnet (Join-Path $directory 'dynamic-default.dll')) -join "`n"
    if ($LASTEXITCODE -or $dynamicActual -cne $dynamicExpected) {
        throw "Dynamic compatibility output differs from Node`nExpected:`n$dynamicExpected`nActual:`n$dynamicActual"
    }
} finally {
    Pop-Location
}
