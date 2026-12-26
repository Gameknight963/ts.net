$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    dotnet build compiler -c Release --no-restore --nologo -v quiet
    if ($LASTEXITCODE) { throw 'Compiler build failed' }
    dotnet build runtime -c Release --no-restore --nologo -v quiet
    if ($LASTEXITCODE) { throw 'Runtime build failed' }

    $directory = Join-Path $env:TEMP "tsnet-module-record-callbacks-$([guid]::NewGuid().ToString('N'))"
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $runtimeConfig = '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}'
    $source = 'tests/mlir-module-record-callbacks.ts'
    $nodeDirectory = Join-Path $directory 'node'

    tsc.cmd $source --strict --target ES2022 --module ES2022 --outDir $nodeDirectory
    if ($LASTEXITCODE) { throw 'Node reference compilation failed' }
    $expected = (& node (Join-Path $nodeDirectory 'mlir-module-record-callbacks.js')) -join "`n"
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
    if ($typedMlir -notmatch 'tsnet\.clr_delegate<' -or $typedMlir -notmatch 'tsnet\.clr_delegate_call' -or
        $typedMlir -notmatch 'tsnet\.clr_record_read' -or $typedMlir -notmatch 'tsnet\.clr_record_write' -or
        $typedMlir -match 'func\.call @__tsnet_frame_') {
        throw 'Expected a typed delegate field, live field reads and writes, and no lexical frame'
    }

    foreach ($method in 'start', 'stop', 'update') {
        if ($typedMlir -notmatch ('"tsnet\.clr_delegate".*callee = @' + $method + '_f')) {
            throw "Missing delegate for uncalled method $method"
        }
    }

    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force
    foreach ($mode in @('typed', 'default')) {
        [IO.File]::WriteAllText((Join-Path $directory "$mode.runtimeconfig.json"), $runtimeConfig)
        $actual = (& dotnet (Join-Path $directory "$mode.dll")) -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) {
            throw "$mode output differs from Node`nExpected:`n$expected`nActual:`n$actual"
        }
    }

    $boundarySource = 'tests/mlir-module-record-callback-alias.ts'
    $boundaryNodeDirectory = Join-Path $directory 'boundary-node'
    tsc.cmd $boundarySource --strict --target ES2022 --module commonjs --outDir $boundaryNodeDirectory
    if ($LASTEXITCODE) { throw 'Callback alias reference compilation failed' }
    $boundaryExpected = (& node (Join-Path $boundaryNodeDirectory 'mlir-module-record-callback-alias.js')) -join "`n"
    if ($LASTEXITCODE) { throw 'Callback alias Node execution failed' }

    $boundaryDefault = Join-Path $directory 'boundary-default.dll'
    & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --emit-mlir `
        (Join-Path $directory 'boundary-default.mlir') $boundarySource $boundaryDefault
    if ($LASTEXITCODE) { throw 'Compatibility compilation failed for an escaping callback alias' }
    [IO.File]::WriteAllText((Join-Path $directory 'boundary-default.runtimeconfig.json'), $runtimeConfig)
    $boundaryActual = (& dotnet $boundaryDefault) -join "`n"
    if ($LASTEXITCODE -or $boundaryActual -cne $boundaryExpected) {
        throw "Compatibility output differs from Node for an escaping callback alias`nExpected:`n$boundaryExpected`nActual:`n$boundaryActual"
    }

    $previousErrorAction = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic `
            --emit-mlir (Join-Path $directory 'boundary-typed.mlir') $boundarySource `
            (Join-Path $directory 'boundary-typed.dll') 2>&1 | Out-Null
        $boundaryTypedExit = $LASTEXITCODE
    } finally { $ErrorActionPreference = $previousErrorAction }
    if ($boundaryTypedExit -eq 0) { throw '--no-dynamic accepted an escaping callback alias' }
} finally {
    Pop-Location
}
