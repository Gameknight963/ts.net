param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    if (-not $SkipBuild) {
        dotnet build compiler -c Release --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Compiler build failed.' }
        dotnet build runtime -c Release --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Runtime build failed.' }
    }
    $directory = 'artifacts/mlir-bounded-char-code'
    [IO.Directory]::CreateDirectory((Join-Path $root $directory)) | Out-Null
    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force
    $config = Join-Path $directory 'App.runtimeconfig.json'
    [IO.File]::WriteAllText((Join-Path $root $config),
        '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')

    $source = 'tests/mlir-bounded-char-code.ts'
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
    function Body([string]$name) {
        $pattern = '(?s)func.func @' + [regex]::Escape($name) + '[^\n]*\{(.*?)\n  \}'
        return [regex]::Match($typed, $pattern).Groups[1].Value
    }
    if ((Body 'forward') -notmatch '__tsnet_read_char_code_at_bounded_int' -or
        (Body 'backward') -notmatch '__tsnet_read_char_code_at_bounded\(' -or
        (Body 'prefixDecrement') -match '__tsnet_read_char_code_at_bounded' -or
        (Body 'changedReceiver') -match '__tsnet_read_char_code_at_bounded' -or
        (Body 'changedCounter') -match '__tsnet_read_char_code_at_bounded' -or
        (Body 'fractional') -match '__tsnet_read_char_code_at_bounded' -or
        (Body 'changedBackwardReceiver') -match '__tsnet_read_char_code_at_bounded' -or
        (Body 'changedBackwardCounter') -match '__tsnet_read_char_code_at_bounded' -or
        (Body 'conditionalBackwardCounter') -match '__tsnet_read_char_code_at_bounded' -or
        (Body 'capturedBackwardCounter') -match '__tsnet_read_char_code_at_bounded' -or
        (Body 'bitwiseTable') -notmatch '__tsnet_read_char_code_at_bounded_i32' -or
        (Body 'bitwiseTable') -notmatch '__tsnet_read_uint32_bits_at' -or
        (Body 'bitwiseTable') -notmatch '__tsnet_write_uint32_bits_at') {
        throw 'Bounded character reads or fallback used the wrong helper.'
    }
    'Bounded character reads match Node; unsafe indexes retain the ordinary helper.'
} finally {
    Pop-Location
}
