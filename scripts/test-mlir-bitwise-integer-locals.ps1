$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $directory = Join-Path $env:TEMP "tsnet-bitwise-integer-locals-$PID"
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $source = 'tests/mlir-bitwise-integer-locals.ts'
    $strict = Join-Path $directory 'strict.dll'
    $default = Join-Path $directory 'default.dll'
    $strictMlir = Join-Path $directory 'strict.mlir'
    $defaultMlir = Join-Path $directory 'default.mlir'
    $runtimeConfig = Join-Path $directory 'app.runtimeconfig.json'

    dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic --emit-mlir $strictMlir $source $strict
    if ($LASTEXITCODE) { throw 'Strict compilation failed' }
    dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --emit-mlir $defaultMlir $source $default
    if ($LASTEXITCODE) { throw 'Default compilation failed' }
    if ([IO.File]::ReadAllText($strictMlir) -cne [IO.File]::ReadAllText($defaultMlir)) {
        throw 'Strict and default compilation emitted different MLIR'
    }

    $ir = [IO.File]::ReadAllText($strictMlir)
    $rotate = [regex]::Match($ir, '(?ms)^  func.func @rotateBits_f\d+\(.*?^  \}').Value
    $fractional = [regex]::Match($ir, '(?ms)^  func.func @fractionalWrite_f\d+\(.*?^  \}').Value
    $visibleUnsigned = [regex]::Match($ir, '(?ms)^  func.func @visibleUnsignedAssignment_f\d+\(.*?^  \}').Value
    $foldedConstants = [regex]::Match($ir, '(?ms)^  func.func @foldedIntegerConstants_f\d+\(.*?^  \}').Value
    $wideInteger = [regex]::Match($ir, '(?ms)^  func.func @wideIntegerLocal_f\d+\(.*?^  \}').Value
    $arrayRead = [regex]::Match($ir, '(?ms)^  func.func @bitwiseArrayRead_f\d+\(.*?^  \}').Value
    $capturedShifts = [regex]::Match($ir, '(?ms)^  func.func @capturedByteShifts_f\d+\(.*?^  \}').Value
    $capturedHash = [regex]::Match($ir, '(?ms)^  func.func @hash_f\d+\(.*?^  \}').Value
    if (!$rotate.Contains('memref<1xi32>')) { throw 'Expected bitwise-only state in an i32 local' }
    if (!$fractional.Contains('memref<1xf64>')) { throw 'Expected fractional state to retain f64 storage' }
    if (!$visibleUnsigned.Contains('memref<1xf64>')) { throw 'Expected an observed unsigned assignment result to retain f64 storage' }
    if ($foldedConstants.Contains('@__tsnet_int32')) { throw 'Expected in-range numeric constants to fold to i32' }
    if (!$wideInteger.Contains('@__tsnet_int32')) { throw 'Expected out-of-range numeric constants to retain the runtime conversion' }
    if (!$arrayRead.Contains('@__tsnet_read_uint32_bits')) { throw 'Expected bitwise-only Uint32Array reads to retain integer bits' }
    if ($arrayRead.Contains('@__tsnet_read_uint32_array')) { throw 'Expected bitwise-only Uint32Array reads to avoid number boxing' }
    if (!$capturedShifts.Contains('memref<1xi32>')) { throw 'Expected captured bitwise-only state to use i32 storage' }
    if (!$capturedHash.Contains('i32') -or !$capturedHash.Contains('arith.shli')) { throw 'Expected captured integer state to reach bitwise lowering as i32' }

    & tsc.cmd --strict --target ES2022 --module commonjs --outDir $directory $source
    if ($LASTEXITCODE) { throw 'Node reference compilation failed' }
    Copy-Item compiler/bin/Release/net10.0/tsnetc.runtimeconfig.json $runtimeConfig -Force
    Copy-Item compiler/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force
    $expected = ((& node (Join-Path $directory 'mlir-bitwise-integer-locals.js')) -join "`n").Trim()
    foreach ($assembly in @($strict, $default)) {
        $actual = ((& dotnet exec --runtimeconfig $runtimeConfig $assembly) -join "`n").Trim()
        if ($LASTEXITCODE) { throw "Execution failed: $assembly" }
        if ($actual -cne $expected) { throw "Output differs from Node: $assembly`n$actual`n$expected" }
    }
    Write-Output 'Bitwise integer local checks passed'
}
finally { Pop-Location }
