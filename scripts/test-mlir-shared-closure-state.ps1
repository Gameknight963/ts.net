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

    $directory = Join-Path $env:TEMP 'tsnet-mlir-shared-closure-state'
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $source = 'tests/mlir-shared-closure-state.ts'
    $nodeDirectory = Join-Path $directory 'node'
    tsc.cmd $source --strict --target ES2022 --module commonjs --outDir $nodeDirectory
    if ($LASTEXITCODE) { throw 'Node compilation failed' }
    $expected = (& node "$nodeDirectory/mlir-shared-closure-state.js") -join "`n"
    if ($LASTEXITCODE) { throw 'Node execution failed' }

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
    if ($typed -notmatch 'clr_record_read' -or $typed -notmatch 'clr_record_write' -or
        $typed -match 'func\.call @__tsnet_(get|set|method|call|frame)_') {
        throw 'Expected captured state to use typed record fields and direct calls'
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

    $mutableSource = 'tests/mlir-closure-factory-mutable-capture.ts'
    $mutableNodeDirectory = Join-Path $directory 'mutable-node'
    tsc.cmd $mutableSource --strict --target ES2022 --module commonjs --outDir $mutableNodeDirectory
    if ($LASTEXITCODE) { throw 'Node compilation failed for mutable closure captures.' }
    $mutableExpected = (& node "$mutableNodeDirectory/mlir-closure-factory-mutable-capture.js") -join "`n"
    if ($LASTEXITCODE) { throw 'Node execution failed for mutable closure captures.' }
    foreach ($mode in @('typed', 'default')) {
        $arguments = @('--backend', 'mlir', '--emit-mlir', "$directory/mutable-$mode.mlir")
        if ($mode -eq 'typed') { $arguments += '--no-dynamic' }
        $arguments += @($mutableSource, "$directory/mutable-$mode.dll")
        & dotnet compiler/bin/Release/net10.0/tsnetc.dll @arguments
        if ($LASTEXITCODE) { throw "$mode compilation failed for mutable closure captures." }
    }
    $mutableTyped = [IO.File]::ReadAllText("$directory/mutable-typed.mlir")
    if ($mutableTyped -cne [IO.File]::ReadAllText("$directory/mutable-default.mlir")) {
        throw 'Default and typed-only compilation emitted different code for mutable closure captures.'
    }
    if ($mutableTyped -match 'func\.call @__tsnet_(get|set|method|call|frame)_') {
        throw 'Mutable closure captures used a runtime helper instead of typed closure fields.'
    }
    foreach ($mode in @('typed', 'default')) {
        [IO.File]::WriteAllText("$directory/mutable-$mode.runtimeconfig.json", $runtimeConfig)
        $actual = (& dotnet "$directory/mutable-$mode.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne $mutableExpected) {
            throw "$mode output for mutable closure captures differs from Node`nExpected:`n$mutableExpected`nActual:`n$actual"
        }
    }

    $aliasSource = 'tests/mlir-closure-factory-alias.ts'
    $previousErrorActionPreference = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $aliasStrict = @(& dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic $aliasSource "$directory/alias.strict.dll" 2>&1)
        $aliasStrictExitCode = $LASTEXITCODE
    }
    finally { $ErrorActionPreference = $previousErrorActionPreference }
    if ($aliasStrictExitCode -eq 0) { throw 'The aliased local closure factory unexpectedly passed with --no-dynamic.' }
    if (($aliasStrict -join "`n") -notmatch 'runtime lexical frame') {
        throw 'The aliased local closure factory was rejected for an unexpected reason.'
    }
    $recordRebindSource = 'tests/mlir-closure-factory-record-rebind.ts'
    try {
        $ErrorActionPreference = 'Continue'
        $recordRebindStrict = @(& dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic $recordRebindSource "$directory/record-rebind.strict.dll" 2>&1)
        $recordRebindExitCode = $LASTEXITCODE
    }
    finally { $ErrorActionPreference = $previousErrorActionPreference }
    if ($recordRebindExitCode -eq 0) { throw 'A rebound record capture unexpectedly passed with --no-dynamic.' }
    if (($recordRebindStrict -join "`n") -notmatch 'runtime lexical frame') {
        throw 'The rebound record capture was rejected for an unexpected reason.'
    }
    & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir $aliasSource "$directory/alias.default.dll"
    if ($LASTEXITCODE) { throw 'Compatibility compilation failed for the aliased local closure factory.' }
    $aliasNodeDirectory = Join-Path $directory 'alias-node'
    tsc.cmd $aliasSource --strict --target ES2022 --module commonjs --outDir $aliasNodeDirectory
    if ($LASTEXITCODE) { throw 'Node compilation failed for the aliased local closure factory.' }
    $aliasExpected = (& node "$aliasNodeDirectory/mlir-closure-factory-alias.js") -join "`n"
    if ($LASTEXITCODE) { throw 'Node execution failed for the aliased local closure factory.' }
    [IO.File]::WriteAllText("$directory/alias.default.runtimeconfig.json", $runtimeConfig)
    $aliasActual = (& dotnet "$directory/alias.default.dll") -join "`n"
    if ($LASTEXITCODE -or $aliasActual -cne $aliasExpected) {
        throw "Default mode for the aliased local closure factory differs from Node`nExpected:`n$aliasExpected`nActual:`n$aliasActual"
    }
    'An aliased local closure factory remains on the compatibility path.'
    $expected
} finally { Pop-Location }
