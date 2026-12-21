param([switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-class-arrays-' + [guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($scratch) | Out-Null
try {
    if (-not $SkipBuild) {
        dotnet build compiler/Tsnet.Compiler.csproj -c Release --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Compiler build failed' }
    }
    $compiler = Join-Path $root 'compiler/bin/Release/net10.0/tsnetc.dll'
    $config = Join-Path $root 'compiler/bin/Release/net10.0/tsnetc.runtimeconfig.json'
    foreach ($case in @(
        @{ Name = 'mlir-typed-class-array-fields'; Source = 'tests/mlir-typed-class-array-fields.ts' },
        @{ Name = 'mlir-typed-class-array-fields-mixed'; Source = 'tests/mlir-typed-class-array-fields-mixed.ts' },
        @{ Name = 'mlir-typed-class-array-fields-reassign'; Source = 'tests/mlir-typed-class-array-fields-reassign.ts' },
        @{ Name = 'mlir-typed-class-array-fields-alias'; Source = 'tests/mlir-typed-class-array-fields-alias.ts' },
        @{ Name = 'classreferencewrites'; Source = 'tests/codegen-quality/classreferencewrites.ts' },
        @{ Name = 'mlir-module-record-value-stores'; Source = 'tests/mlir-module-record-value-stores.ts' }
    )) {
        $name = $case.Name
        $directory = Join-Path $scratch $name
        [IO.Directory]::CreateDirectory($directory) | Out-Null
        Copy-Item 'compiler/bin/Release/net10.0/Tsnet.Runtime.dll' $directory
        $source = $case.Source
        $module = if ($name -in @('classreferencewrites', 'mlir-module-record-value-stores')) { 'ES2022' } else { 'commonjs' }
        tsc.cmd $source --strict --target ES2022 --module $module --outDir "$directory/node"
        if ($LASTEXITCODE) { throw "TypeScript check failed: $name" }
        if ($module -eq 'ES2022') {
            '{"type":"module"}' | Set-Content "$directory/node/package.json" -Encoding UTF8
        }
        $expected = (& node "$directory/node/$name.js") -join "`n"
        if ($LASTEXITCODE) { throw "Node failed: $name" }

        dotnet $compiler --emit-mlir "$directory/default.mlir" $source "$directory/default.dll"
        if ($LASTEXITCODE) { throw "Default compilation failed: $name" }
        $actual = (& dotnet exec --runtimeconfig $config "$directory/default.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw "Default output differs from Node: $name" }

        $ErrorActionPreference = 'Continue'
        dotnet $compiler --no-dynamic --emit-mlir "$directory/typed.mlir" $source "$directory/typed.dll" 2> "$directory/rejection.txt"
        $ErrorActionPreference = 'Stop'
        if ($name -in @('mlir-typed-class-array-fields', 'classreferencewrites', 'mlir-module-record-value-stores')) {
            if ($LASTEXITCODE) { throw 'Direct class arrays were rejected' }
            $ir = [IO.File]::ReadAllText("$directory/typed.mlir")
            if ($ir -cne [IO.File]::ReadAllText("$directory/default.mlir")) {
                throw 'Default and typed-only compilation emitted different class-array code'
            }
            if ($name -in @('classreferencewrites', 'mlir-module-record-value-stores') -and
                ($ir -notmatch '"tsnet.clr_record_read"\(' -or
                 $ir -notmatch '"tsnet.clr_record_write"\(' -or
                 $ir -match 'func.call @__tsnet_(?:frame_(?:cache_const|read_cached_const)|property_get|index_get|index_set)\(')) {
                throw 'Class array record stores still use dynamic property or frame calls'
            }
            if ($name -eq 'mlir-typed-class-array-fields' -and
                ($ir -notmatch '"tsnet.clr_record_read"\(' -or
                 $ir -notmatch '"tsnet.clr_record_write"\(' -or
                 $ir -match 'func.call @__tsnet_create_class\(|func.call @__tsnet_resolve_this\(')) {
                throw 'Array fields did not use the same direct class code in both modes'
            }
            $actual = (& dotnet exec --runtimeconfig $config "$directory/typed.dll") -join "`n"
            if ($LASTEXITCODE -or $actual -cne $expected) { throw 'Typed output differs from Node' }
            dotnet $compiler --no-dynamic --no-optimize $source "$directory/unoptimized.dll"
            if ($LASTEXITCODE) { throw 'Unoptimized compilation failed' }
            $actual = (& dotnet exec --runtimeconfig $config "$directory/unoptimized.dll") -join "`n"
            if ($LASTEXITCODE -or $actual -cne $expected) { throw 'Unoptimized output differs from Node' }
        } elseif (-not $LASTEXITCODE) {
            throw "Unproved array field use was accepted: $name"
        }
    }
    $global:LASTEXITCODE = 0
} finally {
    $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
    $resolved = [IO.Path]::GetFullPath($scratch)
    if (-not $resolved.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to remove a directory outside the temporary root: $resolved"
    }
    Remove-Item -LiteralPath $resolved -Recurse -Force
    Pop-Location
}
