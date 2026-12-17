$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $repoRoot 'compiler/bin/Release/net10.0/tsnetc.dll'
$runtime = Join-Path $repoRoot 'compiler/bin/Release/net10.0/Tsnet.Runtime.dll'
$source = Join-Path $repoRoot 'tests/mlir-typed-record-map-output-layout.ts'
$tempRoot = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-record-map-output-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempRoot | Out-Null
try {
    Copy-Item -LiteralPath $runtime -Destination $tempRoot
    [IO.File]::WriteAllText((Join-Path $tempRoot 'runtimeconfig.json'),
        '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')
    $nodeDirectory = Join-Path $tempRoot 'node'
    & tsc $source --strict --target ES2022 --module commonjs --outDir $nodeDirectory
    if ($LASTEXITCODE -ne 0) { throw 'TypeScript failed to compile the record-map output fixture.' }

    foreach ($mode in @('typed', 'default')) {
        $arguments = @('--backend', 'mlir', '--emit-mlir', (Join-Path $tempRoot "$mode.mlir"))
        if ($mode -eq 'typed') { $arguments += '--no-dynamic' }
        $arguments += @($source, (Join-Path $tempRoot "$mode.dll"))
        & dotnet $compiler @arguments
        if ($LASTEXITCODE -ne 0) { throw "The record-map output fixture failed in $mode mode." }
    }
    if ((Get-FileHash (Join-Path $tempRoot 'typed.mlir') -Algorithm SHA256).Hash -ne
        (Get-FileHash (Join-Path $tempRoot 'default.mlir') -Algorithm SHA256).Hash) {
        throw 'The record-map output fixture emitted different MLIR in the two modes.'
    }

    $nodeOutput = @(& node (Join-Path $nodeDirectory 'mlir-typed-record-map-output-layout.js') 2>&1 |
        ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw 'Node failed to run the record-map output fixture.' }
    foreach ($mode in @('typed', 'default')) {
        $output = @(& dotnet exec --runtimeconfig (Join-Path $tempRoot 'runtimeconfig.json') `
            (Join-Path $tempRoot "$mode.dll") 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
        if ($LASTEXITCODE -ne 0) { throw "The $mode assembly failed to run." }
        if ($output -cne $nodeOutput) { throw "The $mode assembly differed from Node." }
    }

    $widenedSource = Join-Path $repoRoot 'tests/mlir-typed-record-map-widened-alias.ts'
    & tsc $widenedSource --strict --target ES2022 --module commonjs --outDir $nodeDirectory
    if ($LASTEXITCODE -ne 0) { throw 'TypeScript failed to compile the widened-alias fixture.' }
    $widenedNodeOutput = @(& node (Join-Path $nodeDirectory 'mlir-typed-record-map-widened-alias.js') 2>&1 |
        ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw 'Node failed to run the widened-alias fixture.' }

    $previousErrorActionPreference = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $strictErrors = @(& dotnet $compiler --backend mlir --no-dynamic `
            --emit-mlir (Join-Path $tempRoot 'widened.strict.mlir') $widenedSource `
            (Join-Path $tempRoot 'widened.strict.dll') 2>&1 | ForEach-Object { $_.ToString() })
        $strictExitCode = $LASTEXITCODE
    }
    finally { $ErrorActionPreference = $previousErrorActionPreference }
    if ($strictExitCode -eq 0 -or ($strictErrors -join "`n") -notmatch 'Dynamic code is disabled') {
        throw '--no-dynamic accepted a mapped array that is mutated through a narrower alias.'
    }

    & dotnet $compiler --backend mlir --emit-mlir (Join-Path $tempRoot 'widened.default.mlir') `
        $widenedSource (Join-Path $tempRoot 'widened.default.dll')
    if ($LASTEXITCODE -ne 0) { throw 'The widened-alias fixture failed in compatibility mode.' }
    $widenedOutput = @(& dotnet exec --runtimeconfig (Join-Path $tempRoot 'runtimeconfig.json') `
        (Join-Path $tempRoot 'widened.default.dll') 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE -ne 0 -or $widenedOutput -cne $widenedNodeOutput) {
        throw 'Compatibility mode did not preserve the widened alias behavior.'
    }

    Write-Output 'Record-map output shapes match Node; writes through widened aliases are rejected in typed mode.'
}
finally {
    $resolvedTemp = [IO.Path]::GetFullPath($tempRoot)
    $resolvedParent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    if ($resolvedTemp.StartsWith($resolvedParent, [StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $resolvedTemp -Recurse -Force
    }
}
