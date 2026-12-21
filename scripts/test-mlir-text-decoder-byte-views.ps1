param([switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    if (-not $SkipBuild) {
        dotnet build compiler -c Release --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Compiler build failed' }
        dotnet build runtime -c Release --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Runtime build failed' }
    }

    $directory = Join-Path $env:TEMP 'tsnet-mlir-text-decoder-byte-views'
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $source = 'tests/mlir-typed-text-decoder-array-parameter.ts'
    $nodeDirectory = Join-Path $directory 'node'
    tsc.cmd $source --strict --target ES2022 --module commonjs --outDir $nodeDirectory
    if ($LASTEXITCODE) { throw 'Node compilation failed' }
    $expected = (& node "$nodeDirectory/mlir-typed-text-decoder-array-parameter.js") -join "`n"
    if ($LASTEXITCODE) { throw 'Node failed' }

    foreach ($mode in @('typed', 'default')) {
        $arguments = @('--backend', 'mlir', '--emit-mlir', "$directory/$mode.mlir")
        if ($mode -eq 'typed') { $arguments += '--no-dynamic' }
        $arguments += @($source, "$directory/$mode.dll")
        & dotnet compiler/bin/Release/net10.0/tsnetc.dll @arguments
        if ($LASTEXITCODE) { throw "$mode compilation failed" }
    }
    $typed = [IO.File]::ReadAllText("$directory/typed.mlir")
    if ($typed -cne [IO.File]::ReadAllText("$directory/default.mlir")) {
        throw 'Default and typed-only compilation emitted different code'
    }
    if ($typed -notmatch '!tsnet\.byte_view' -or
        $typed -notmatch 'func\.call @__tsnet_decode_view\(' -or
        $typed -notmatch 'func\.call @__tsnet_byte_view_code_units\(' -or
        $typed.Contains('func.call @__tsnet_call_function(') -or
        $typed.Contains('func.call @__tsnet_property_get(')) {
        throw 'Expected typed byte views for direct TextDecoder and byte-code-unit calls'
    }

    $runtimeConfig = '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}'
    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force
    foreach ($mode in @('typed', 'default')) {
        [IO.File]::WriteAllText("$directory/$mode.runtimeconfig.json", $runtimeConfig)
        $actual = (& dotnet "$directory/$mode.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) {
            throw "$mode output differs from Node`nExpected:`n$expected`nActual:`n$actual"
        }
    }

    $openSource = 'tests/mlir-typed-text-decoder-open-parameter.ts'
    $openNodeDirectory = Join-Path $directory 'open-node'
    tsc.cmd $openSource --strict --target ES2022 --module ES2022 --outDir $openNodeDirectory
    if ($LASTEXITCODE) { throw 'Node compilation failed for the open parameter' }
    $openExpected = (& node "$openNodeDirectory/mlir-typed-text-decoder-open-parameter.js") -join "`n"
    if ($LASTEXITCODE) { throw 'Node failed for the open parameter' }
    foreach ($mode in @('typed', 'default')) {
        $arguments = @('--backend', 'mlir', '--emit-mlir', "$directory/open-$mode.mlir")
        if ($mode -eq 'typed') { $arguments += '--no-dynamic' }
        $arguments += @($openSource, "$directory/open-$mode.dll")
        & dotnet compiler/bin/Release/net10.0/tsnetc.dll @arguments
        if ($LASTEXITCODE) { throw "$mode compilation failed for the open parameter" }
    }
    $openTyped = [IO.File]::ReadAllText("$directory/open-typed.mlir")
    if ($openTyped -cne [IO.File]::ReadAllText("$directory/open-default.mlir")) {
        throw 'Default and typed-only compilation emitted different code for the open parameter'
    }
    if ($openTyped -notmatch '!tsnet\.byte_view' -or
        $openTyped -notmatch 'func\.func @decode_f\d+\(%a\d+: !tsnet\.byte_view(?:,|\))' -or
        $openTyped -notmatch 'func\.call @__tsnet_decode_view\(' -or
        $openTyped.Contains('func.call @__tsnet_decode_bytes(') -or
        $openTyped.Contains('func.call @__tsnet_call_function(') -or
        $openTyped.Contains('func.call @__tsnet_property_get(')) {
        throw 'Expected a typed byte-view ABI for the open TextDecoder parameter'
    }
    foreach ($mode in @('typed', 'default')) {
        [IO.File]::WriteAllText("$directory/open-$mode.runtimeconfig.json", $runtimeConfig)
        $actual = (& dotnet "$directory/open-$mode.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne $openExpected) {
            throw "$mode open-parameter output differs from Node`nExpected:`n$openExpected`nActual:`n$actual"
        }
    }

    $fieldSource = 'tests/mlir-typed-text-decoder-class-field.ts'
    $fieldNodeDirectory = Join-Path $directory 'field-node'
    tsc.cmd $fieldSource --strict --target ES2022 --module commonjs --outDir $fieldNodeDirectory
    if ($LASTEXITCODE) { throw 'Node compilation failed for the TextDecoder field' }
    $fieldExpected = (& node "$fieldNodeDirectory/mlir-typed-text-decoder-class-field.js") -join "`n"
    if ($LASTEXITCODE) { throw 'Node failed for the TextDecoder field' }
    foreach ($mode in @('typed', 'default')) {
        $arguments = @('--backend', 'mlir', '--emit-mlir', "$directory/field-$mode.mlir")
        if ($mode -eq 'typed') { $arguments += '--no-dynamic' }
        $arguments += @($fieldSource, "$directory/field-$mode.dll")
        & dotnet compiler/bin/Release/net10.0/tsnetc.dll @arguments
        if ($LASTEXITCODE) { throw "$mode compilation failed for the TextDecoder field" }
    }
    $fieldTyped = [IO.File]::ReadAllText("$directory/field-typed.mlir")
    if ($fieldTyped -cne [IO.File]::ReadAllText("$directory/field-default.mlir")) {
        throw 'Default and typed-only compilation emitted different code for the TextDecoder field'
    }
    if ($fieldTyped.Contains('func.call @__tsnet_resolve_this(') -or
        $fieldTyped.Contains('func.call @__tsnet_property_get(') -or
        $fieldTyped -notmatch 'func\.call @__tsnet_decode_bytes\(') {
        throw 'Expected a direct typed TextDecoder field and byte decode'
    }
    foreach ($mode in @('typed', 'default')) {
        [IO.File]::WriteAllText("$directory/field-$mode.runtimeconfig.json", $runtimeConfig)
        $actual = (& dotnet "$directory/field-$mode.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne $fieldExpected) {
            throw "$mode TextDecoder field output differs from Node`nExpected:`n$fieldExpected`nActual:`n$actual"
        }
    }

    foreach ($name in @('any-write', 'escape', 'prototype')) {
        $unsafeSource = "tests/mlir-typed-text-decoder-class-field-$name.ts"
        $unsafeNodeDirectory = Join-Path $directory "$name-node"
        tsc.cmd $unsafeSource --strict --target ES2022 --module commonjs --outDir $unsafeNodeDirectory
        if ($LASTEXITCODE) { throw "Node compilation failed for the $name decoder-field case" }
        $unsafeExpected = (& node "$unsafeNodeDirectory/mlir-typed-text-decoder-class-field-$name.js") -join "`n"
        if ($LASTEXITCODE) { throw "Node failed for the $name decoder-field case" }

        $strictProcess = Start-Process -FilePath 'dotnet' -ArgumentList @(
            'compiler/bin/Release/net10.0/tsnetc.dll', '--backend', 'mlir', '--no-dynamic',
            $unsafeSource, "$directory/$name-strict.dll") -Wait -PassThru -NoNewWindow `
            -RedirectStandardOutput "$directory/$name-strict.stdout" `
            -RedirectStandardError "$directory/$name-strict.stderr"
        if ($strictProcess.ExitCode -eq 0) { throw "The unsafe $name decoder-field case was accepted by --no-dynamic" }

        & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --emit-mlir "$directory/$name-default.mlir" `
            $unsafeSource "$directory/$name-default.dll"
        if ($LASTEXITCODE) { throw "Default compilation failed for the $name decoder-field case" }
        $unsafeMlir = [IO.File]::ReadAllText("$directory/$name-default.mlir")
        if (-not $unsafeMlir.Contains('func.call @__tsnet_resolve_this(') -and
            -not $unsafeMlir.Contains('func.call @__tsnet_property_get(')) {
            throw "The $name decoder-field case did not retain compatibility code"
        }
        [IO.File]::WriteAllText("$directory/$name-default.runtimeconfig.json", $runtimeConfig)
        $unsafeActual = (& dotnet "$directory/$name-default.dll") -join "`n"
        if ($LASTEXITCODE -or $unsafeActual -cne $unsafeExpected) {
            throw "Default $name decoder-field output differs from Node`nExpected:`n$unsafeExpected`nActual:`n$unsafeActual"
        }
    }
} finally { Pop-Location }
