$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $repoRoot 'compiler/bin/Release/net10.0/tsnetc.dll'
$runtime = Join-Path $repoRoot 'compiler/bin/Release/net10.0/Tsnet.Runtime.dll'
$source = Join-Path $repoRoot 'tests/mlir-typed-record-field-map-overrides.ts'
$tempRoot = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-mapped-list-overrides-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempRoot | Out-Null
try {
    Copy-Item -LiteralPath $runtime -Destination $tempRoot
    [IO.File]::WriteAllText((Join-Path $tempRoot 'runtimeconfig.json'),
        '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')
    $nodeDirectory = Join-Path $tempRoot 'node'
    & tsc $source --strict --target ES2022 --module commonjs --outDir $nodeDirectory
    if ($LASTEXITCODE -ne 0) { throw 'TypeScript failed to compile the mapped-list override fixture.' }

    $strictMlir = Join-Path $tempRoot 'strict.mlir'
    $defaultMlir = Join-Path $tempRoot 'default.mlir'
    $strictAssembly = Join-Path $tempRoot 'strict.dll'
    $defaultAssembly = Join-Path $tempRoot 'default.dll'
    & dotnet $compiler --backend mlir --no-dynamic --emit-mlir $strictMlir $source $strictAssembly
    if ($LASTEXITCODE -ne 0) { throw 'The mapped-list override fixture was rejected with --no-dynamic.' }
    & dotnet $compiler --backend mlir --emit-mlir $defaultMlir $source $defaultAssembly
    if ($LASTEXITCODE -ne 0) { throw 'The mapped-list override fixture failed in default mode.' }
    if ((Get-FileHash -LiteralPath $strictMlir -Algorithm SHA256).Hash -ne
        (Get-FileHash -LiteralPath $defaultMlir -Algorithm SHA256).Hash) {
        throw 'The mapped-list override fixture emitted different MLIR with --no-dynamic.'
    }

    $nodeOutput = @(& node (Join-Path $nodeDirectory 'mlir-typed-record-field-map-overrides.js') 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw 'Node failed to run the mapped-list override fixture.' }
    foreach ($assembly in @($strictAssembly, $defaultAssembly)) {
        $output = @(& dotnet exec --runtimeconfig (Join-Path $tempRoot 'runtimeconfig.json') $assembly 2>&1 |
            ForEach-Object { $_.ToString() }) -join "`n"
        if ($LASTEXITCODE -ne 0) { throw "The generated assembly failed to run: $assembly" }
        if ($output -cne $nodeOutput) { throw "Output differed from Node for $assembly." }
    }

    $openSource = Join-Path $repoRoot 'tests/mlir-typed-record-field-map-open-spread.ts'
    $openNodeDirectory = Join-Path $tempRoot 'open-node'
    & tsc $openSource --strict --target ES2022 --module commonjs --outDir $openNodeDirectory
    if ($LASTEXITCODE -ne 0) { throw 'TypeScript failed to compile the open-spread fixture.' }
    $openNodeOutput = @(& node (Join-Path $openNodeDirectory 'mlir-typed-record-field-map-open-spread.js') 2>&1 |
        ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw 'Node failed to run the open-spread fixture.' }
    $openStrictMlir = Join-Path $tempRoot 'open.strict.mlir'
    $openDefaultMlir = Join-Path $tempRoot 'open.default.mlir'
    $openStrictAssembly = Join-Path $tempRoot 'open.strict.dll'
    $openDefaultAssembly = Join-Path $tempRoot 'open.default.dll'
    $previousErrorActionPreference = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $strictErrors = @(& dotnet $compiler --backend mlir --no-dynamic --emit-mlir $openStrictMlir `
            $openSource $openStrictAssembly 2>&1 | ForEach-Object { $_.ToString() })
        $strictExitCode = $LASTEXITCODE
    }
    finally { $ErrorActionPreference = $previousErrorActionPreference }
    if ($strictExitCode -ne 0 -and ($strictErrors -join "`n") -notmatch 'Dynamic code is disabled') {
        throw 'The open-spread fixture failed for an unrelated reason in --no-dynamic mode.'
    }
    & dotnet $compiler --backend mlir --emit-mlir $openDefaultMlir $openSource $openDefaultAssembly
    if ($LASTEXITCODE -ne 0) { throw 'The open-spread fixture failed in default mode.' }
    $openDefaultOutput = @(& dotnet exec --runtimeconfig (Join-Path $tempRoot 'runtimeconfig.json') `
        $openDefaultAssembly 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE -ne 0 -or $openDefaultOutput -cne $openNodeOutput) {
        throw 'Default compilation did not preserve the unknown own property through spread.'
    }
    if ($strictExitCode -eq 0) {
        if ((Get-FileHash -LiteralPath $openStrictMlir -Algorithm SHA256).Hash -ne
            (Get-FileHash -LiteralPath $openDefaultMlir -Algorithm SHA256).Hash) {
            throw 'The open-spread fixture emitted different MLIR with --no-dynamic.'
        }
        $openStrictOutput = @(& dotnet exec --runtimeconfig (Join-Path $tempRoot 'runtimeconfig.json') `
            $openStrictAssembly 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
        if ($LASTEXITCODE -ne 0 -or $openStrictOutput -cne $openNodeOutput) {
            throw '--no-dynamic compilation failed to preserve the unknown own property.'
        }
        Write-Output 'Open spread: typed path preserves the extra own property and paired MLIR matches.'
    }
    else {
        Write-Output 'Open spread: --no-dynamic rejects the unknown shape; compatibility mode preserves the extra own property.'
    }
    Write-Output 'Mapped-list spread overrides: Node output and paired MLIR match.'
}
finally {
    $resolvedTemp = [IO.Path]::GetFullPath($tempRoot)
    $resolvedParent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    if ($resolvedTemp.StartsWith($resolvedParent, [StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $resolvedTemp -Recurse -Force
    }
}
