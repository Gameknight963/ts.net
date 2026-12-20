param([switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $root 'compiler/bin/Release/net10.0/tsnetc.dll'
$runtime = Join-Path $root 'compiler/bin/Release/net10.0/Tsnet.Runtime.dll'
$tempRoot = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-raw-strings-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempRoot | Out-Null
try {
    if (-not $SkipBuild) {
        & dotnet build (Join-Path $root 'compiler/Tsnet.Compiler.csproj') -c Release --no-restore -v quiet
        if ($LASTEXITCODE -ne 0) { throw 'Compiler build failed.' }
    }
    Copy-Item -LiteralPath $runtime -Destination $tempRoot
    [IO.File]::WriteAllText((Join-Path $tempRoot 'runtimeconfig.json'),
        '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')
    $nodeDir = Join-Path $tempRoot 'node'
    New-Item -ItemType Directory -Path $nodeDir | Out-Null
    [IO.File]::WriteAllText((Join-Path $nodeDir 'package.json'), '{"type":"commonjs"}')

    foreach ($case in @('mlir-raw-string-arrays', 'mlir-raw-string-arrays-mutable',
            'mlir-raw-string-arrays-callback', 'mlir-raw-string-arrays-fallback')) {
        $source = Join-Path $root "tests/$case.ts"
        & tsc $source --strict --target ES2022 --module commonjs --outDir $nodeDir
        if ($LASTEXITCODE -ne 0) { throw "TypeScript failed for $case." }
        $nodeOutput = @(& node (Join-Path $nodeDir "$case.js") 2>&1 |
            ForEach-Object { $_.ToString() }) -join "`n"
        if ($LASTEXITCODE -ne 0) { throw "Node failed for $case." }

        foreach ($mode in @('strict', 'default')) {
            $args = @('--backend', 'mlir', '--emit-mlir', (Join-Path $tempRoot "$case.$mode.mlir"))
            if ($mode -eq 'strict') { $args += '--no-dynamic' }
            $args += @($source, (Join-Path $tempRoot "$case.$mode.dll"))
            $oldPreference = $ErrorActionPreference
            try {
                $ErrorActionPreference = 'Continue'
                $errors = @(& dotnet $compiler @args 2>&1 | ForEach-Object { $_.ToString() })
                $exitCode = $LASTEXITCODE
            }
            finally { $ErrorActionPreference = $oldPreference }
            if ($mode -eq 'strict' -and $case -in @('mlir-raw-string-arrays-fallback',
                    'mlir-raw-string-arrays-callback')) {
                if ($exitCode -eq 0 -or ($errors -join "`n") -notmatch 'Dynamic code is disabled') {
                    throw "$case was not rejected in strict mode."
                }
                continue
            }
            if ($exitCode -ne 0) { throw "$case failed to compile in $mode mode: $($errors -join ' ')" }
            $output = @(& dotnet exec --runtimeconfig (Join-Path $tempRoot 'runtimeconfig.json') `
                (Join-Path $tempRoot "$case.$mode.dll") 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
            if ($LASTEXITCODE -ne 0 -or $output -cne $nodeOutput) {
                throw "$case differed from Node in $mode mode."
            }
        }
        if ($case -notin @('mlir-raw-string-arrays-fallback', 'mlir-raw-string-arrays-callback') -and
            (Get-FileHash (Join-Path $tempRoot "$case.strict.mlir") -Algorithm SHA256).Hash -ne
            (Get-FileHash (Join-Path $tempRoot "$case.default.mlir") -Algorithm SHA256).Hash) {
            throw "$case emitted different MLIR in strict and default modes."
        }
    }

    $positiveMlir = Get-Content -LiteralPath (Join-Path $tempRoot 'mlir-raw-string-arrays.strict.mlir') -Raw
    if (([regex]::Matches($positiveMlir, 'memref\.alloc\([^\r\n]+memref<\?x!tsnet\.string>')).Count -lt 4 -or
        ([regex]::Matches($positiveMlir, 'func.call @__tsnet_new_string_array')).Count -ne 1) {
        throw 'Closed local arrays did not use raw storage with a typed-array fallback for join.'
    }
    $mutableMlir = Get-Content -LiteralPath (Join-Path $tempRoot 'mlir-raw-string-arrays-mutable.strict.mlir') -Raw
    if (([regex]::Matches($mutableMlir, 'func.call @__tsnet_new_string_array')).Count -lt 3) {
        throw 'Mutable, aliased or unbounded arrays lost the ordinary representation.'
    }
    $source = Join-Path $root 'tests/mlir-raw-string-arrays.ts'
    & dotnet $compiler --backend mlir --no-dynamic --no-optimize $source `
        (Join-Path $tempRoot 'unoptimized.dll')
    if ($LASTEXITCODE -ne 0) { throw 'Unoptimized raw-array compilation failed.' }
    $unoptimized = @(& dotnet exec --runtimeconfig (Join-Path $tempRoot 'runtimeconfig.json') `
        (Join-Path $tempRoot 'unoptimized.dll') 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
    $expected = @(& node (Join-Path $nodeDir 'mlir-raw-string-arrays.js') 2>&1 |
        ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE -ne 0 -or $unoptimized -cne $expected) {
        throw 'Unoptimized raw-array output differed from Node.'
    }
    Write-Output 'Raw string arrays match Node; mutable, aliased and sparse arrays keep their fallback.'
}
finally {
    $resolved = [IO.Path]::GetFullPath($tempRoot)
    $parent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    if ($resolved.StartsWith($parent, [StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
