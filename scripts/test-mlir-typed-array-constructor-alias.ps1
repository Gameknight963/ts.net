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

    $directory = Join-Path $env:TEMP 'tsnet-mlir-typed-array-constructor-alias'
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $source = 'tests/mlir-typed-array-constructor-alias.ts'
    $shadowedSource = 'tests/mlir-typed-array-constructor-alias-shadowed.ts'
    $mixedSource = 'tests/mlir-typed-array-constructor-alias-mixed.ts'
    $nodeDirectory = Join-Path $directory 'node'
    tsc.cmd $source $shadowedSource $mixedSource --strict --target ES2022 --module ES2022 --outDir $nodeDirectory
    if ($LASTEXITCODE) { throw 'Node compilation failed' }
    $expected = (& node "$nodeDirectory/mlir-typed-array-constructor-alias.js") -join "`n"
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
    if ($typed -notmatch 'func\.call @__tsnet_new_uint8_array\(' -or
        $typed.Contains('func.call @__tsnet_construct(')) {
        throw 'Expected both constructor aliases to use typed byte-array construction'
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

    $previous = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $diagnostic = (& dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic $shadowedSource "$directory/Rejected.dll" 2>&1) -join "`n"
        $status = $LASTEXITCODE
    } finally { $ErrorActionPreference = $previous }
    if ($status -eq 0 -or $diagnostic -notmatch 'Dynamic code is disabled') {
        throw 'A shadowed constructor parameter should remain outside the builtin typed-array proof'
    }

    $mixedExpected = (& node "$nodeDirectory/mlir-typed-array-constructor-alias-mixed.js") -join "`n"
    if ($LASTEXITCODE) { throw 'Node failed for the mixed constructor alias case' }
    $mixedMlir = Join-Path $directory 'mixed.mlir'
    $mixedAssembly = Join-Path $directory 'mixed.dll'
    & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --emit-mlir $mixedMlir $mixedSource $mixedAssembly
    if ($LASTEXITCODE) { throw 'Default compilation failed for the mixed constructor alias case' }
    [IO.File]::WriteAllText((Join-Path $directory 'mixed.runtimeconfig.json'), $runtimeConfig)
    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force
    $mixedActual = (& dotnet $mixedAssembly) -join "`n"
    if ($LASTEXITCODE -or $mixedActual -cne $mixedExpected) {
        throw "Mixed constructor alias output differs from Node`nExpected:`n$mixedExpected`nActual:`n$mixedActual"
    }
    $previous = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $diagnostic = (& dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic $mixedSource (Join-Path $directory 'MixedRejected.dll') 2>&1) -join "`n"
        $status = $LASTEXITCODE
    } finally { $ErrorActionPreference = $previous }
    if ($status -eq 0 -or $diagnostic -notmatch 'Dynamic code is disabled') {
        throw 'Storing the constructor as a runtime value should still require compatibility mode'
    }
} finally { Pop-Location }
