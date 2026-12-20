param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    if (-not $SkipBuild) {
        dotnet build compiler -c Release --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Compiler build failed' }
        dotnet build runtime -c Release --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Runtime build failed' }
    }
    $directory = 'artifacts/mlir-native/local-bit-arrays-test'
    [IO.Directory]::CreateDirectory((Join-Path $root $directory)) | Out-Null
    $source = 'tests/mlir-local-bit-arrays.ts'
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
    $expected = (& node "$directory/node/mlir-local-bit-arrays.js") -join "`n"
    if ($LASTEXITCODE) { throw 'Node reference failed' }
    foreach ($mode in @('typed', 'default')) {
        $actual = (& dotnet "$directory/$mode.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw "$mode output differs from Node" }
    }
    $typed = [IO.File]::ReadAllText((Join-Path $root "$directory/typed.mlir"))
    $default = [IO.File]::ReadAllText((Join-Path $root "$directory/default.mlir"))
    if ($typed -cne $default -or -not $typed.Contains('call @__tsnet_new_bit_array(') -or
        -not $typed.Contains('call @__tsnet_read_bit_array_at(') -or
        -not $typed.Contains('call @__tsnet_new_numeric_array(')) {
        throw 'The proved arrays or their numeric fallbacks used the wrong representation'
    }
    Write-Output 'Local bitwise arrays match Node and use the same typed code in both modes.'
} finally { Pop-Location }
