$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $directory = Join-Path $env:TEMP 'tsnet-mlir-default-union-record-list'
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $nodeDirectory = Join-Path $directory 'node'
    [IO.Directory]::CreateDirectory($nodeDirectory) | Out-Null
    [IO.File]::WriteAllText((Join-Path $nodeDirectory 'package.json'), '{"type":"commonjs"}')
    $source = 'tests/mlir-typed-method-default-union-record-list.ts'

    tsc.cmd $source --strict --target ES2022 --module commonjs --outDir $nodeDirectory
    if ($LASTEXITCODE) { throw 'Node compilation failed' }
    $expected = (& node (Join-Path $nodeDirectory 'mlir-typed-method-default-union-record-list.js')) -join "`n"
    if ($LASTEXITCODE) { throw 'Node execution failed' }

    foreach ($mode in @('typed', 'default')) {
        $arguments = @('--backend', 'mlir', '--emit-mlir', (Join-Path $directory "$mode.mlir"))
        if ($mode -eq 'typed') { $arguments += '--no-dynamic' }
        $arguments += @($source, (Join-Path $directory "$mode.dll"))
        & dotnet compiler/bin/Release/net10.0/tsnetc.dll @arguments
        if ($LASTEXITCODE) { throw "$mode compilation failed" }
    }
    $typedMlir = [IO.File]::ReadAllText((Join-Path $directory 'typed.mlir'))
    if ($typedMlir -cne [IO.File]::ReadAllText((Join-Path $directory 'default.mlir'))) {
        throw 'Default and typed-only compilation emitted different code'
    }
    $method = [regex]::Match($typedMlir, '(?ms)^  func\.func private @Tokenizer_tokens_f\d+\(.*?^  \}').Value
    if (!$method -or $method -notmatch '!tsnet\.clr_record_list<' -or
        $method -match 'tsnet\.make_function|func\.call @__tsnet_(call_function|property_get)') {
        throw 'Expected the defaulted union list method to use typed list storage and calls'
    }

    $runtimeConfig = '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}'
    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force
    foreach ($mode in @('typed', 'default')) {
        [IO.File]::WriteAllText((Join-Path $directory "$mode.runtimeconfig.json"), $runtimeConfig)
        $actual = (& dotnet (Join-Path $directory "$mode.dll")) -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) {
            throw "$mode output differs from Node`nExpected:`n$expected`nActual:`n$actual"
        }
    }

    $escape = Join-Path $directory 'escape.ts'
    [IO.File]::WriteAllText($escape, @'
type Token = { type: "space"; raw: string } | { type: "text"; raw: string; text: string };
function consume(value: unknown): void { console.log(value); }
class Tokenizer { tokens(items: Token[] = []): Token[] { consume(items); return items; } }
new Tokenizer().tokens();
'@)
    $previous = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $diagnostic = (& dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic `
            $escape (Join-Path $directory 'Escape.dll') 2>&1) -join "`n"
        $status = $LASTEXITCODE
    } finally { $ErrorActionPreference = $previous }
    if ($status -eq 0 -or $diagnostic -notmatch 'Dynamic code is disabled') {
        throw 'Expected the unknown-value escape to remain unsupported in --no-dynamic mode'
    }

    Write-Host "PASS defaulted union record lists vs Node: $expected"
} finally { Pop-Location }
