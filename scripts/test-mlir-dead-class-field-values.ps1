$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
$directory = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-dead-class-field-' + [guid]::NewGuid().ToString('N'))
try {
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $compiler = 'compiler/bin/Release/net10.0/tsnetc.dll'
    $runtimeConfig = 'compiler/bin/Release/net10.0/tsnetc.runtimeconfig.json'
    Copy-Item 'compiler/bin/Release/net10.0/Tsnet.Runtime.dll' $directory

    tsc.cmd 'tests/mlir-dead-class-field-values.ts' --strict --target ES2022 --module ES2022 --outDir $directory
    if ($LASTEXITCODE) { throw 'TypeScript reference compilation failed' }
    $expected = ((& node (Join-Path $directory 'mlir-dead-class-field-values.js')) -join "`n").Trim()
    if ($LASTEXITCODE) { throw 'Node failed' }

    foreach ($mode in @('Default', 'NoDynamic')) {
        $options = if ($mode -eq 'NoDynamic') { @('--backend', 'mlir', '--no-dynamic') } else { @('--backend', 'mlir') }
        & dotnet $compiler @options --emit-mlir (Join-Path $directory "$mode.mlir") `
            'tests/mlir-dead-class-field-values.ts' (Join-Path $directory "$mode.dll")
        if ($LASTEXITCODE) { throw "$mode compilation failed" }
        $actual = ((& dotnet exec --runtimeconfig $runtimeConfig (Join-Path $directory "$mode.dll")) -join "`n").Trim()
        if ($LASTEXITCODE -or $actual -cne $expected) { throw "$mode output differs from Node" }
    }
    if ([IO.File]::ReadAllText((Join-Path $directory 'Default.mlir')) -cne
        [IO.File]::ReadAllText((Join-Path $directory 'NoDynamic.mlir'))) {
        throw 'Default and --no-dynamic emitted different MLIR'
    }
    Write-Output "Dead class field passed: $expected"
}
finally {
    if (Test-Path -LiteralPath $directory) { Remove-Item -LiteralPath $directory -Recurse -Force }
    Pop-Location
}
