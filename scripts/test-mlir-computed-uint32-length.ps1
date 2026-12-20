param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    if (-not $SkipBuild) {
        dotnet build compiler -c Release --nologo -v quiet -p:UseSharedCompilation=false
        if ($LASTEXITCODE) { throw 'Compiler build failed' }
        dotnet build runtime -c Release --nologo -v quiet -p:UseSharedCompilation=false
        if ($LASTEXITCODE) { throw 'Runtime build failed' }
    }
    $directory = 'artifacts/mlir-native/computed-uint32-length'
    [IO.Directory]::CreateDirectory((Join-Path $root $directory)) | Out-Null
    $source = 'tests/mlir-computed-uint32-length.ts'
    tsc.cmd $source --strict --target ES2022 --module commonjs --outDir "$directory/node"
    if ($LASTEXITCODE) { throw 'Node reference compilation failed' }
    foreach ($mode in @('typed', 'default')) {
        $options = @()
        if ($mode -eq 'typed') { $options = @('--no-dynamic') }
        dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir @options --emit-mlir "$directory/$mode.mlir" $source "$directory/$mode.dll"
        if ($LASTEXITCODE) { throw "$mode compilation failed" }
        '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}' |
            Set-Content "$directory/$mode.runtimeconfig.json"
    }
    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force
    $expected = (& node "$directory/node/mlir-computed-uint32-length.js") -join "`n"
    if ($LASTEXITCODE) { throw 'Node reference failed' }
    foreach ($mode in @('typed', 'default')) {
        $actual = (& dotnet "$directory/$mode.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw "$mode output differs from Node" }
    }
    $typed = [IO.File]::ReadAllText((Join-Path $root "$directory/typed.mlir"))
    $default = [IO.File]::ReadAllText((Join-Path $root "$directory/default.mlir"))
    if ($typed -cne $default -or -not $typed.Contains('call @__tsnet_new_uint32_array_number(') -or
        $typed.Contains('call @__tsnet_builtin(')) {
        throw 'The computed constructor did not use the same typed code in both modes'
    }
    $fallback = 'tests/mlir-uint32-array-source-fallback.ts'
    tsc.cmd $fallback --strict --target ES2022 --module commonjs --outDir "$directory/node"
    if ($LASTEXITCODE) { throw 'Fallback Node reference compilation failed' }
    try {
        dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic $fallback "$directory/array-source-typed.dll" 2>&1 | Out-Null
    } catch {
        # The unsupported array-source form is expected to fail in no-dynamic mode.
    }
    if ($LASTEXITCODE -eq 0) { throw 'Array-source constructor unexpectedly used the computed-length path' }
    dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir $fallback "$directory/array-source-default.dll"
    if ($LASTEXITCODE) { throw 'Array-source default compilation failed' }
    Copy-Item "$directory/default.runtimeconfig.json" "$directory/array-source-default.runtimeconfig.json" -Force
    $expectedFallback = (& node "$directory/node/mlir-uint32-array-source-fallback.js") -join "`n"
    $actualFallback = (& dotnet "$directory/array-source-default.dll") -join "`n"
    if ($LASTEXITCODE -or $actualFallback -cne $expectedFallback) { throw 'Array-source fallback differs from Node' }
    Write-Output 'Computed Uint32Array lengths match Node and use typed code in both modes.'
} finally { Pop-Location }
