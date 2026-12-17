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

    $name = 'mlir-typed-nested-constructor-record-parameter'
    $directory = Join-Path $root "artifacts/mlir-native/$name"
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $runtimeConfig = '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}'

    $fixtures = @(
        @{ Name = $name; Typed = $true },
        @{ Name = "$name-mismatched"; Typed = $false },
        @{ Name = "$name-aliased"; Typed = $false },
        @{ Name = "$name-aliased-write"; Typed = $true }
    )
    foreach ($fixture in $fixtures) {
        $source = "tests/$($fixture.Name).ts"
        $fixtureDirectory = Join-Path $directory $fixture.Name
        [IO.Directory]::CreateDirectory($fixtureDirectory) | Out-Null
        $nodeDirectory = Join-Path $fixtureDirectory 'node'
        tsc.cmd $source --strict --target ES2022 --module commonjs --outDir $nodeDirectory
        if ($LASTEXITCODE) { throw "Node compilation failed: $($fixture.Name)" }
        $expected = (& node "$nodeDirectory/$($fixture.Name).js") -join "`n"
        if ($LASTEXITCODE) { throw "Node execution failed: $($fixture.Name)" }

        if ($fixture.Typed) {
            foreach ($mode in @('typed', 'default')) {
                $args = @('--backend', 'mlir')
                if ($mode -eq 'typed') { $args += '--no-dynamic' }
                $args += @('--emit-mlir', "$fixtureDirectory/$mode.mlir", $source, "$fixtureDirectory/$mode.dll")
                & dotnet compiler/bin/Release/net10.0/tsnetc.dll @args
                if ($LASTEXITCODE) { throw "Compiler failed: $mode" }
            }
            $typedMlir = [IO.File]::ReadAllText("$fixtureDirectory/typed.mlir")
            if ($typedMlir -cne [IO.File]::ReadAllText("$fixtureDirectory/default.mlir")) {
                throw 'Default and typed-only compilation emitted different code'
            }
            if ($typedMlir -notmatch '!tsnet\.clr_record<' -or
                $typedMlir -notmatch '"tsnet\.clr_record_read"' -or
                $typedMlir -notmatch 'func\.call @__tsnet_regexp_test\(' -or
                [regex]::IsMatch($typedMlir, 'func\.call @__tsnet_(?:resolve_this|property_get|index_get|call_function)\(')) {
                throw 'Expected direct linked-field, record, and RegExp access'
            }
            $assemblies = @('typed', 'default')
        } else {
            $previous = $ErrorActionPreference
            try {
                $ErrorActionPreference = 'Continue'
                $diagnostic = (& dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic `
                    $source "$fixtureDirectory/rejected.dll" 2>&1) -join "`n"
                $status = $LASTEXITCODE
            } finally { $ErrorActionPreference = $previous }
            if ($status -eq 0 -or $diagnostic -notmatch 'Dynamic code is disabled') {
                throw "Expected strict rejection: $($fixture.Name)"
            }
            & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir `
                --emit-mlir "$fixtureDirectory/default.mlir" $source "$fixtureDirectory/default.dll"
            if ($LASTEXITCODE) { throw "Compatibility compilation failed: $($fixture.Name)" }
            $assemblies = @('default')
        }

        Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $fixtureDirectory -Force
        foreach ($assembly in $assemblies) {
            [IO.File]::WriteAllText("$fixtureDirectory/$assembly.runtimeconfig.json", $runtimeConfig)
            $actual = (& dotnet "$fixtureDirectory/$assembly.dll") -join "`n"
            if ($LASTEXITCODE -or $actual -cne $expected) {
                throw "Output differs from Node: $($fixture.Name) ($assembly)`nExpected:`n$expected`nActual:`n$actual"
            }
        }
    }
} finally {
    Pop-Location
}
