param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    if (-not $SkipBuild) {
        dotnet build compiler -c Release --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Compiler build failed.' }
    }
    $directory = 'artifacts/mlir-string-length-integer-loops'
    [IO.Directory]::CreateDirectory((Join-Path $root $directory)) | Out-Null
    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force
    $config = Join-Path $directory 'App.runtimeconfig.json'
    [IO.File]::WriteAllText((Join-Path $root $config),
        '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')

    $source = 'tests/mlir-string-length-integer-loop.ts'
    & tsc --strict --noEmit --target es2022 $source
    if ($LASTEXITCODE) { throw 'TypeScript checking failed.' }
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
    $fast = [regex]::Match($typed, '(?s)func.func @sumCodes[^\n]*\{(.*?)\n  \}').Groups[1].Value
    $snapshot = [regex]::Match($typed, '(?s)func.func @snapshotLength[^\n]*\{(.*?)\n  \}').Groups[1].Value
    $fallback = [regex]::Match($typed, '(?s)func.func @mutableLength[^\n]*\{(.*?)\n  \}').Groups[1].Value
    $record = [regex]::Match($typed, '(?s)func.func @recordLength[^\n]*\{(.*?)\n  \}').Groups[1].Value
    $positions = [regex]::Match($typed, '(?s)func.func @characterPositions[^\n]*\{(.*?)\n  \}').Groups[1].Value
    $integerPositions = [regex]::Match($typed, '(?s)func.func @integerPosition[^\n]*\{(.*?)\n  \}').Groups[1].Value
    if ($fast -notmatch 'arith.addi .* : i32' -or $snapshot -notmatch 'arith.addi .* : i32' -or
        $fallback -notmatch 'arith.addf .* : f64' -or $record -notmatch 'arith.addf .* : f64' -or
        $fast -notmatch 'func.call @__tsnet_read_char_code_at_int' -or
        $integerPositions -notmatch 'func.call @__tsnet_read_char_code_at_int' -or
        $positions -notmatch 'func.call @__tsnet_read_char_code_at\(') {
        throw 'String length loops or mutable fallback used the wrong counter representation.'
    }
    'String length integer loops preserve Node behavior and paired typed code generation.'
} finally {
    Pop-Location
}
