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
    $directory = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-record-spreads-' + [guid]::NewGuid().ToString('N'))
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    try {
        Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory
        $config = '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}'
        foreach ($name in @('mlir-typed-record-spreads', 'mlir-record-spread-nested',
            'mlir-record-spread-nested-shapes', 'mlir-record-spread-nested-getter',
            'mlir-record-spread-nested-delete', 'mlir-record-spread-key-order',
            'mlir-record-spread-unstable-order', 'mlir-record-spread-getter',
            'mlir-record-spread-alias-delete', 'mlir-record-spread-define-property',
            'mlir-record-spread-two-sources', 'mlir-record-spread-missing',
            'mlir-record-spread-numeric-keys')) {
            $source = "tests/$name.ts"
            $nodeDirectory = Join-Path $directory "$name-node"
            tsc.cmd $source --strict --target ES2022 --module commonjs --outDir $nodeDirectory
            if ($LASTEXITCODE) { throw "TypeScript failed: $name" }
            $expected = (& node (Join-Path $nodeDirectory "$name.js")) -join "`n"
            if ($LASTEXITCODE) { throw "Node failed: $name" }
            $typed = $name -in @('mlir-typed-record-spreads', 'mlir-record-spread-nested')
            foreach ($mode in @('strict', 'default')) {
                $assembly = Join-Path $directory "$name-$mode.dll"
                $mlir = Join-Path $directory "$name-$mode.mlir"
                $arguments = @('--backend', 'mlir', '--emit-mlir', $mlir)
                if ($mode -eq 'strict') { $arguments += '--no-dynamic' }
                $arguments += @($source, $assembly)
                $previousPreference = $ErrorActionPreference
                try {
                    if (-not $typed -and $mode -eq 'strict') { $ErrorActionPreference = 'Continue' }
                    $diagnostic = (& dotnet compiler/bin/Release/net10.0/tsnetc.dll @arguments 2>&1) -join "`n"
                }
                finally { $ErrorActionPreference = $previousPreference }
                if (-not $typed -and $mode -eq 'strict') {
                    if ($LASTEXITCODE -eq 0 -or $diagnostic -notmatch 'Dynamic code is disabled') {
                        throw "$name should retain the compatibility path"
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
            if ($typed) {
                $strictMlir = [IO.File]::ReadAllText((Join-Path $directory "$name-strict.mlir"))
                if ($strictMlir -cne [IO.File]::ReadAllText((Join-Path $directory "$name-default.mlir"))) {
                    throw 'Default and --no-dynamic emitted different code'
                }
                if ($strictMlir -notmatch '"tsnet.clr_record_read"' -or
                    $strictMlir -notmatch '"tsnet.clr_record_write"') {
                    throw 'The spread did not copy typed record fields'
                }
            }
            Write-Output "$name matches Node"
        }
    }
    finally {
        $target = [IO.Path]::GetFullPath($directory)
        $temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
        if ($target.StartsWith($temp, [StringComparison]::OrdinalIgnoreCase)) {
            Remove-Item -LiteralPath $target -Recurse -Force
        }
    }
}
finally { Pop-Location }
