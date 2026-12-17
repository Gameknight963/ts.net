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

    $name = 'mlir-typed-union-list-alias'
    $directory = Join-Path $env:TEMP ($name + '-' + [guid]::NewGuid().ToString('N'))
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $source = "tests/$name.ts"
    $runtimeConfig = '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}'
    try {
        $nodeDirectory = Join-Path $directory 'node'
        tsc.cmd $source --strict --target ES2022 --module commonjs --outDir $nodeDirectory
        if ($LASTEXITCODE) { throw 'Node reference compilation failed' }
        $nodeEntry = Join-Path $nodeDirectory "$name.cjs"
        Move-Item -LiteralPath (Join-Path $nodeDirectory "$name.js") -Destination $nodeEntry
        $expected = (& node $nodeEntry) -join "`n"
        if ($LASTEXITCODE) { throw 'Node reference execution failed' }

        foreach ($mode in @('typed', 'default')) {
            $args = @('--backend', 'mlir')
            if ($mode -eq 'typed') { $args += '--no-dynamic' }
            $args += @('--emit-mlir', (Join-Path $directory "$mode.mlir"), $source, (Join-Path $directory "$mode.dll"))
            & dotnet compiler/bin/Release/net10.0/tsnetc.dll @args
            if ($LASTEXITCODE) { throw "Compiler failed: $mode" }
        }

        $typed = [IO.File]::ReadAllText((Join-Path $directory 'typed.mlir'))
        if ($typed -cne [IO.File]::ReadAllText((Join-Path $directory 'default.mlir'))) {
            throw 'Default and typed-only compilation emitted different code'
        }
        if ($typed -notmatch 'tsnet\.clr_record_list<' -or
            $typed -notmatch '"tsnet\.clr_list_append"' -or
            $typed -notmatch '"tsnet\.string_equal"' -or
            [regex]::IsMatch($typed, 'func\.call @__tsnet_(?:resolve_this|property_get|index_get|call_function)\(')) {
            throw 'Expected typed list rows and direct string field comparisons'
        }

        Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory
        [IO.File]::WriteAllText((Join-Path $directory 'typed.runtimeconfig.json'), $runtimeConfig)
        [IO.File]::WriteAllText((Join-Path $directory 'default.runtimeconfig.json'), $runtimeConfig)
        foreach ($mode in @('typed', 'default')) {
            $actual = (& dotnet (Join-Path $directory "$mode.dll")) -join "`n"
            if ($LASTEXITCODE -or $actual -cne $expected) {
                throw "Node output differed from $mode output`nExpected:`n$expected`nActual:`n$actual"
            }
        }
        Write-Output 'Union list aliases: Node output and paired typed MLIR match'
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
