$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $directory = Join-Path $env:TEMP "tsnet-string-primitive-coercion-$PID"
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $source = 'tests/mlir-string-primitive-coercion.ts'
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
    foreach ($spec in @(
        @{ Name = 'formatNumber'; Helper = '@__tsnet_number_text' },
        @{ Name = 'formatBoolean'; Helper = '@__tsnet_boolean_text' },
        @{ Name = 'formatString'; Helper = $null }
    )) {
        $body = [regex]::Match($ir, "(?ms)^  func.func @$($spec.Name)_f\d+\(.*?^  \}").Value
        if (!$body) { throw "Missing typed function $($spec.Name)" }
        if ($body.Contains('func.call @__tsnet_builtin')) { throw "$($spec.Name) uses generic builtin dispatch" }
        if ($spec.Helper -and !$body.Contains($spec.Helper)) { throw "$($spec.Name) lacks $($spec.Helper)" }
    }

    & tsc.cmd --strict --target ES2022 --module commonjs --outDir $directory $source
    if ($LASTEXITCODE) { throw 'Node reference compilation failed' }
    Copy-Item compiler/bin/Release/net10.0/tsnetc.runtimeconfig.json $runtimeConfig -Force
    Copy-Item compiler/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force
    $expected = ((& node (Join-Path $directory 'mlir-string-primitive-coercion.js')) -join "`n").Trim()
    foreach ($assembly in @($strict, $default)) {
        $actual = ((& dotnet exec --runtimeconfig $runtimeConfig $assembly) -join "`n").Trim()
        if ($LASTEXITCODE) { throw "Execution failed: $assembly" }
        if ($actual -cne $expected) { throw "Output differs from Node: $assembly`n$actual`n$expected" }
    }

    $unknownSource = 'tests/mlir-string-unknown-coercion.ts'
    $unknownStrict = Join-Path $directory 'unknown-strict.dll'
    $unknownDefault = Join-Path $directory 'unknown-default.dll'
    $unknownMlir = Join-Path $directory 'unknown-default.mlir'
    $oldErrorActionPreference = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    $rejection = (& dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic $unknownSource $unknownStrict 2>&1 | Out-String)
    $ErrorActionPreference = $oldErrorActionPreference
    if (!$LASTEXITCODE -or $rejection -notmatch 'Dynamic code is disabled') {
        throw "Expected unknown-value string coercion to require the dynamic path`n$rejection"
    }
    dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --emit-mlir $unknownMlir $unknownSource $unknownDefault
    if ($LASTEXITCODE) { throw 'Default unknown-value compilation failed' }
    & tsc.cmd --strict --target ES2022 --module commonjs --outDir $directory $unknownSource
    if ($LASTEXITCODE) { throw 'Unknown-value Node reference compilation failed' }
    $unknownExpected = ((& node (Join-Path $directory 'mlir-string-unknown-coercion.js')) -join "`n").Trim()
    $unknownActual = ((& dotnet exec --runtimeconfig $runtimeConfig $unknownDefault) -join "`n").Trim()
    if ($LASTEXITCODE) { throw 'Default unknown-value execution failed' }
    if ($unknownActual -cne $unknownExpected) {
        throw "Unknown-value output differs from Node`n$unknownActual`n$unknownExpected"
    }
    Write-Output 'Primitive string coercion checks passed'
}
finally { Pop-Location }
