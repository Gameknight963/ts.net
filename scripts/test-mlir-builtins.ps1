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
    foreach($fixture in @('mlir-host-builtins','debugger','proxy','text-encoding','urls','url-search-params','headers','events','abort-signals','shared-buffer','iterator-from','bigint-literals','intl-number-format','function-constructors','weak-ref','finalization-registry','writable-streams','transform-streams','text-encoding-streams','compression-streams')) {
        if($Cases -and $fixture -notin $Cases){continue}
        $directory=Join-Path $root "artifacts/mlir-native/frontend/$fixture"
        [IO.Directory]::CreateDirectory($directory) | Out-Null
        tsc.cmd "tests/$fixture.ts" --strict --target ES2022 --lib 'ESNext,DOM,DOM.Iterable' --module commonjs --outDir "$directory/node"
        if($LASTEXITCODE){throw "Node builtin compilation failed: $fixture"}
        $expected=(& node "$directory/node/$fixture.js") -join "`n"
        if($LASTEXITCODE){throw "Node builtin failed: $fixture"}
        foreach($optimize in @($true,$false)) {
            $output=if($optimize){$directory}else{"$directory-unoptimized"}
            [IO.Directory]::CreateDirectory($output) | Out-Null
            $options=if($optimize){@()}else{@('--mlir-pipeline','builtin.module()')}
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir @options --emit-mlir "$output/input.mlir" "tests/$fixture.ts" "$output/App.dll"
            if($LASTEXITCODE){throw "MLIR builtin compilation failed: $fixture (optimized=$optimize)"}
            Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $output -Force
            '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}' | Set-Content "$output/App.runtimeconfig.json"
            $actual=(& dotnet "$output/App.dll") -join "`n"
            if($LASTEXITCODE -or $actual -cne $expected){throw "Builtin output mismatch: $fixture (optimized=$optimize)`nActual:`n$actual`nNode:`n$expected"}
            $actual | Set-Content "$output/output.txt" -Encoding UTF8
            Write-Host "PASS $fixture vs Node (optimized=$optimize)"
        }
    }
} finally { Pop-Location }
