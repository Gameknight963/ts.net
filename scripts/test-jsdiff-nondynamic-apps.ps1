param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $repoRoot 'compiler/bin/Release/net10.0/tsnetc.dll'
$runtime = Join-Path $repoRoot 'runtime/bin/Release/net10.0/Tsnet.Runtime.dll'
$appRoot = Join-Path $repoRoot 'artifacts/applications/jsdiff-screen'
$config = Join-Path $appRoot 'tsconfig.json'
$cases = @('line', 'tokenize', 'parse', 'apply')
if (-not $SkipBuild) {
    & dotnet build (Join-Path $repoRoot 'compiler') -c Release --no-restore --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw 'The compiler build failed.' }
    & dotnet build (Join-Path $repoRoot 'runtime') -c Release --no-restore --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw 'The runtime build failed.' }
}
if (-not (Test-Path -LiteralPath $compiler)) { throw "Compiler assembly not found: $compiler" }
if (-not (Test-Path -LiteralPath $runtime)) { throw "Runtime assembly not found: $runtime" }
if (-not (Test-Path -LiteralPath $config)) { throw "jsdiff project not found: $config" }

$tempRoot = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-jsdiff-nondynamic-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempRoot | Out-Null
try {
    Copy-Item -LiteralPath $runtime -Destination $tempRoot
    $runtimeConfig = Join-Path $tempRoot 'runtimeconfig.json'
    [IO.File]::WriteAllText($runtimeConfig, '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')
    $nodeOutput = Join-Path $tempRoot 'node'
    New-Item -ItemType Directory -Path $nodeOutput | Out-Null
    & tsc --project $config --noEmit false --outDir $nodeOutput --rootDir $appRoot
    if ($LASTEXITCODE -ne 0) { throw 'TypeScript failed to prepare the Node references.' }

    foreach ($case in $cases) {
        $source = Join-Path $appRoot ($case + '.mts')
        $strictMlir = Join-Path $tempRoot ($case + '.strict.mlir')
        $defaultMlir = Join-Path $tempRoot ($case + '.default.mlir')
        $strictAssembly = Join-Path $tempRoot ($case + '.strict.dll')
        $defaultAssembly = Join-Path $tempRoot ($case + '.default.dll')
        & dotnet $compiler --backend mlir --project $config --no-dynamic --emit-mlir $strictMlir $source $strictAssembly
        if ($LASTEXITCODE -ne 0) { throw "$case was rejected with --no-dynamic." }
        & dotnet $compiler --backend mlir --project $config --emit-mlir $defaultMlir $source $defaultAssembly
        if ($LASTEXITCODE -ne 0) { throw "$case failed in default mode." }
        if ((Get-FileHash -LiteralPath $strictMlir -Algorithm SHA256).Hash -ne
            (Get-FileHash -LiteralPath $defaultMlir -Algorithm SHA256).Hash) {
            throw "$case emitted different MLIR with --no-dynamic."
        }

        $nodeEntry = Join-Path $nodeOutput ($case + '.mjs')
        $nodeLines = @(& node $nodeEntry 2>&1 | ForEach-Object { $_.ToString() })
        if ($LASTEXITCODE -ne 0) { throw "Node failed to run $case." }
        $strictLines = @(& dotnet exec --runtimeconfig $runtimeConfig $strictAssembly 2>&1 | ForEach-Object { $_.ToString() })
        if ($LASTEXITCODE -ne 0) { throw "The --no-dynamic assembly for $case failed to run." }
        $defaultLines = @(& dotnet exec --runtimeconfig $runtimeConfig $defaultAssembly 2>&1 | ForEach-Object { $_.ToString() })
        if ($LASTEXITCODE -ne 0) { throw "The default assembly for $case failed to run." }
        $expected = $nodeLines -join "`n"
        if (($strictLines -join "`n") -ne $expected -or ($defaultLines -join "`n") -ne $expected) {
            throw "$case output differed between Node, --no-dynamic, and default mode."
        }
        Write-Output "jsdiff ${case}: Node output and paired MLIR match"
    }
}
finally {
    $resolvedTemp = [IO.Path]::GetFullPath($tempRoot)
    $resolvedParent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    if ($resolvedTemp.StartsWith($resolvedParent, [StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $resolvedTemp -Recurse -Force
    }
}
