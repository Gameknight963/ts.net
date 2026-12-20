param([switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $root 'compiler/bin/Release/net10.0/tsnetc.dll'
$runtime = Join-Path $root 'runtime/bin/Release/net10.0/Tsnet.Runtime.dll'
$native = Join-Path $root 'artifacts/mlir-native/build/Release/tsnet_mlir.dll'
$tempRoot = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-raw-mixed-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempRoot | Out-Null
try {
    if (-not $SkipBuild) {
        & cmake --build (Join-Path $root 'artifacts/mlir-native/build') --config Release --parallel 2
        if ($LASTEXITCODE -ne 0) { throw 'Native bridge build failed.' }
        & dotnet build (Join-Path $root 'compiler/Tsnet.Compiler.csproj') -c Release --no-restore -v quiet "-p:TsnetMlirNativeLibrary=$native"
        if ($LASTEXITCODE -ne 0) { throw 'Compiler build failed.' }
    }
    Copy-Item -LiteralPath $runtime -Destination $tempRoot
    [IO.File]::WriteAllText((Join-Path $tempRoot 'runtimeconfig.json'),
        '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')
    $nodeDir = Join-Path $tempRoot 'node'
    New-Item -ItemType Directory -Path $nodeDir | Out-Null
    [IO.File]::WriteAllText((Join-Path $nodeDir 'package.json'), '{"type":"commonjs"}')

    foreach ($case in @('mlir-raw-mixed-arrays', 'mlir-raw-mixed-arrays-holes',
            'mlir-raw-mixed-arrays-alias', 'mlir-raw-mixed-arrays-mutable',
            'mlir-raw-mixed-arrays-default', 'mlir-raw-mixed-arrays-hoist',
            'mlir-raw-mixed-arrays-effects', 'mlir-raw-mixed-arrays-arguments')) {
        $source = Join-Path $root "tests/$case.ts"
        & tsc $source --strict --target ES2022 --module commonjs --outDir $nodeDir
        if ($LASTEXITCODE -ne 0) { throw "TypeScript failed for $case." }
        $nodeOutput = @(& node (Join-Path $nodeDir "$case.js") 2>&1 |
            ForEach-Object { $_.ToString() }) -join "`n"
        if ($LASTEXITCODE -ne 0) { throw "Node failed for $case." }

        foreach ($mode in @('strict', 'default')) {
            $mlir = Join-Path $tempRoot "$case.$mode.mlir"
            $assembly = Join-Path $tempRoot "$case.$mode.dll"
            $args = @('--emit-mlir', $mlir)
            if ($mode -eq 'strict') { $args += '--no-dynamic' }
            $args += @($source, $assembly)
            $oldPreference = $ErrorActionPreference
            try {
                $ErrorActionPreference = 'Continue'
                $errors = @(& dotnet $compiler @args 2>&1 | ForEach-Object { $_.ToString() })
                $exitCode = $LASTEXITCODE
            }
            finally { $ErrorActionPreference = $oldPreference }
            if ($case -in @('mlir-raw-mixed-arrays-mutable', 'mlir-raw-mixed-arrays-default',
                    'mlir-raw-mixed-arrays-arguments') -and
                $mode -eq 'strict') {
                if ($exitCode -eq 0 -or ($errors -join "`n") -notmatch 'Dynamic code is disabled') {
                    throw "$case was not rejected in strict mode."
                }
                continue
            }
            if ($exitCode -ne 0) { throw "$case failed to compile in $mode mode: $($errors -join ' ')" }
            $output = @(& dotnet exec --runtimeconfig (Join-Path $tempRoot 'runtimeconfig.json') `
                $assembly 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
            if ($LASTEXITCODE -ne 0 -or $output -cne $nodeOutput) {
                throw "$case differed from Node in $mode mode."
            }
        }
        if ($case -notin @('mlir-raw-mixed-arrays-mutable', 'mlir-raw-mixed-arrays-default',
                'mlir-raw-mixed-arrays-arguments')) {
            $strictMlir = Join-Path $tempRoot "$case.strict.mlir"
            $defaultMlir = Join-Path $tempRoot "$case.default.mlir"
            if ((Get-FileHash $strictMlir -Algorithm SHA256).Hash -ne
                (Get-FileHash $defaultMlir -Algorithm SHA256).Hash) {
                throw "$case emitted different MLIR in strict and default modes."
            }
            $generated = Get-Content -LiteralPath $strictMlir -Raw
            if ($case -eq 'mlir-raw-mixed-arrays-holes' -and
                (-not $generated.Contains('func.call @__tsnet_primitive_is_string(') -or
                 $generated.Contains('func.call @__tsnet_primitive_typeof('))) {
                throw 'A primitive union typeof comparison did not use a direct tag check.'
            }
            $rawCount = ([regex]::Matches($generated,
                'memref.alloc\([^\r\n]+memref<\?x!tsnet.primitive_value>')).Count
            $wrapperCount = ([regex]::Matches($generated,
                'func.call @__tsnet_new_number_string_array')).Count
            $minimumRawCount = if ($case -in @('mlir-raw-mixed-arrays-hoist', 'mlir-raw-mixed-arrays-effects')) { 1 } else { 2 }
            if ($case -eq 'mlir-raw-mixed-arrays-alias') {
                if ($rawCount -ne 0 -or $wrapperCount -lt 2) {
                    throw 'Aliased arguments did not retain the ordinary array representation.'
                }
            }
            elseif ($rawCount -lt $minimumRawCount -or $wrapperCount -ne 0) {
                throw "$case did not use raw mixed arrays."
            }
            if ($case -in @('mlir-raw-mixed-arrays-hoist', 'mlir-raw-mixed-arrays-effects')) {
                $start = $generated.IndexOf('func.func @run_', [StringComparison]::Ordinal)
                $end = $generated.IndexOf('func.func @', $start + 1, [StringComparison]::Ordinal)
                if ($start -lt 0) { throw "$case has no run function." }
                $body = if ($end -lt 0) { $generated.Substring($start) } else { $generated.Substring($start, $end - $start) }
                $allocation = $body.IndexOf('memref.alloc(', [StringComparison]::Ordinal)
                $branch = $body.IndexOf('cf.br', [StringComparison]::Ordinal)
                if ($allocation -lt 0 -or $branch -lt 0 -or
                    ($case -eq 'mlir-raw-mixed-arrays-hoist') -ne ($allocation -lt $branch)) {
                    throw "$case placed its array allocation on the wrong side of the loop branch."
                }
            }
        }
    }
    Write-Output 'Raw mixed arrays match Node; constant literals hoist, while effectful and aliased arrays keep their fallback.'
}
finally {
    $resolved = [IO.Path]::GetFullPath($tempRoot)
    $parent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    if ($resolved.StartsWith($parent, [StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
