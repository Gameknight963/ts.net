param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    if (-not $SkipBuild) {
        dotnet build compiler -c Release --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Compiler build failed.' }
    }
    $directory = 'artifacts/mlir-number-array-bitwise-read'
    [IO.Directory]::CreateDirectory((Join-Path $root $directory)) | Out-Null
    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force
    $config = Join-Path $directory 'App.runtimeconfig.json'
    [IO.File]::WriteAllText((Join-Path $root $config),
        '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')
    $source = 'tests/mlir-number-array-bitwise-read.ts'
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
        if ($LASTEXITCODE -or $actual -cne $expected) { throw "$mode output differs from Node: $actual; expected $expected" }
    }
    $typed = [IO.File]::ReadAllText((Join-Path $root "$directory/typed.mlir"))
    $default = [IO.File]::ReadAllText((Join-Path $root "$directory/default.mlir"))
    if ($typed -cne $default) { throw 'Typed and default modes emitted different MLIR.' }
    $decompiled = (& ilspycmd "$directory/typed.dll" -t Program) -join "`n"
    if ($LASTEXITCODE -or $decompiled -notmatch 'TypedNumberArray.ReadBits\(' -or
        $decompiled -notmatch 'TypedNumberArray.Read\(') {
        throw 'Bitwise reads or mixed numeric fallbacks did not use the expected helpers.'
    }

    $source = 'tests/mlir-typed-numeric-bitwise-index.ts'
    & tsc --strict --noEmit --target es2022 $source
    if ($LASTEXITCODE) { throw 'Integer-index TypeScript checking failed.' }
    $expected = (& node --experimental-strip-types $source) -join "`n"
    if ($LASTEXITCODE) { throw 'Integer-index Node execution failed.' }
    foreach ($mode in @('typed', 'default')) {
        $args = @('--backend', 'mlir', '--emit-mlir', "$directory/index-$mode.mlir")
        if ($mode -eq 'typed') { $args += '--no-dynamic' }
        $args += @($source, "$directory/index-$mode.dll")
        & dotnet compiler/bin/Release/net10.0/tsnetc.dll @args
        if ($LASTEXITCODE) { throw "$mode integer-index compilation failed." }
        $actual = (& dotnet exec --runtimeconfig $config "$directory/index-$mode.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw "$mode integer-index output differs from Node: $actual; expected $expected" }
    }
    $typed = [IO.File]::ReadAllText((Join-Path $root "$directory/index-typed.mlir"))
    $default = [IO.File]::ReadAllText((Join-Path $root "$directory/index-default.mlir"))
    if ($typed -cne $default) { throw 'Integer-index typed and default modes emitted different MLIR.' }
    $decompiled = (& ilspycmd "$directory/index-typed.dll" -t Program) -join "`n"
    if ($LASTEXITCODE -or $decompiled -notmatch 'TypedNumberArray.ReadBitsAt\(' -or
        $decompiled -notmatch 'TypedNumberArray.ReadBits\(') {
        throw 'Integer and general numeric keys did not use their respective helpers.'
    }
    'Bitwise number[] reads with integer and general keys match Node in both modes.'
} finally {
    Pop-Location
}
