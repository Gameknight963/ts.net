param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $repoRoot 'compiler/bin/Release/net10.0/tsnetc.dll'
if (-not $SkipBuild) {
    & dotnet build (Join-Path $repoRoot 'compiler') -c Release --no-restore --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw 'The compiler build failed.' }
    & dotnet build (Join-Path $repoRoot 'runtime') -c Release --no-restore --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw 'The runtime build failed.' }
}
if (-not (Test-Path -LiteralPath $compiler)) { throw "Compiler assembly not found: $compiler" }

$cases = @(
    @{ Name = 'str-from-u8'; Source = 'tests/fflate-str-from-u8.ts'; Config = 'tests/fflate-str-from-u8.tsconfig.json'; IgnoreOutputLine = -1 },
    @{ Name = 'browser-package-smoke'; Source = 'artifacts/applications/fflate-smoke.ts'; Config = 'artifacts/applications/fflate-smoke.tsconfig.json'; IgnoreOutputLine = -1 },
    @{ Name = 'binary-zip-roundtrip'; Source = 'artifacts/applications/fflate-browser-audit/binary-zip-roundtrip.ts'; Config = 'artifacts/applications/fflate-browser-audit/binary-zip-roundtrip.tsconfig.json'; IgnoreOutputLine = 1 },
    @{ Name = 'binary-zip-only'; Source = 'artifacts/applications/fflate-browser-audit/binary-zip-zip-only.ts'; Config = 'artifacts/applications/fflate-browser-audit/binary-zip-zip-only.tsconfig.json'; IgnoreOutputLine = 1 },
    @{ Name = 'binary-unzip-only'; Source = 'artifacts/applications/fflate-browser-audit/binary-zip-unzip-only.ts'; Config = 'artifacts/applications/fflate-browser-audit/binary-zip-unzip-only.tsconfig.json'; IgnoreOutputLine = 1 },
    @{ Name = 'upstream-inflate-only'; Source = 'tests/fflate-nondynamic-upstream-inflate.ts'; Config = 'tests/fflate-nondynamic-upstream-inflate.tsconfig.json'; IgnoreOutputLine = -1 },
    @{ Name = 'upstream-text-encode'; Source = 'tests/fflate-nondynamic-upstream-text-encode.ts'; Config = 'tests/fflate-nondynamic-upstream-text-encode.tsconfig.json'; IgnoreOutputLine = -1 },
    @{ Name = 'upstream-gzip-only'; Source = 'tests/fflate-nondynamic-upstream-gzip.ts'; Config = 'tests/fflate-nondynamic-upstream-gzip.tsconfig.json'; IgnoreOutputLine = -1 },
    @{ Name = 'gzip-roundtrip'; Source = 'tests/fflate-nondynamic-gzip.ts'; Config = 'tests/fflate-nondynamic-gzip.tsconfig.json'; IgnoreOutputLine = -1 },
    @{ Name = 'nested-zip-roundtrip'; Source = 'artifacts/applications/fflate-browser-audit/nested-zip-roundtrip.ts'; Config = 'artifacts/applications/fflate-browser-audit/nested-zip-roundtrip.tsconfig.json'; IgnoreOutputLine = 1 },
    @{ Name = 'zip-mixed-archive-options'; Source = 'artifacts/applications/fflate-browser-audit/mixed-archive-number.ts'; Config = 'artifacts/applications/fflate-browser-audit/mixed-archive-number.tsconfig.json'; IgnoreOutputLine = -1 },
    @{ Name = 'zip-string-mtime'; Source = 'artifacts/applications/fflate-browser-audit/mixed-archive-string.ts'; Config = 'artifacts/applications/fflate-browser-audit/mixed-archive-string.tsconfig.json'; IgnoreOutputLine = -1 },
    @{ Name = 'filtered-unzip'; Source = 'artifacts/applications/fflate-browser-audit/typed-fflate-unzip-filtered-manifest.ts'; Config = 'artifacts/applications/fflate-browser-audit/typed-fflate-unzip-filtered-manifest.tsconfig.json'; IgnoreOutputLine = -1 },
    @{ Name = 'unzip-entry-snapshot'; Source = 'artifacts/applications/fflate-browser-audit/typed-fflate-unzip-entry-snapshot.ts'; Config = 'artifacts/applications/fflate-browser-audit/typed-fflate-unzip-entry-snapshot.tsconfig.json'; IgnoreOutputLine = -1 },
    @{ Name = 'stream-dictionary-roundtrip'; Source = 'artifacts/applications/fflate-typed-coverage/fflate-deflate-stream-dictionary.ts'; Config = 'artifacts/applications/fflate-typed-coverage/fflate-deflate-stream-dictionary.tsconfig.json'; IgnoreOutputLine = -1 },
    @{ Name = 'inflate-callback'; Source = 'artifacts/applications/fflate-typed-coverage/fflate-inflate-callback.ts'; Config = 'artifacts/applications/fflate-typed-coverage/fflate-inflate-callback.tsconfig.json'; IgnoreOutputLine = -1 },
    @{ Name = 'gzip-text-roundtrip'; Source = 'artifacts/applications/fflate-typed-coverage/fflate-decode-gzip-typed.ts'; Config = 'artifacts/applications/fflate-typed-coverage/fflate-decode-gzip-typed.tsconfig.json'; IgnoreOutputLine = -1 },
    @{ Name = 'inflate-stream'; Source = 'artifacts/applications/fflate-typed-coverage/fflate-inflate-stream-only.ts'; Config = 'artifacts/applications/fflate-typed-coverage/fflate-inflate-stream-only.tsconfig.json'; IgnoreOutputLine = -1 },
    @{ Name = 'gzip-compress'; Source = 'artifacts/applications/fflate-browser-audit/gzip-compress.ts'; Config = 'artifacts/applications/fflate-browser-audit/gzip-compress.tsconfig.json'; IgnoreOutputLine = -1 },
    @{ Name = 'gunzip-only'; Source = 'artifacts/applications/fflate-browser-audit/gunzip-only.ts'; Config = 'artifacts/applications/fflate-browser-audit/gunzip-only.tsconfig.json'; IgnoreOutputLine = -1 },
    @{ Name = 'inflate-only'; Source = 'artifacts/applications/fflate-browser-audit/inflate-only.ts'; Config = 'artifacts/applications/fflate-browser-audit/inflate-only.tsconfig.json'; IgnoreOutputLine = -1 },
    @{ Name = 'binary-crc'; Source = 'artifacts/applications/fflate-browser-audit/binary-crc.ts'; Config = 'artifacts/applications/fflate-browser-audit/binary-crc.tsconfig.json'; IgnoreOutputLine = -1 },
    @{ Name = 'binary-view'; Source = 'artifacts/applications/fflate-browser-audit/binary-view.ts'; Config = 'artifacts/applications/fflate-browser-audit/binary-view.tsconfig.json'; IgnoreOutputLine = -1 },
    @{ Name = 'zlib-roundtrip'; Source = 'tests/fflate-nondynamic-zlib.ts'; Config = 'tests/fflate-nondynamic-zlib.tsconfig.json'; IgnoreOutputLine = -1 }
)

