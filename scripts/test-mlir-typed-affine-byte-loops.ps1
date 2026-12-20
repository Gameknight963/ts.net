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
    $directory = 'artifacts/mlir-native/typed-affine-byte-loops'
    [IO.Directory]::CreateDirectory((Join-Path $root $directory)) | Out-Null
    $source = 'tests/mlir-typed-affine-byte-loops.ts'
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
    $expected = (& node "$directory/node/mlir-typed-affine-byte-loops.js") -join "`n"
    if ($LASTEXITCODE) { throw 'Node reference failed' }
    foreach ($mode in @('typed', 'default')) {
        $actual = (& dotnet "$directory/$mode.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw "$mode output differs from Node" }
    }
    $typed = [IO.File]::ReadAllText((Join-Path $root "$directory/typed.mlir"))
    $default = [IO.File]::ReadAllText((Join-Path $root "$directory/default.mlir"))
    if ($typed -cne $default) { throw 'Typed and default modes emitted different MLIR' }
    $window = [regex]::Match($typed, '(?ms)^  func.func (?:private )?@windowSum_f\d+\(.*?^  \}').Value
    $single = [regex]::Match($typed, '(?ms)^  func.func (?:private )?@singleSum_f\d+\(.*?^  \}').Value
    $changing = [regex]::Match($typed, '(?ms)^  func.func (?:private )?@changingArray_f\d+\(.*?^  \}').Value
    if (-not $window.Contains('arith.subi ') -or -not $window.Contains('arith.addi ') -or
        -not $single.Contains('arith.addi ') -or -not $changing.Contains('arith.addf ')) {
        throw 'Affine byte loop or reassigned-array fallback used the wrong counter'
    }
    $bridge = "$directory/bridge"
    [IO.Directory]::CreateDirectory((Join-Path $root $bridge)) | Out-Null
    foreach ($file in @('MlirBridge.Tests.dll', 'MlirBridge.Tests.deps.json',
            'MlirBridge.Tests.runtimeconfig.json', 'Tsnet.Mlir.dll', 'Tsnet.Runtime.dll')) {
        Copy-Item -LiteralPath "tests/mlir-bridge/bin/Release/net10.0/$file" -Destination $bridge -Force
    }
    Copy-Item -LiteralPath 'artifacts/mlir-native/build/Release/tsnet_mlir.dll' -Destination $bridge -Force
    dotnet "$bridge/MlirBridge.Tests.dll" --optimize "$directory/typed.mlir" "$directory/optimized.mlir" typed
    if ($LASTEXITCODE) { throw 'MLIR optimization failed' }
    $optimized = [IO.File]::ReadAllText((Join-Path $root "$directory/optimized.mlir"))
    $fast = [regex]::Match($optimized, '(?ms)^  func.func (?:private )?@windowSum_f\d+\(.*?^  \}').Value
    $overrun = [regex]::Match($optimized, '(?ms)^  func.func (?:private )?@overrun_f\d+\(.*?^  \}').Value
    if ([regex]::Matches($fast, 'call @__tsnet_read_typed_byte_at\(').Count -ne 3 -or
        $fast.Contains('call @__tsnet_uint8_read_index(') -or
        -not $overrun.Contains('call @__tsnet_uint8_read_index(') -or
        $overrun.Contains('call @__tsnet_read_typed_byte_at(')) {
        throw 'The byte bounds proof accepted an out-of-range read or missed a bounded window'
    }
    Write-Output 'Affine byte loops match Node and retain the reassigned-array fallback.'
} finally { Pop-Location }
