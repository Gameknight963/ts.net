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

    $directory = Join-Path $env:TEMP 'tsnet-mlir-empty-text-decoder'
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $source = 'tests/mlir-empty-text-decoder.ts'
    $exposedSource = 'tests/mlir-empty-text-decoder-exposed.ts'
    $nodeDirectory = Join-Path $directory 'node'
    tsc.cmd $source $exposedSource --strict --target ES2022 --module ES2022 --outDir $nodeDirectory
    if ($LASTEXITCODE) { throw 'Node compilation failed' }
    $expected = (& node "$nodeDirectory/mlir-empty-text-decoder.js") -join "`n"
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
    if ($typed -notmatch 'func\.call @__tsnet_decode_empty\(') {
        throw 'Expected the known empty byte array to use typed empty decoding'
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

    $exposedExpected = (& node "$nodeDirectory/mlir-empty-text-decoder-exposed.js") -join "`n"
    if ($LASTEXITCODE) { throw 'Node failed for the exposed array case' }
    foreach ($mode in @('typed', 'default')) {
        $arguments = @('--backend', 'mlir', '--emit-mlir', "$directory/exposed-$mode.mlir")
        if ($mode -eq 'typed') { $arguments += '--no-dynamic' }
        $arguments += @($exposedSource, "$directory/exposed-$mode.dll")
        & dotnet compiler/bin/Release/net10.0/tsnetc.dll @arguments
        if ($LASTEXITCODE) { throw "exposed $mode compilation failed" }
    }
    $exposedTyped = [IO.File]::ReadAllText("$directory/exposed-typed.mlir")
    if ($exposedTyped -cne [IO.File]::ReadAllText("$directory/exposed-default.mlir")) {
        throw 'Default and typed-only exposed-array compilation emitted different code'
    }
    if ($exposedTyped -match 'func\.call @__tsnet_decode_empty\(') {
        throw 'The compiler discarded a previously observed empty byte array'
    }
    foreach ($mode in @('typed', 'default')) {
        [IO.File]::WriteAllText("$directory/exposed-$mode.runtimeconfig.json", $runtimeConfig)
        $actual = (& dotnet "$directory/exposed-$mode.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne $exposedExpected) {
            throw "exposed $mode output differs from Node`nExpected:`n$exposedExpected`nActual:`n$actual"
        }
    }

} finally { Pop-Location }
