param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $repoRoot 'compiler/bin/Release/net10.0/tsnetc.dll'
$runtime = Join-Path $repoRoot 'runtime/bin/Release/net10.0/Tsnet.Runtime.dll'
$appRoot = Join-Path $repoRoot 'artifacts/applications/jsonc-parser'
$cases = @(
    @{ Name = 'visit-all-handlers'; Source = 'tsnet-api-screen-all-visitor-handlers.ts' },
    @{ Name = 'scanner'; Source = 'tsnet-api-screen-scanner.ts' },
    @{ Name = 'visitor-diagnostics'; Source = 'tsnet-api-screen-visitor-diagnostics.ts' },
    @{ Name = 'mixed-visitor-callbacks'; Source = 'tsnet-api-screen-mixed-visitor-callbacks.ts' },
    @{ Name = 'visitor-begin-results'; Source = 'tsnet-api-screen-visitor-mixed-begin-results.ts' },
    @{ Name = 'format'; Source = 'tsnet-api-screen-format.ts' },
    @{ Name = 'filter'; Source = 'tsnet-api-screen-filter.ts' },
    @{ Name = 'find-path'; Source = 'tsnet-api-screen-find-path.ts' },
    @{ Name = 'literal'; Source = 'tsnet-api-screen-literal.ts' },
    @{ Name = 'path'; Source = 'tsnet-api-screen-path.ts' },
    @{ Name = 'local-visitor-state'; Source = 'tsnet-api-screen-local-visitor-state.ts' },
    @{ Name = 'captured-record'; Source = 'tsnet-api-screen-captured-record.ts' },
    @{ Name = 'location'; Source = 'tsnet-api-screen-location.ts' },
    @{ Name = 'path-copies'; Source = 'tsnet-api-screen-path-copies.ts' },
    @{ Name = 'path-skip'; Source = 'tsnet-api-screen-path-skip.ts' },
    @{ Name = 'scanner-pair'; Source = 'tsnet-api-screen-scanner-pair.ts' },
    @{ Name = 'visitor-node-type'; Source = 'tsnet-api-screen-visitor-node-type.ts' },
    @{ Name = 'visitor-node-type-primitive'; Source = 'tsnet-api-screen-visitor-node-type-primitive-only.ts' },
    @{ Name = 'visitor-primitive-helper'; Source = 'tsnet-api-screen-visitor-primitive-helper.ts' },
    @{ Name = 'visitor-short-handlers'; Source = 'tsnet-api-screen-visitor-short-handlers.ts' },
    @{ Name = 'visitor-tree-helper'; Source = 'tsnet-api-screen-visitor-tree-helper.ts' },
    @{ Name = 'visitor-parent-alias'; Source = 'tsnet-api-screen-visitor-parent-alias.ts' },
    @{ Name = 'visitor-property-names'; Source = 'tsnet-api-screen-visitor-property-names.ts' },
    @{ Name = 'visitor-tree-state'; Source = 'tsnet-api-screen-visitor-tree-state.ts' },
    @{ Name = 'literal-edges'; Source = 'tsnet-api-screen-literal-edges.ts' },
    @{ Name = 'literal-path'; Source = 'tsnet-api-screen-literal-path.ts' },
    @{ Name = 'recursive-tree'; Root = 'repo'; Source = 'tests/jsonc-parser-recursive-tree.ts' },
    @{ Name = 'parse-and-format'; Root = 'repo'; Source = 'tests/jsonc-parser-parse-and-format.ts' },
    @{ Name = 'parse-and-format-nested-read'; Root = 'repo'; Source = 'tests/jsonc-parser-parse-and-format-nested-read.ts' },
    @{ Name = 'strip-comments'; Source = 'tsnet-strip-comments.ts' },
    @{ Name = 'strip-comments-omitted'; Source = 'tsnet-strip-comments-omitted.ts' }
)
if (-not $SkipBuild) {
    & dotnet build (Join-Path $repoRoot 'compiler') -c Release --no-restore --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw 'The compiler build failed.' }
    & dotnet build (Join-Path $repoRoot 'runtime') -c Release --no-restore --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw 'The runtime build failed.' }
}
if (-not (Test-Path -LiteralPath $compiler)) { throw "Compiler assembly not found: $compiler" }
if (-not (Test-Path -LiteralPath $runtime)) { throw "Runtime assembly not found: $runtime" }

