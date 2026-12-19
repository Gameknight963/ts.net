param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    if (-not $SkipBuild) {
        dotnet build compiler -c Release --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Compiler build failed.' }
    }

    $directory = 'artifacts/mlir-empty-number-arrays'
    [IO.Directory]::CreateDirectory((Join-Path $root $directory)) | Out-Null
    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force
    $config = Join-Path $directory 'App.runtimeconfig.json'
    [IO.File]::WriteAllText((Join-Path $root $config),
        '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')

    $source = 'tests/mlir-typed-empty-number-array.ts'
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
    if ([regex]::Matches($typed, 'func.call @__tsnet_new_numeric_array\(').Count -lt 3 -or
        $typed -match 'func.call @__tsnet_array\(') {
        throw 'Local empty numeric arrays did not use typed storage.'
    }

    $fallback = 'tests/mlir-empty-number-array-fallback.ts'
    $fallbackExpected = (& node --experimental-strip-types $fallback) -join "`n"
    if ($LASTEXITCODE) { throw 'Node fallback execution failed.' }
    $ErrorActionPreference = 'Continue'
    try {
        & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic $fallback "$directory/fallback-typed.dll" 2> "$directory/fallback-error.txt"
        $fallbackStatus = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = 'Stop'
    }
    if ($fallbackStatus -eq 0) { throw 'Mixed or aliased array unexpectedly used typed storage.' }
    & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir $fallback "$directory/fallback-default.dll"
    if ($LASTEXITCODE) { throw 'Fallback compatibility compilation failed.' }
    $fallbackActual = (& dotnet exec --runtimeconfig $config "$directory/fallback-default.dll") -join "`n"
    if ($LASTEXITCODE -or $fallbackActual -cne $fallbackExpected) { throw 'Fallback output differs from Node.' }
    'Empty numeric array Node parity, paired code generation, and compatibility fallback pass.'
} finally {
    Pop-Location
}
