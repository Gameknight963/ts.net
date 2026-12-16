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
    $previous = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $diagnostic = (& dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic $openSource "$directory/Rejected.dll" 2>&1) -join "`n"
        $status = $LASTEXITCODE
    } finally { $ErrorActionPreference = $previous }
    if ($status -eq 0 -or $diagnostic -notmatch 'Dynamic code is disabled') {
        throw 'An open byte-array parameter should remain rejected in typed-only mode'
    }
    & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir $openSource "$directory/Open.dll"
    if ($LASTEXITCODE) { throw 'Compatibility compilation failed for the open parameter' }
} finally { Pop-Location }
