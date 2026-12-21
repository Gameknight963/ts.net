param([switch]$SkipBuild)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    if(-not $SkipBuild) {
        & "$PSScriptRoot/test-mlir-bridge.ps1"
        if($LASTEXITCODE){throw 'MLIR bridge build failed'}
        $native=Join-Path $root 'artifacts/mlir-native/build/Release/tsnet_mlir.dll'
        dotnet build compiler -c Release --nologo -v quiet "-p:TsnetMlirNativeLibrary=$native"
        if($LASTEXITCODE){throw 'Compiler build failed'}
        dotnet build runtime -c Release --nologo -v quiet
        if($LASTEXITCODE){throw 'Runtime build failed'}
    }

    $destination=Join-Path $root 'artifacts/mlir-native/union-record-list-filter'
    [IO.Directory]::CreateDirectory($destination) | Out-Null
    $runtimeConfig='{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}'
    foreach($fixture in @('mlir-typed-union-record-list-filter','mlir-typed-union-record-list-field-filter-single','mlir-typed-union-record-list-field-filter','mlir-typed-union-record-list-filter-missing-field','mlir-typed-union-record-list-filter-alias')) {
        $directory=Join-Path $destination $fixture
        [IO.Directory]::CreateDirectory($directory) | Out-Null
        $source="tests/$fixture.ts"
        tsc.cmd $source --strict --target ES2022 --module commonjs --outDir "$directory/node"
        if($LASTEXITCODE){throw "Node compilation failed: $fixture"}
        $expected=(& node "$directory/node/$fixture.js") -join "`n"
        if($LASTEXITCODE){throw "Node failed: $fixture"}

        if($fixture -in @('mlir-typed-union-record-list-filter','mlir-typed-union-record-list-field-filter-single','mlir-typed-union-record-list-field-filter')) {
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic --emit-mlir "$directory/typed.mlir" $source "$directory/Typed.dll"
            if($LASTEXITCODE){throw 'Typed-only compilation failed'}
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE){throw 'Default compilation failed'}
            $typed=[IO.File]::ReadAllText("$directory/typed.mlir")
            if($typed -cne [IO.File]::ReadAllText("$directory/default.mlir")){
                throw 'Default and typed-only compilation emitted different code'
            }
            if($typed -notmatch '!tsnet\.clr_record_list<' -or
                $typed -notmatch '!tsnet\.optional_string' -or
                $typed -notmatch 'func\.call @__tsnet_regexp_test\(' -or
                $typed.Contains('tsnet.make_function') -or $typed.Contains('func.call @__tsnet_call_function(') -or
                $typed.Contains('func.call @__tsnet_property_get(')){
                throw 'Expected typed union rows and direct filter/predicate loops'
            }
            $assemblies=@('Typed','Default')
        } else {
            $previous=$ErrorActionPreference
            try {
                $ErrorActionPreference='Continue'
                $diagnostic=(& dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic $source "$directory/Rejected.dll" 2>&1) -join "`n"
                $status=$LASTEXITCODE
            } finally { $ErrorActionPreference=$previous }
            if($status -eq 0 -or $diagnostic -notmatch 'Dynamic code is disabled'){
                throw "Expected typed-only rejection for the unsafe boundary: $fixture"
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE){throw "Compatibility compilation failed: $fixture"}
            $assemblies=@('Default')
        }

        Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force
        foreach($assembly in $assemblies) {
            $configPath=Join-Path $directory "$assembly.runtimeconfig.json"
            [IO.File]::WriteAllText($configPath,$runtimeConfig)
            $actual=(& dotnet "$directory/$assembly.dll") -join "`n"
            if($LASTEXITCODE -or $actual -cne $expected){
                throw "Output differs from Node: $fixture ($assembly)`nExpected:`n$expected`nActual:`n$actual"
            }
        }
    }
} finally { Pop-Location }
