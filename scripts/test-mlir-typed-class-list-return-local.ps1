param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $repoRoot 'compiler/bin/Release/net10.0/tsnetc.dll'
$runtime = Join-Path $repoRoot 'runtime/bin/Release/net10.0/Tsnet.Runtime.dll'
$source = Join-Path $repoRoot 'tests/mlir-typed-class-list-return-local.ts'
$tempRoot = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-class-list-return-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempRoot | Out-Null
try {
    if (-not $SkipBuild) {
        & dotnet build (Join-Path $repoRoot 'compiler') -c Release --no-restore --nologo -v quiet
        if ($LASTEXITCODE -ne 0) { throw 'The compiler build failed.' }
        & dotnet build (Join-Path $repoRoot 'runtime') -c Release --no-restore --nologo -v quiet
        if ($LASTEXITCODE -ne 0) { throw 'The runtime build failed.' }
    }

    $nodeDir = Join-Path $tempRoot 'node'
    New-Item -ItemType Directory -Path $nodeDir | Out-Null
    & tsc $source --strict --target ES2022 --module ES2022 --outDir $nodeDir
    if ($LASTEXITCODE -ne 0) { throw 'TypeScript failed to prepare the Node reference.' }
    $expected = (& node (Join-Path $nodeDir 'mlir-typed-class-list-return-local.js')) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw 'Node failed to run the fixture.' }

    Copy-Item -LiteralPath $runtime -Destination $tempRoot
    $runtimeConfig = Join-Path $tempRoot 'runtimeconfig.json'
    [IO.File]::WriteAllText($runtimeConfig, '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')
    foreach ($mode in @('strict', 'default')) {
        $mlir = Join-Path $tempRoot "$mode.mlir"
        $assembly = Join-Path $tempRoot "$mode.dll"
        $arguments = @('--backend', 'mlir', '--emit-mlir', $mlir)
        if ($mode -eq 'strict') { $arguments += '--no-dynamic' }
        $arguments += @($source, $assembly)
        & dotnet $compiler @arguments
        if ($LASTEXITCODE -ne 0) { throw "$mode compilation failed." }
        $actual = (& dotnet exec --runtimeconfig $runtimeConfig $assembly) -join "`n"
        if ($LASTEXITCODE -ne 0 -or $actual -cne $expected) {
            throw "$mode output differed from Node.`nExpected:`n$expected`nActual:`n$actual"
        }
        Write-Output "$mode output matches Node: $actual"
    }

    $strictMlir = [IO.File]::ReadAllText((Join-Path $tempRoot 'strict.mlir'))
    $defaultMlir = [IO.File]::ReadAllText((Join-Path $tempRoot 'default.mlir'))
    if ($strictMlir -cne $defaultMlir) { throw 'Strict and default compilation emitted different MLIR.' }
    if ($strictMlir -notmatch 'tsnet\.clr_record_equal' -or
        $strictMlir -notmatch '!tsnet\.clr_record_list' -or
        $strictMlir -match 'func\.call @__tsnet_equal\(|func\.call @__tsnet_index_get\(') {
        throw 'Expected direct typed-list identity checks and no dynamic property lookup.'
    }
    Write-Output 'Strict and default MLIR match and compare typed list references directly.'
}
finally {
    Remove-Item -LiteralPath $tempRoot -Recurse -Force
}