$tempRoot = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-fflate-nondynamic-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempRoot | Out-Null
try {
    Copy-Item -LiteralPath (Join-Path $repoRoot 'runtime/bin/Release/net10.0/Tsnet.Runtime.dll') -Destination $tempRoot
    $runtimeConfig = Join-Path $tempRoot 'runtimeconfig.json'
    [IO.File]::WriteAllText($runtimeConfig, '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')

    foreach ($case in $cases) {
        $source = Join-Path $repoRoot $case.Source
        $config = Join-Path $repoRoot $case.Config
        $strictMlir = Join-Path $tempRoot ($case.Name + '.strict.mlir')
        $defaultMlir = Join-Path $tempRoot ($case.Name + '.default.mlir')
        $strictAssembly = Join-Path $tempRoot ($case.Name + '.strict.dll')
        $defaultAssembly = Join-Path $tempRoot ($case.Name + '.default.dll')

        & dotnet $compiler --backend mlir --project $config --no-dynamic --emit-mlir $strictMlir $source $strictAssembly
        if ($LASTEXITCODE -ne 0) { throw "$($case.Name) was rejected with --no-dynamic." }
        & dotnet $compiler --backend mlir --project $config --emit-mlir $defaultMlir $source $defaultAssembly
        if ($LASTEXITCODE -ne 0) { throw "$($case.Name) failed in default mode." }

        $strictHash = (Get-FileHash -LiteralPath $strictMlir -Algorithm SHA256).Hash
        $defaultHash = (Get-FileHash -LiteralPath $defaultMlir -Algorithm SHA256).Hash
        if ($strictHash -ne $defaultHash) { throw "$($case.Name) emitted different MLIR with --no-dynamic." }

        $nodeLines = @(& node --experimental-strip-types $source 2>&1 | ForEach-Object { $_.ToString() })
        if ($LASTEXITCODE -ne 0) { throw "Node failed to run $($case.Name)." }
        $strictLines = @(& dotnet exec --runtimeconfig $runtimeConfig $strictAssembly 2>&1 | ForEach-Object { $_.ToString() })
        if ($LASTEXITCODE -ne 0) { throw "The --no-dynamic assembly for $($case.Name) failed to run." }
        $defaultLines = @(& dotnet exec --runtimeconfig $runtimeConfig $defaultAssembly 2>&1 | ForEach-Object { $_.ToString() })
        if ($LASTEXITCODE -ne 0) { throw "The default assembly for $($case.Name) failed to run." }

        function Normalize-Lines([string[]]$lines, [int]$ignoreLine) {
            $kept = for ($index = 0; $index -lt $lines.Length; $index++) {
                if ($index -ne $ignoreLine) { $lines[$index] }
            }
            return ($kept -join "`n")
        }
        $expected = Normalize-Lines $nodeLines $case.IgnoreOutputLine
        if ((Normalize-Lines $strictLines $case.IgnoreOutputLine) -ne $expected -or
            (Normalize-Lines $defaultLines $case.IgnoreOutputLine) -ne $expected) {
            throw "$($case.Name) output differed between Node, --no-dynamic, and default mode."
        }
        Write-Output "$($case.Name): Node output and paired MLIR match"
    }

    $case = @{ Name = 'streaming-entry-callback'; Source = 'tests/fflate-nondynamic-streaming-zip.ts'; Config = 'tests/fflate-nondynamic-streaming-zip.tsconfig.json' }
    $source = Join-Path $repoRoot $case.Source
    $config = Join-Path $repoRoot $case.Config
    $strictAssembly = Join-Path $tempRoot ($case.Name + '.strict.dll')
    $defaultAssembly = Join-Path $tempRoot ($case.Name + '.default.dll')
    $previousErrorActionPreference = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $strictOutput = @(& dotnet $compiler --backend mlir --project $config --no-dynamic $source $strictAssembly 2>&1 |
            ForEach-Object { $_.ToString() })
        $strictExitCode = $LASTEXITCODE
    }
    finally { $ErrorActionPreference = $previousErrorActionPreference }
    if ($strictExitCode -eq 0 -or ($strictOutput -join "`n") -notmatch 'runtime lexical frame') {
        throw 'The streaming ZIP entry callback should currently reject module bindings that still require a runtime lexical frame.'
    }
    & dotnet $compiler --backend mlir --project $config --emit-mlir (Join-Path $tempRoot ($case.Name + '.default.mlir')) $source $defaultAssembly
    if ($LASTEXITCODE -ne 0) { throw 'The streaming ZIP entry callback failed in compatibility mode.' }
    $nodeLines = @(& node --experimental-strip-types $source 2>&1 | ForEach-Object { $_.ToString() })
    if ($LASTEXITCODE -ne 0) { throw 'Node failed to run the streaming ZIP entry callback.' }
    $actualLines = @(& dotnet exec --runtimeconfig $runtimeConfig $defaultAssembly 2>&1 |
        ForEach-Object { $_.ToString() })
    if ($LASTEXITCODE -ne 0 -or ($actualLines -join "`n") -ne ($nodeLines -join "`n")) {
        throw 'The streaming ZIP entry callback compatibility output differed from Node.'
    }
    Write-Output 'streaming-entry-callback: --no-dynamic rejects module bindings that need a runtime lexical frame; compatibility matches Node'
}
finally {
    $resolvedTemp = [IO.Path]::GetFullPath($tempRoot)
    $resolvedParent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    if ($resolvedTemp.StartsWith($resolvedParent, [StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $resolvedTemp -Recurse -Force
    }
}
