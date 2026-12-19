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
    $directory = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-string-accumulator-' + [guid]::NewGuid().ToString('N'))
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    try {
        Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory
        $config = '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}'
        foreach ($name in @('mlir-defined-string-accumulator', 'mlir-defined-string-accumulator-reassignment')) {
            $source = "tests/$name.ts"
            $nodeDirectory = Join-Path $directory "$name-node"
            tsc.cmd $source --strict --target ES2022 --module commonjs --outDir $nodeDirectory
            if ($LASTEXITCODE) { throw "TypeScript failed: $name" }
            $expected = (& node (Join-Path $nodeDirectory "$name.js")) -join "`n"
            if ($LASTEXITCODE) { throw "Node failed: $name" }

            foreach ($mode in @('typed', 'default')) {
                $assembly = Join-Path $directory "$name-$mode.dll"
                $mlir = Join-Path $directory "$name-$mode.mlir"
                $arguments = @('--backend', 'mlir', '--emit-mlir', $mlir)
                if ($mode -eq 'typed') { $arguments += '--no-dynamic' }
                $arguments += @($source, $assembly)
                $reject = $name -eq 'mlir-defined-string-accumulator-reassignment' -and $mode -eq 'typed'
                $previousPreference = $ErrorActionPreference
                try {
                    if ($reject) { $ErrorActionPreference = 'Continue' }
                    $diagnostic = (& dotnet compiler/bin/Release/net10.0/tsnetc.dll @arguments 2>&1) -join "`n"
                }
                finally { $ErrorActionPreference = $previousPreference }
                if ($reject) {
                    if ($LASTEXITCODE -eq 0 -or $diagnostic -notmatch 'Dynamic code is disabled') {
                        throw 'Reassignment must retain the general path'
                    }
                    continue
                }
                if ($LASTEXITCODE) { throw "$name $mode compilation failed: $diagnostic" }
                [IO.File]::WriteAllText((Join-Path $directory "$name-$mode.runtimeconfig.json"), $config)
                $actual = (& dotnet $assembly) -join "`n"
                if ($LASTEXITCODE -or $actual -cne $expected) {
                    throw "$name $mode differs from Node: $actual (expected $expected)"
                }
            }
            if ($name -eq 'mlir-defined-string-accumulator') {
                if ((Get-FileHash (Join-Path $directory "$name-typed.mlir") -Algorithm SHA256).Hash -ne
                    (Get-FileHash (Join-Path $directory "$name-default.mlir") -Algorithm SHA256).Hash) {
                    throw 'Default and --no-dynamic emitted different MLIR'
                }
            }
            Write-Output "$name matches Node"
        }
    }
    finally {
        $resolved = [IO.Path]::GetFullPath($directory)
        $parent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
        if ($resolved.StartsWith($parent, [StringComparison]::OrdinalIgnoreCase)) {
            Remove-Item -LiteralPath $resolved -Recurse -Force
        }
    }
}
finally { Pop-Location }
