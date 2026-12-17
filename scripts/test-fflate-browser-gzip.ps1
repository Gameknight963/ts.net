$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$tempRoot = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-fflate-browser-gzip-' + [guid]::NewGuid().ToString('N'))
$nodeOut = Join-Path $tempRoot 'node'
$config = Join-Path $tempRoot 'tsconfig.json'
$source = Join-Path $repoRoot 'tests/fflate-browser-gzip.ts'
$appSource = Join-Path $repoRoot 'artifacts/applications/fflate/tsnet-index.browser.ts'
$platformTypes = Join-Path $repoRoot 'artifacts/applications/fflate-platform.d.ts'
$root = $repoRoot.Replace('\', '/')
$compiler = Join-Path $repoRoot 'compiler/bin/Release/net10.0/tsnetc.dll'

New-Item -ItemType Directory -Path $nodeOut | Out-Null
[IO.File]::WriteAllText((Join-Path $nodeOut 'package.json'), '{"type":"commonjs"}')
$project = @{
    compilerOptions = @{
        strict = $false
        target = 'ES2022'
        module = 'NodeNext'
        moduleResolution = 'NodeNext'
        types = @()
        lib = @('ES2022', 'DOM')
        rootDir = $root
        outDir = $nodeOut.Replace('\', '/')
        skipLibCheck = $true
    }
    files = @($source.Replace('\', '/'), $appSource.Replace('\', '/'), $platformTypes.Replace('\', '/'))
} | ConvertTo-Json -Depth 5
[IO.File]::WriteAllText($config, $project)

try {
    tsc.cmd --project $config
    if ($LASTEXITCODE -ne 0) { throw 'Node reference compilation failed.' }
    $nodeSource = Join-Path $nodeOut 'tests/fflate-browser-gzip.js'
    $expected = (& node $nodeSource 2>&1) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw "Node reference execution failed:`n$expected" }

    $strictAssembly = Join-Path $tempRoot 'strict.dll'
    $defaultAssembly = Join-Path $tempRoot 'default.dll'
    $strictMlir = Join-Path $tempRoot 'strict.mlir'
    $defaultMlir = Join-Path $tempRoot 'default.mlir'
    & dotnet $compiler --backend mlir --project $config --no-dynamic --emit-mlir $strictMlir $source $strictAssembly
    if ($LASTEXITCODE -ne 0) { throw 'The browser gzip workload was rejected with --no-dynamic.' }
    & dotnet $compiler --backend mlir --project $config --emit-mlir $defaultMlir $source $defaultAssembly
    if ($LASTEXITCODE -ne 0) { throw 'Default compilation failed.' }
    if ([IO.File]::ReadAllText($strictMlir) -cne [IO.File]::ReadAllText($defaultMlir)) {
        throw 'Default and --no-dynamic compilation emitted different MLIR.'
    }

    Copy-Item (Join-Path $repoRoot 'compiler/bin/Release/net10.0/Tsnet.Runtime.dll') $tempRoot
    $runtimeConfig = Join-Path $tempRoot 'runtimeconfig.json'
    [IO.File]::WriteAllText($runtimeConfig, '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')
    foreach ($assembly in @($strictAssembly, $defaultAssembly)) {
        $actual = (& dotnet exec --runtimeconfig $runtimeConfig $assembly 2>&1) -join "`n"
        if ($LASTEXITCODE -ne 0) { throw "Execution failed for $assembly`:`n$actual" }
        if ($actual -cne $expected) { throw "Output differed from Node.`nNode:`n$expected`nts.net:`n$actual" }
    }
    "Node, --no-dynamic, and default: $expected"
}
finally {
    $resolvedTemp = [IO.Path]::GetFullPath($tempRoot)
    $resolvedParent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    if ($resolvedTemp.StartsWith($resolvedParent, [StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $resolvedTemp -Recurse -Force
    }
}
