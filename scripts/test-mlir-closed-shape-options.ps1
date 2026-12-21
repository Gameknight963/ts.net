$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $directory = Join-Path $env:TEMP ('tsnet-closed-shape-options-' + [guid]::NewGuid().ToString('N'))
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    try {
        $runtimeConfig = '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}'
        Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force
        foreach ($name in @('empty', 'live', 'mutation')) {
            $source = "tests/mlir-closed-shape-options-$name.ts"
            $nodeDirectory = Join-Path $directory "$name/node"
            [IO.Directory]::CreateDirectory($nodeDirectory) | Out-Null
            tsc.cmd $source --strict --target ES2022 --module commonjs --outDir $nodeDirectory
            if ($LASTEXITCODE) { throw "Node compilation failed for $name options." }
            $expected = (& node (Join-Path $nodeDirectory "mlir-closed-shape-options-$name.js")) -join "`n"
            if ($LASTEXITCODE) { throw "Node failed for $name options." }

            foreach ($mode in @('typed', 'default')) {
                $arguments = @('--backend', 'mlir', '--emit-mlir', (Join-Path $directory "$name.$mode.mlir"))
                if ($mode -eq 'typed') { $arguments += '--no-dynamic' }
                $arguments += @($source, (Join-Path $directory "$name.$mode.dll"))
                & dotnet compiler/bin/Release/net10.0/tsnetc.dll @arguments
                if ($LASTEXITCODE) { throw "$mode compilation failed for $name options." }
                [IO.File]::WriteAllText((Join-Path $directory "$name.$mode.runtimeconfig.json"), $runtimeConfig)
                $actual = (& dotnet (Join-Path $directory "$name.$mode.dll")) -join "`n"
                if ($LASTEXITCODE -or $actual -cne $expected) {
                    throw "$mode output differs from Node for $name options. Expected [$expected], actual [$actual]."
                }
            }
            if ([IO.File]::ReadAllText((Join-Path $directory "$name.typed.mlir")) -cne
                [IO.File]::ReadAllText((Join-Path $directory "$name.default.mlir"))) {
                throw "Default and --no-dynamic emitted different MLIR for $name options."
            }

            $mlir = [IO.File]::ReadAllText((Join-Path $directory "$name.typed.mlir"))
            if ($mlir -match 'func\.func @use_f\d+\([^\r\n]*!tsnet\.value') {
                throw "$name options kept a general object parameter in the typed helper."
            }
            if ($name -eq 'empty' -and $mlir -match 'func\.call @__tsnet_box_string') {
                throw 'The empty options case still performs a dynamic property lookup.'
            }
            if ($name -eq 'mutation' -and $mlir -notmatch 'tsnet\.clr_record_write') {
                throw 'The mutation case did not retain its write to the typed options record.'
            }
            Write-Output "PASS $name shape options: Node output and paired MLIR match [$expected]"
        }
    } finally { Remove-Item -LiteralPath $directory -Recurse -Force }
} finally { Pop-Location }
