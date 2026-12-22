$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $name = 'mlir-class-record-forward'
    $directory = Join-Path $root "artifacts/mlir-native/$name"
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $runtimeConfig = '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}'
    foreach ($fixture in @('mlir-typed-class-record-forward', 'mlir-typed-class-record-forward-incompatible')) {
        $fixtureDirectory = Join-Path $directory $fixture
        [IO.Directory]::CreateDirectory($fixtureDirectory) | Out-Null
        Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $fixtureDirectory -Force
        $source = "tests/$fixture.ts"
        $nodeDirectory = Join-Path $fixtureDirectory 'node'
        tsc $source --strict --target ES2022 --module commonjs --outDir $nodeDirectory
        if ($LASTEXITCODE) { throw "Node compilation failed: $fixture" }
        $expected = (& node (Join-Path $nodeDirectory "$fixture.js")) -join "`n"
        if ($LASTEXITCODE) { throw "Node execution failed: $fixture" }

        if ($fixture -eq 'mlir-typed-class-record-forward') {
            foreach ($mode in @('typed', 'default')) {
                $arguments = @('--backend', 'mlir')
                if ($mode -eq 'typed') { $arguments += '--no-dynamic' }
                $arguments += @('--emit-mlir', (Join-Path $fixtureDirectory "$mode.mlir"), $source,
                    (Join-Path $fixtureDirectory "$mode.dll"))
                & dotnet compiler/bin/Release/net10.0/tsnetc.dll @arguments
                if ($LASTEXITCODE) { throw "Compiler failed: $fixture ($mode)" }
            }
            if ([IO.File]::ReadAllText((Join-Path $fixtureDirectory 'typed.mlir')) -cne
                [IO.File]::ReadAllText((Join-Path $fixtureDirectory 'default.mlir'))) {
                throw 'Default and --no-dynamic emitted different record-forwarding code.'
            }
            $typedMlir = [IO.File]::ReadAllText((Join-Path $fixtureDirectory 'typed.mlir'))
            if ($typedMlir -notmatch '"tsnet\.clr_record_read"' -or
                $typedMlir -notmatch '"tsnet\.clr_record_write"' -or
                $typedMlir -match 'func\.call @__tsnet_(record_field|property_get)') {
                throw 'Record forwarding did not use typed record reads and writes.'
            }
            $assemblies = @('typed', 'default')
        } else {
            $previous = $ErrorActionPreference
            try {
                $ErrorActionPreference = 'Continue'
                $rejectArguments = @('--backend', 'mlir', '--no-dynamic', $source,
                    (Join-Path $fixtureDirectory 'rejected.dll'))
                $diagnostic = (& dotnet compiler/bin/Release/net10.0/tsnetc.dll @rejectArguments 2>&1) -join "`n"
                $status = $LASTEXITCODE
            } finally { $ErrorActionPreference = $previous }
            if ($status -eq 0 -or $diagnostic -notmatch 'Dynamic code is disabled') {
                throw 'Expected incompatible record producers to be rejected with --no-dynamic.'
            }
            $defaultArguments = @('--backend', 'mlir', '--emit-mlir',
                (Join-Path $fixtureDirectory 'default.mlir'), $source,
                (Join-Path $fixtureDirectory 'default.dll'))
            & dotnet compiler/bin/Release/net10.0/tsnetc.dll @defaultArguments
            if ($LASTEXITCODE) { throw "Compatibility compilation failed: $fixture" }
            $assemblies = @('default')
        }

        foreach ($assembly in $assemblies) {
            [IO.File]::WriteAllText((Join-Path $fixtureDirectory "$assembly.runtimeconfig.json"), $runtimeConfig)
            $actual = (& dotnet (Join-Path $fixtureDirectory "$assembly.dll")) -join "`n"
            if ($LASTEXITCODE -or $actual -cne $expected) {
                throw "Output differs from Node: $fixture ($assembly)`nExpected:`n$expected`nActual:`n$actual"
            }
        }
    }
    Write-Host 'Class record forwarding matches Node; typed and default MLIR match.'
} finally {
    Pop-Location
}
