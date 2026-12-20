param([switch]$SkipBuild,[string[]]$Cases)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $native=Join-Path $root 'artifacts/mlir-native/build/Release/tsnet_mlir.dll'
    if(-not $SkipBuild) {
        dotnet build tsnet.sln -c Release --nologo -v quiet -m:1 -nr:false -p:UseSharedCompilation=false "-p:TsnetMlirNativeLibrary=$native"
        if($LASTEXITCODE){throw 'MLIR compiler build failed'}
    }
    $installedNative=Join-Path $root 'compiler/bin/Release/net10.0/tsnet_mlir.dll'
    if(-not (Test-Path -LiteralPath $installedNative) -or
        (Get-FileHash -LiteralPath $native).Hash -ne (Get-FileHash -LiteralPath $installedNative).Hash) {
        Copy-Item -LiteralPath $native -Destination $installedNative -Force
    }
    $destination=Join-Path $root 'artifacts/mlir-native/frontend'
    foreach($fixture in @('mlir-modules','modules','default-modules','module-this','module-namespace-order','module-namespace-definition','mlir-closed-namespace','mlir-closed-namespace-fallback','mlir-module-record-rebind','closure-module-access','mlir-imported-class-effects','dynamic-import','dynamic-import-bindings','import-meta','top-level-await','top-level-await-cycle','top-level-await-siblings','top-level-await-errors','top-level-await-var','csharp-backend-module-await','await-class-definitions','await-class-context','decorators-modules','tagged-templates-modules','json-modules','using-modules','await-using-modules','disposable-stack-modules')) {
        if($Cases -and $fixture -notin $Cases){continue}
        $directory=Join-Path $destination $fixture
        [IO.Directory]::CreateDirectory($directory) | Out-Null
        if($fixture -eq 'json-modules') {
            tsc.cmd "tests/$fixture.ts" --strict --target ES2022 --module ESNext --moduleResolution bundler --resolveJsonModule --esModuleInterop --outDir "$directory/node"
        } else {
            tsc.cmd "tests/$fixture.ts" --strict --target ES2022 --module ES2022 --outDir "$directory/node"
        }
        if($LASTEXITCODE){throw "Node module compilation failed: $fixture"}
        '{"type":"module"}' | Set-Content "$directory/node/package.json" -Encoding UTF8
        $expected=(& node "$directory/node/$fixture.js") -join "`n"
        if($LASTEXITCODE){throw "Node module failed: $fixture"}
        foreach($optimize in @($true,$false)) {
            $output=if($optimize){$directory}else{"$directory-unoptimized"}
            [IO.Directory]::CreateDirectory($output) | Out-Null
            $options=if($optimize){@()}else{@('--mlir-pipeline','builtin.module()')}
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir @options --emit-mlir "$output/input.mlir" "tests/$fixture.ts" "$output/App.dll"
            if($LASTEXITCODE){throw "MLIR module compilation failed: $fixture (optimized=$optimize)"}
            Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $output -Force
            '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}' | Set-Content "$output/App.runtimeconfig.json"
            $actual=(& dotnet "$output/App.dll") -join "`n"
            if($LASTEXITCODE -or $actual -cne $expected){throw "Module output mismatch: $fixture (optimized=$optimize)`nActual:`n$actual`nNode:`n$expected"}
            if($fixture -in @('mlir-closed-namespace','mlir-module-record-rebind')) {
                dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir @options --no-dynamic --emit-mlir "$output/typed.mlir" "tests/$fixture.ts" "$output/App.dll"
                if($LASTEXITCODE -or (Get-FileHash "$output/typed.mlir").Hash -ne (Get-FileHash "$output/input.mlir").Hash){
                    throw "Typed module must use the same code in both modes: $fixture"
                }
            }
            $actual | Set-Content "$output/output.txt" -Encoding UTF8
            Write-Host "PASS $fixture vs Node (optimized=$optimize)"
        }
    }
    foreach($optimize in @($true,$false)) {
        $output=Join-Path $destination $(if($optimize){'mlir-module-roots'}else{'mlir-module-roots-unoptimized'})
        [IO.Directory]::CreateDirectory($output) | Out-Null
        $options=if($optimize){@()}else{@('--mlir-pipeline','builtin.module()')}
        dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir @options tests/mlir-module-roots.ts "$output/App.dll"
        if($LASTEXITCODE){throw 'Module root fixture compilation failed'}
        dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll --check-capture-roots "$output/App.dll"
        if($LASTEXITCODE){throw 'Separate module entry root checks failed'}
    }
} finally { Pop-Location }
