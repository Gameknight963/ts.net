param([switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    if (-not $SkipBuild) {
        dotnet build compiler -c Release --no-restore --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Compiler build failed' }
        dotnet build runtime -c Release --no-restore --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Runtime build failed' }
    }

    $name = 'mlir-typed-module-record-class-alias'
    $source = "tests/$name.ts"
    $directory = Join-Path $env:TEMP "tsnetc-tests/$name"
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $nodeDirectory = Join-Path $directory 'node'
    tsc.cmd $source --strict --target ES2022 --module ES2022 --outDir $nodeDirectory
    if ($LASTEXITCODE) { throw 'Node compilation failed' }
    $expected = (& node (Join-Path $nodeDirectory "$name.js")) -join "`n"
    if ($LASTEXITCODE) { throw 'Node execution failed' }

    foreach ($mode in @('typed', 'default')) {
        $args = @('--backend', 'mlir')
        if ($mode -eq 'typed') { $args += '--no-dynamic' }
        $args += @('--emit-mlir', (Join-Path $directory "$mode.mlir"), $source, (Join-Path $directory "$mode.dll"))
        & dotnet compiler/bin/Release/net10.0/tsnetc.dll @args
        if ($LASTEXITCODE) { throw "Compiler failed: $mode" }
    }

    $typedMlir = [IO.File]::ReadAllText((Join-Path $directory 'typed.mlir'))
    if ($typedMlir -cne [IO.File]::ReadAllText((Join-Path $directory 'default.mlir'))) {
        throw 'Default and typed-only compilation emitted different code'
    }
    if ($typedMlir -notmatch '"tsnet\.clr_record_read"' -or
        $typedMlir -notmatch '"tsnet\.static_read"' -or
        $typedMlir -notmatch 'func\.call @__tsnet_regexp_test\(' -or
        $typedMlir -match 'func\.call @__tsnet_(?:frame_|property_get|call_function)' -or
        $typedMlir -match 'func\.func (?:private )?@[^\r\n]+\([^\r\n]*%parent_environment') {
        throw 'Expected direct typed record reads and regex calls without a runtime frame'
    }

    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force
    $runtimeConfig = '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}'
    foreach ($mode in @('typed', 'default')) {
        [IO.File]::WriteAllText((Join-Path $directory "$mode.runtimeconfig.json"), $runtimeConfig)
        $actual = (& dotnet (Join-Path $directory "$mode.dll")) -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) {
            throw "Output differs from Node ($mode).`nExpected:`n$expected`nActual:`n$actual"
        }
    }

    $fallbackName = 'mlir-module-record-alias-write-fallback'
    $fallbackSource = "tests/$fallbackName.ts"
    $fallbackNodeDirectory = Join-Path $directory 'fallback-node'
    tsc.cmd $fallbackSource --strict --target ES2022 --module ES2022 --outDir $fallbackNodeDirectory
    if ($LASTEXITCODE) { throw 'Fallback Node compilation failed' }
    $fallbackExpected = (& node (Join-Path $fallbackNodeDirectory "$fallbackName.js")) -join "`n"
    if ($LASTEXITCODE) { throw 'Fallback Node execution failed' }
    foreach ($mode in @('typed', 'default')) {
        $arguments = @('--backend', 'mlir')
        if ($mode -eq 'typed') { $arguments += '--no-dynamic' }
        $arguments += @('--emit-mlir', (Join-Path $directory "fallback-$mode.mlir"), $fallbackSource,
            (Join-Path $directory "fallback-$mode.dll"))
        & dotnet compiler/bin/Release/net10.0/tsnetc.dll @arguments
        if ($LASTEXITCODE) { throw "Aliased-record compilation failed: $mode" }
    }
    $fallbackMlir = [IO.File]::ReadAllText((Join-Path $directory 'fallback-typed.mlir'))
    if ($fallbackMlir -cne [IO.File]::ReadAllText((Join-Path $directory 'fallback-default.mlir')) -or
        $fallbackMlir -notmatch 'tsnet\.clr_record_read' -or
        $fallbackMlir -match 'func\.call @__tsnet_(?:frame_|property_get|index_get|call_function)') {
        throw 'Aliased-record writes should use the same direct typed code in both modes'
    }
    foreach ($mode in @('typed', 'default')) {
        [IO.File]::WriteAllText((Join-Path $directory "fallback-$mode.runtimeconfig.json"), $runtimeConfig)
        $fallbackActual = (& dotnet (Join-Path $directory "fallback-$mode.dll")) -join "`n"
        if ($LASTEXITCODE -or $fallbackActual -cne $fallbackExpected) {
            throw "$mode output differs from Node.`nExpected:`n$fallbackExpected`nActual:`n$fallbackActual"
        }
    }

    $defaultName = 'mlir-module-record-default-fallback'
    $defaultSource = "tests/$defaultName.ts"
    $defaultNodeDirectory = Join-Path $directory 'default-node'
    tsc.cmd $defaultSource --strict --target ES2022 --module ES2022 --outDir $defaultNodeDirectory
    if ($LASTEXITCODE) { throw 'Default-record Node compilation failed' }
    $defaultExpected = (& node (Join-Path $defaultNodeDirectory "$defaultName.js")) -join "`n"
    if ($LASTEXITCODE) { throw 'Default-record Node execution failed' }
    foreach ($mode in @('typed', 'default')) {
        $arguments = @('--backend', 'mlir')
        if ($mode -eq 'typed') { $arguments += '--no-dynamic' }
        $arguments += @('--emit-mlir', (Join-Path $directory "default-$mode.mlir"), $defaultSource,
            (Join-Path $directory "default-$mode.dll"))
        & dotnet compiler/bin/Release/net10.0/tsnetc.dll @arguments
        if ($LASTEXITCODE) { throw "Default-record compilation failed: $mode" }
    }
    if ([IO.File]::ReadAllText((Join-Path $directory 'default-typed.mlir')) -cne
        [IO.File]::ReadAllText((Join-Path $directory 'default-default.mlir'))) {
        throw 'Default and --no-dynamic compilation emitted different default-record code'
    }
    foreach ($mode in @('typed', 'default')) {
        [IO.File]::WriteAllText((Join-Path $directory "default-$mode.runtimeconfig.json"), $runtimeConfig)
        $defaultActual = (& dotnet (Join-Path $directory "default-$mode.dll")) -join "`n"
        if ($LASTEXITCODE -or $defaultActual -cne $defaultExpected) {
            throw "$mode default-record output differs from Node.`nExpected:`n$defaultExpected`nActual:`n$defaultActual"
        }
    }
} finally { Pop-Location }
