param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    if (-not $SkipBuild) {
        dotnet build compiler -c Release --no-restore --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Compiler build failed' }
        dotnet build runtime -c Release --no-restore --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Runtime build failed' }
    }

    $directory = Join-Path $env:TEMP ('nested-class-field-write-' + [guid]::NewGuid().ToString('N'))
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $runtimeConfig = '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}'
    try {
        foreach ($name in @('mlir-typed-class-method-list-regexp-predicate','mlir-typed-nested-class-field-write-unknown')) {
            $source = "tests/$name.ts"
            $nodeDirectory = Join-Path $directory "$name-node"
            tsc.cmd $source --strict --target ES2022 --module commonjs --outDir $nodeDirectory
            if ($LASTEXITCODE) { throw "Node reference compilation failed: $name" }
            $nodeEntry = Join-Path $nodeDirectory "$name.cjs"
            Move-Item -LiteralPath (Join-Path $nodeDirectory "$name.js") -Destination $nodeEntry
            $expected = (& node $nodeEntry) -join "`n"
            if ($LASTEXITCODE) { throw "Node reference execution failed: $name" }

            if ($name -eq 'mlir-typed-class-method-list-regexp-predicate') {
                foreach ($mode in @('typed', 'default')) {
                    $args = @('--backend', 'mlir')
                    if ($mode -eq 'typed') { $args += '--no-dynamic' }
                    $args += @('--emit-mlir', (Join-Path $directory "$mode.mlir"), $source, (Join-Path $directory "$mode.dll"))
                    & dotnet compiler/bin/Release/net10.0/tsnetc.dll @args
                    if ($LASTEXITCODE) { throw "Compiler failed: $mode / $name" }
                }
                $typed = [IO.File]::ReadAllText((Join-Path $directory 'typed.mlir'))
                if ($typed -cne [IO.File]::ReadAllText((Join-Path $directory 'default.mlir'))) {
                    throw 'Default and no-dynamic compilation emitted different code'
                }
                if ($typed -notmatch '!tsnet\.clr_class<' -or $typed -notmatch '!tsnet\.clr_record_list<' -or
                    $typed -notmatch 'func\.call @__tsnet_regexp_test\(' -or
                    [regex]::IsMatch($typed, 'func\.call @__tsnet_(?:property_get|index_get|call_function|resolve_this)\(')) {
                    throw 'Expected linked class fields, typed list predicates, and direct regex calls'
                }
                $assemblies = @('typed', 'default')
            } else {
                $previous = $ErrorActionPreference
                try {
                    $ErrorActionPreference = 'Continue'
                    $diagnostic = (& dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic $source (Join-Path $directory 'rejected.dll') 2>&1) -join "`n"
                    $status = $LASTEXITCODE
                } finally { $ErrorActionPreference = $previous }
                if ($status -eq 0 -or $diagnostic -notmatch 'Dynamic code is disabled') {
                    throw 'Expected --no-dynamic to reject the untyped field write'
                }
                & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --emit-mlir (Join-Path $directory 'default.mlir') $source (Join-Path $directory 'default.dll')
                if ($LASTEXITCODE) { throw 'Compatibility compilation failed' }
                $assemblies = @('default')
            }

            $outputDirectory = Join-Path $directory $name
            [IO.Directory]::CreateDirectory($outputDirectory) | Out-Null
            Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $outputDirectory
            foreach ($assembly in $assemblies) {
                $assemblySource = Join-Path $directory "$assembly.dll"
                Copy-Item $assemblySource $outputDirectory
                [IO.File]::WriteAllText((Join-Path $outputDirectory "$assembly.runtimeconfig.json"), $runtimeConfig)
                $actual = (& dotnet (Join-Path $outputDirectory "$assembly.dll")) -join "`n"
                if ($LASTEXITCODE -or $actual -cne $expected) {
                    throw "Output differed from Node: $name / $assembly`nExpected:`n$expected`nActual:`n$actual"
                }
            }
        }
    } finally {
        $resolved = [IO.Path]::GetFullPath($directory)
        $tempParent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
        if ($resolved.StartsWith($tempParent, [StringComparison]::OrdinalIgnoreCase)) {
            Remove-Item -LiteralPath $resolved -Recurse -Force
        }
    }
} finally {
    Pop-Location
}
