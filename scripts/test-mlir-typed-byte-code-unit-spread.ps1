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

    $directory = Join-Path $env:TEMP 'tsnet-mlir-typed-byte-code-unit-spread'
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $source = 'tests/mlir-typed-byte-code-unit-spread.ts'
    $nodeDirectory = Join-Path $directory 'node'
    tsc.cmd $source --strict --target ES2022 --module commonjs --outDir $nodeDirectory
    if ($LASTEXITCODE) { throw 'Node compilation failed' }
    $expected = (& node "$nodeDirectory/mlir-typed-byte-code-unit-spread.js") -join "`n"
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
    if ($typed -notmatch 'func\.call @__tsnet_byte_code_units\(' -or
        $typed -notmatch 'func\.call @__tsnet_byte_view_code_units\(' -or
        $typed.Contains('func.call @__tsnet_call_function(') -or
        $typed.Contains('func.call @__tsnet_property_get(')) {
        throw 'Expected direct typed byte-array and byte-view code-unit calls'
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

    $custom = 'tests/mlir-typed-byte-code-unit-spread-custom-iterator.ts'
    $previous = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $diagnostic = (& dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic $custom "$directory/Rejected.dll" 2>&1) -join "`n"
        $status = $LASTEXITCODE
    } finally { $ErrorActionPreference = $previous }
    if ($status -eq 0 -or $diagnostic -notmatch 'Dynamic code is disabled') {
        throw 'A typed array with a custom iterator must not use the byte-code-unit fast path'
    }

    tsc.cmd $custom --strict --target ES2022 --module commonjs --outDir $nodeDirectory
    if ($LASTEXITCODE) { throw 'Custom-iterator Node compilation failed' }
    $customExpected = (& node "$nodeDirectory/mlir-typed-byte-code-unit-spread-custom-iterator.js") -join "`n"
    if ($LASTEXITCODE) { throw 'Custom-iterator Node run failed' }
    & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir $custom "$directory/Custom.dll"
    if ($LASTEXITCODE) { throw 'Compatibility compilation failed for the custom iterator' }
    [IO.File]::WriteAllText("$directory/Custom.runtimeconfig.json", $runtimeConfig)
    $customActual = (& dotnet "$directory/Custom.dll") -join "`n"
    if ($LASTEXITCODE -or $customActual -cne $customExpected) {
        throw "Compatibility output differs from Node`nExpected:`n$customExpected`nActual:`n$customActual"
    }

    $mixed = 'tests/mlir-typed-byte-code-unit-spread-mixed-return.ts'
    tsc.cmd $mixed --strict --target ES2022 --module commonjs --outDir $nodeDirectory
    if ($LASTEXITCODE) { throw 'Mixed-return Node compilation failed' }
    $mixedExpected = (& node "$nodeDirectory/mlir-typed-byte-code-unit-spread-mixed-return.js") -join "`n"
    if ($LASTEXITCODE) { throw 'Mixed-return Node run failed' }
    $previous = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $diagnostic = (& dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic $mixed "$directory/MixedRejected.dll" 2>&1) -join "`n"
        $status = $LASTEXITCODE
    } finally { $ErrorActionPreference = $previous }
    if ($status -eq 0 -or $diagnostic -notmatch 'Dynamic code is disabled') {
        throw 'A returned record with mixed byte-array and byte-view fields must stay on the compatibility path'
    }
    & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir $mixed "$directory/Mixed.dll"
    if ($LASTEXITCODE) { throw 'Compatibility compilation failed for the mixed return' }
    [IO.File]::WriteAllText("$directory/Mixed.runtimeconfig.json", $runtimeConfig)
    $mixedActual = (& dotnet "$directory/Mixed.dll") -join "`n"
    if ($LASTEXITCODE -or $mixedActual -cne $mixedExpected) {
        throw "Mixed-return compatibility output differs from Node`nExpected:`n$mixedExpected`nActual:`n$mixedActual"
    }
} finally { Pop-Location }
