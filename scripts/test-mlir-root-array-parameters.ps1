param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    if (-not $SkipBuild) {
        dotnet build compiler -c Release --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Compiler build failed.' }
    }

    $directory = 'artifacts/mlir-root-array-parameters'
    [IO.Directory]::CreateDirectory((Join-Path $root $directory)) | Out-Null
    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force
    $config = Join-Path $directory 'App.runtimeconfig.json'
    [IO.File]::WriteAllText((Join-Path $root $config),
        '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')

    $source = 'tests/mlir-typed-root-array-parameters.ts'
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
    if ($typed -notmatch 'func\.func @closest_f\d+\([^\r\n]*!tsnet\.string_array' -or
        $typed -notmatch '__tsnet_read_string_array') {
        throw 'The closed string array parameter did not use typed storage.'
    }

    $escape = 'tests/mlir-root-array-parameter-escape.ts'
    $escapeExpected = (& node --experimental-strip-types $escape) -join "`n"
    if ($LASTEXITCODE) { throw 'Node escape execution failed.' }
    $ErrorActionPreference = 'Continue'
    try {
        & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic $escape "$directory/escape-typed.dll" 2> "$directory/escape-error.txt"
        $escapeStatus = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = 'Stop'
    }
    if ($escapeStatus -eq 0) { throw 'Escaping function unexpectedly used the closed parameter ABI.' }
    & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir $escape "$directory/escape-default.dll"
    if ($LASTEXITCODE) { throw 'Escape compatibility compilation failed.' }
    $escapeActual = (& dotnet exec --runtimeconfig $config "$directory/escape-default.dll") -join "`n"
    if ($LASTEXITCODE -or $escapeActual -cne $escapeExpected) { throw 'Escape compatibility output differs from Node.' }
    'Root array parameter Node parity, paired code generation, and escape fallback pass.'
} finally {
    Pop-Location
}
