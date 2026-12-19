param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $native = Join-Path $root 'artifacts/mlir-native/build/Release/tsnet_mlir.dll'
    if (-not $SkipBuild) {
        & "$PSScriptRoot/test-mlir-bridge.ps1"
        if ($LASTEXITCODE) { throw 'MLIR bridge checks failed.' }
        dotnet build compiler -c Release --nologo -v quiet "-p:TsnetMlirNativeLibrary=$native"
        if ($LASTEXITCODE) { throw 'Compiler build failed.' }
    }

    $source = 'tests/mlir-typed-static-read-reuse.ts'
    $directory = 'artifacts/mlir-static-reads'
    [IO.Directory]::CreateDirectory((Join-Path $root $directory)) | Out-Null
    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force
    $config = Join-Path $directory 'App.runtimeconfig.json'
    [IO.File]::WriteAllText((Join-Path $root $config),
        '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')
    $expected = (& node --experimental-strip-types $source) -join "`n"
    if ($LASTEXITCODE) { throw 'Node execution failed.' }
    foreach ($mode in @('typed', 'default')) {
        $args = @('--backend', 'mlir', '--emit-mlir', "$directory/$mode.mlir")
        if ($mode -eq 'typed') { $args += '--no-dynamic' }
        $args += @($source, "$directory/$mode.dll")
        & dotnet compiler/bin/Release/net10.0/tsnetc.dll @args
        if ($LASTEXITCODE) { throw "$mode compilation failed." }
        $actual = (& dotnet exec --runtimeconfig $config "$directory/$mode.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw "$mode output differs from Node." }
    }
    $typed = [IO.File]::ReadAllText((Join-Path $root "$directory/typed.mlir"))
    $default = [IO.File]::ReadAllText((Join-Path $root "$directory/default.mlir"))
    if ($typed -cne $default) { throw 'Typed and default modes emitted different MLIR.' }

    $optimizeArgs = @('--optimize', "$directory/typed.mlir", "$directory/reused.mlir",
        'builtin.module(tsnet-reuse-static-reads)')
    & dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll @optimizeArgs
    if ($LASTEXITCODE) { throw 'Static-read pass failed.' }
    $optimized = [IO.File]::ReadAllText((Join-Path $root "$directory/reused.mlir"))
    $sum = [regex]::Match($optimized, '(?s)func.func @sum_f\d+\(\).*?\n  \}').Value
    $changing = [regex]::Match($optimized, '(?s)func.func @changeAndRead_f\d+\(\).*?\n  \}').Value
    if ([regex]::Matches($sum, 'tsnet.static_read').Count -ne 1 -or
        [regex]::Matches($changing, 'tsnet.static_read').Count -lt 2 -or
        $changing -notmatch 'tsnet.static_write') {
        throw 'Immutable reads were not reused or mutable reads lost their checks.'
    }

    $reinitialization = @'
module {
  func.func @__tsnet_body() -> !tsnet.number {
    %before = "tsnet.static_read"() {slot = "1"} : () -> !tsnet.number
    "tsnet.static_reset"() {slot = "1"} : () -> ()
    %after = "tsnet.static_read"() {slot = "1"} : () -> !tsnet.number
    return %after : !tsnet.number
  }
}
'@
    [IO.File]::WriteAllText((Join-Path $root "$directory/reinitialization.mlir"), $reinitialization)
    $reinitArgs = @('--optimize', "$directory/reinitialization.mlir", "$directory/reinitialization-after.mlir",
        'builtin.module(tsnet-reuse-static-reads)')
    & dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll @reinitArgs
    if ($LASTEXITCODE) { throw 'Module reinitialization check failed.' }
    $reinitOutput = [IO.File]::ReadAllText((Join-Path $root "$directory/reinitialization-after.mlir"))
    if ([regex]::Matches($reinitOutput, 'tsnet.static_read').Count -ne 2) {
        throw 'A module read was reused across a reset.'
    }
    'Node parity, paired MLIR, immutable reuse, and mutable and reset fallbacks pass.'
} finally {
    Pop-Location
}
