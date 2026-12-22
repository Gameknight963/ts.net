$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $directory = Join-Path $env:TEMP ('tsnet-linked-record-field-' + [guid]::NewGuid().ToString('N'))
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    try {
        $runtimeConfig = '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}'
        Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force
        foreach ($name in @('mlir-linked-record-field', 'mlir-linked-record-field-structural')) {
            $source = "tests/$name.ts"
            $nodeDirectory = Join-Path $directory "$name/node"
            [IO.Directory]::CreateDirectory($nodeDirectory) | Out-Null
            tsc.cmd $source --strict --target ES2022 --module ES2022 --outDir $nodeDirectory
            if ($LASTEXITCODE) { throw "TypeScript failed for $name." }
            [IO.File]::WriteAllText((Join-Path $nodeDirectory 'package.json'), '{"type":"module"}')
            $expected = (& node (Join-Path $nodeDirectory "$name.js")) -join "`n"
            if ($LASTEXITCODE) { throw "Node failed for $name." }

            if ($name -eq 'mlir-linked-record-field') {
                foreach ($mode in @('typed', 'default')) {
                    $arguments = @('--backend', 'mlir', '--emit-mlir', (Join-Path $directory "$name.$mode.mlir"))
                    if ($mode -eq 'typed') { $arguments += '--no-dynamic' }
                    $arguments += @($source, (Join-Path $directory "$name.$mode.dll"))
                    & dotnet compiler/bin/Release/net10.0/tsnetc.dll @arguments
                    if ($LASTEXITCODE) { throw "$mode compilation failed for $name." }
                }
                if ([IO.File]::ReadAllText((Join-Path $directory "$name.typed.mlir")) -cne
                    [IO.File]::ReadAllText((Join-Path $directory "$name.default.mlir"))) {
                    throw 'Default and --no-dynamic emitted different MLIR for the closed class receiver.'
                }
                $assemblies = @('typed', 'default')
            } else {
                $previous = $ErrorActionPreference
                try {
                    $ErrorActionPreference = 'Continue'
                    $diagnostic = (& dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic `
                        $source (Join-Path $directory "$name.rejected.dll") 2>&1) -join "`n"
                    $status = $LASTEXITCODE
                } finally { $ErrorActionPreference = $previous }
                if ($status -eq 0 -or $diagnostic -notmatch 'Dynamic code is disabled') {
                    throw 'A structurally compatible object was incorrectly treated as a proven class instance.'
                }
                & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir `
                    $source (Join-Path $directory "$name.default.dll")
                if ($LASTEXITCODE) { throw "Compatibility compilation failed for $name." }
                $assemblies = @('default')
            }

            foreach ($mode in $assemblies) {
                [IO.File]::WriteAllText((Join-Path $directory "$name.$mode.runtimeconfig.json"), $runtimeConfig)
                $actual = (& dotnet (Join-Path $directory "$name.$mode.dll")) -join "`n"
                if ($LASTEXITCODE -or $actual -cne $expected) {
                    throw "$mode output differs from Node for $name. Expected [$expected], actual [$actual]."
                }
            }
            Write-Output "PASS ${name}: Node output and typed-path checks match [$expected]"
        }
    } finally { Remove-Item -LiteralPath $directory -Recurse -Force }
} finally { Pop-Location }
