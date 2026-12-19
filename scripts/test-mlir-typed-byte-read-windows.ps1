param([switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $native = 'artifacts/mlir-native/build/Release/tsnet_mlir.dll'
    if (-not $SkipBuild) {
        cmake --build artifacts/mlir-native/build --config Release --parallel 2
        if ($LASTEXITCODE) { throw 'Native backend build failed' }
        dotnet build compiler -c Release --nologo -v quiet -m:1 -p:UseSharedCompilation=false
        if ($LASTEXITCODE) { throw 'Compiler build failed' }
        dotnet build runtime -c Release --nologo -v quiet -m:1 -p:UseSharedCompilation=false
        if ($LASTEXITCODE) { throw 'Runtime build failed' }
        dotnet build tests/mlir-bridge -c Release --nologo -v quiet -m:1 -p:UseSharedCompilation=false
        if ($LASTEXITCODE) { throw 'MLIR bridge build failed' }
    }
    Copy-Item $native compiler/bin/Release/net10.0/tsnet_mlir.dll -Force
    Copy-Item $native tests/mlir-bridge/bin/Release/net10.0/tsnet_mlir.dll -Force

    $destination = 'artifacts/mlir-native/typed-byte-read-windows'
    [IO.Directory]::CreateDirectory($destination) | Out-Null
    $source = 'tests/mlir-typed-byte-read-windows.ts'
    tsc.cmd $source --strict --target ES2022 --module commonjs --outDir "$destination/node"
    if ($LASTEXITCODE) { throw 'Node reference compilation failed' }
    foreach ($mode in @('strict', 'default')) {
        $options = @()
        if ($mode -eq 'strict') { $options = @('--no-dynamic') }
        dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir @options --emit-mlir "$destination/$mode.mlir" $source "$destination/$mode.dll"
        if ($LASTEXITCODE) { throw "$mode compilation failed" }
        '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}' |
            Set-Content "$destination/$mode.runtimeconfig.json"
    }
    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $destination -Force
    $expected = (& node "$destination/node/mlir-typed-byte-read-windows.js") -join "`n"
    if ($LASTEXITCODE) { throw 'Node reference failed' }
    foreach ($mode in @('strict', 'default')) {
        $actual = (& dotnet "$destination/$mode.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw "$mode output differs from Node" }
    }
    if ((Get-FileHash "$destination/strict.mlir").Hash -ne
        (Get-FileHash "$destination/default.mlir").Hash) {
        throw 'Strict and default modes emitted different MLIR'
    }
    dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll --optimize "$destination/strict.mlir" "$destination/optimized.mlir" typed
    if ($LASTEXITCODE) { throw 'MLIR optimization failed' }
    $optimized = [IO.File]::ReadAllText("$destination/optimized.mlir")
    if ($optimized.Contains('tsnet.skip_byte_window_guard')) { throw 'Byte-read guard marker survived optimization' }
    foreach ($name in @('hash3', 'wide', 'reverse', 'optional')) {
        $body = [regex]::Match($optimized, "(?ms)^  func.func (?:private )?@${name}_f\d+\(.*?^  \}").Value
        if (-not $body.Contains('call @__tsnet_typed_byte_window_position(') -or
            -not $body.Contains('call @__tsnet_read_typed_byte_at(') -or
            -not $body.Contains('call @__tsnet_uint8_read_int(')) {
            throw "$name lacks a guarded direct path and original fallback"
        }
    }
    foreach ($name in @('mutationBetween', 'callBetween')) {
        $body = [regex]::Match($optimized, "(?ms)^  func.func (?:private )?@${name}_f\d+\(.*?^  \}").Value
        if (-not $body -or $body.Contains('call @__tsnet_typed_byte_window_position(')) {
            throw "$name grouped reads across a mutation"
        }
    }
    dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic --emit-mlir "$destination/proven.mlir" tests/codegen-quality/bytearraywindows.ts "$destination/proven.dll"
    if ($LASTEXITCODE) { throw 'Provable byte loop compilation failed' }
    dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll --optimize "$destination/proven.mlir" "$destination/proven-optimized.mlir" typed
    if ($LASTEXITCODE) { throw 'Provable byte loop optimization failed' }
    $proven = [regex]::Match([IO.File]::ReadAllText("$destination/proven-optimized.mlir"),
        '(?ms)^  func.func (?:private )?@hashWindows_f\d+\(.*?^  \}').Value
    if ([IO.File]::ReadAllText("$destination/proven-optimized.mlir").Contains('tsnet.skip_byte_window_guard')) {
        throw 'Proven byte-read marker survived optimization'
    }
    if (-not $proven.Contains('call @__tsnet_read_typed_byte_at(') -or
        $proven.Contains('call @__tsnet_typed_byte_window_position(')) {
        throw 'An already proven byte loop acquired a runtime guard'
    }
    Write-Output 'Typed byte windows match Node in both modes and retain fallbacks.'
}
finally { Pop-Location }