$tempRoot = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-jsonc-nondynamic-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempRoot | Out-Null
try {
    Copy-Item -LiteralPath $runtime -Destination $tempRoot
    $runtimeConfig = Join-Path $tempRoot 'runtimeconfig.json'
    [IO.File]::WriteAllText($runtimeConfig, '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')
    foreach ($case in $cases) {
        $sourceRoot = if ($case.Root -eq 'repo') { $repoRoot } else { $appRoot }
        $source = Join-Path $sourceRoot $case.Source
        $config = [IO.Path]::ChangeExtension($source, '.tsconfig.json')
        $strictMlir = Join-Path $tempRoot ($case.Name + '.strict.mlir')
        $defaultMlir = Join-Path $tempRoot ($case.Name + '.default.mlir')
        $strictAssembly = Join-Path $tempRoot ($case.Name + '.strict.dll')
        $defaultAssembly = Join-Path $tempRoot ($case.Name + '.default.dll')

        & dotnet $compiler --backend mlir --project $config --no-dynamic --emit-mlir $strictMlir $source $strictAssembly
        if ($LASTEXITCODE -ne 0) { throw "$($case.Name) was rejected with --no-dynamic." }
        & dotnet $compiler --backend mlir --project $config --emit-mlir $defaultMlir $source $defaultAssembly
        if ($LASTEXITCODE -ne 0) { throw "$($case.Name) failed in default mode." }
        if ((Get-FileHash -LiteralPath $strictMlir -Algorithm SHA256).Hash -ne
            (Get-FileHash -LiteralPath $defaultMlir -Algorithm SHA256).Hash) {
            throw "$($case.Name) emitted different MLIR with --no-dynamic."
        }

        $nodeOutput = Join-Path $tempRoot ($case.Name + '-node')
        New-Item -ItemType Directory -Path $nodeOutput | Out-Null
        & tsc --project $config --noEmit false --outDir $nodeOutput --rootDir $sourceRoot
        if ($LASTEXITCODE -ne 0) { throw "TypeScript failed to prepare the Node reference for $($case.Name)." }
        $nodeEntry = Join-Path $nodeOutput ([IO.Path]::ChangeExtension($case.Source, '.js'))
        $nodeLines = @(& node $nodeEntry 2>&1 | ForEach-Object { $_.ToString() })
        if ($LASTEXITCODE -ne 0) { throw "Node failed to run $($case.Name)." }
        $strictLines = @(& dotnet exec --runtimeconfig $runtimeConfig $strictAssembly 2>&1 | ForEach-Object { $_.ToString() })
        if ($LASTEXITCODE -ne 0) { throw "The --no-dynamic assembly for $($case.Name) failed to run." }
        $defaultLines = @(& dotnet exec --runtimeconfig $runtimeConfig $defaultAssembly 2>&1 | ForEach-Object { $_.ToString() })
        if ($LASTEXITCODE -ne 0) { throw "The default assembly for $($case.Name) failed to run." }
        $expected = $nodeLines -join "`n"
        if (($strictLines -join "`n") -ne $expected -or ($defaultLines -join "`n") -ne $expected) {
            throw "$($case.Name) output differed between Node, --no-dynamic, and default mode."
        }
        Write-Output "jsonc-parser $($case.Name): Node output and paired MLIR match"
    }

    foreach ($case in @(
        @{ Name = 'modify-number'; Root = $appRoot; Source = 'tsnet-api-screen-modify-number.ts' },
        @{ Name = 'nonoptional-list-length'; Root = $repoRoot; Source = 'tests/jsonc-parser-nonoptional-list-length.ts' }
    )) {
        $compatSource = Join-Path $case.Root $case.Source
        $compatConfig = [IO.Path]::ChangeExtension($compatSource, '.tsconfig.json')
        $previousErrorActionPreference = $ErrorActionPreference
        try {
            $ErrorActionPreference = 'Continue'
            $strictOutput = @(& dotnet $compiler --backend mlir --project $compatConfig --no-dynamic $compatSource (Join-Path $tempRoot "$($case.Name).strict.dll") 2>&1 | ForEach-Object { $_.ToString() })
            $strictExitCode = $LASTEXITCODE
        }
        finally { $ErrorActionPreference = $previousErrorActionPreference }
        if ($strictExitCode -eq 0 -or ($strictOutput -join "`n") -notmatch 'runtime lexical frame') {
            throw "$($case.Name) should currently reject its callback frame with --no-dynamic."
        }
        $compatAssembly = Join-Path $tempRoot "$($case.Name).compat.dll"
        & dotnet $compiler --backend mlir --project $compatConfig $compatSource $compatAssembly
        if ($LASTEXITCODE -ne 0) { throw "$($case.Name) failed in compatibility mode." }
        $compatNodeOutput = Join-Path $tempRoot "$($case.Name)-node"
        New-Item -ItemType Directory -Path $compatNodeOutput | Out-Null
        & tsc --project $compatConfig --noEmit false --outDir $compatNodeOutput --rootDir $case.Root
        if ($LASTEXITCODE -ne 0) { throw "TypeScript failed to prepare the $($case.Name) Node reference." }
        $compatNodeEntry = Join-Path $compatNodeOutput ([IO.Path]::ChangeExtension($case.Source, '.js'))
        $compatNodeLines = @(& node $compatNodeEntry 2>&1 | ForEach-Object { $_.ToString() })
        if ($LASTEXITCODE -ne 0) { throw "Node failed to run $($case.Name)." }
        $compatLines = @(& dotnet exec --runtimeconfig $runtimeConfig $compatAssembly 2>&1 | ForEach-Object { $_.ToString() })
        if ($LASTEXITCODE -ne 0) { throw "The compatibility assembly for $($case.Name) failed to run." }
        if (($compatLines -join "`n") -ne ($compatNodeLines -join "`n")) {
            throw "$($case.Name) output differed between Node and compatibility mode."
        }
        Write-Output "jsonc-parser $($case.Name): --no-dynamic rejects its callback frame; compatibility mode matches Node"
    }
}
finally {
    $resolvedTemp = [IO.Path]::GetFullPath($tempRoot)
    $resolvedParent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    if ($resolvedTemp.StartsWith($resolvedParent, [StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $resolvedTemp -Recurse -Force
    }
}
