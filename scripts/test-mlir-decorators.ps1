param([switch]$SkipBuild)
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
    foreach($variant in @(
        @{Name='legacy-decorators';Legacy=$true;Define=$true},
        @{Name='legacy-decorators';Legacy=$true;Define=$false},
        @{Name='mlir-decorator-initializers';Legacy=$false;Define=$false}
    )) {
        $fixture=$variant.Name
        $suffix=if($variant.Define){''}else{'-assignment'}
        $directory=Join-Path $root "artifacts/mlir-native/frontend/$fixture$suffix"
        [IO.Directory]::CreateDirectory($directory) | Out-Null
        $project=Join-Path $directory 'tsconfig.json'
        $config=@{compilerOptions=@{strict=$true;target='ES2022';module='commonjs';rootDir="$root/tests";useDefineForClassFields=$variant.Define;experimentalDecorators=$variant.Legacy;outDir="$directory/node"};files=@("$root/tests/$fixture.ts")} | ConvertTo-Json -Depth 4
        [IO.File]::WriteAllText($project,$config)
        tsc.cmd --project $project
        if($LASTEXITCODE){throw "Node decorator compilation failed: $fixture$suffix"}
        $expected=(& node "$directory/node/$fixture.js") -join "`n"
        if($LASTEXITCODE){throw "Node decorator failed: $fixture$suffix"}
        foreach($optimize in @($true,$false)) {
            $output=if($optimize){$directory}else{"$directory-unoptimized"}
            [IO.Directory]::CreateDirectory($output) | Out-Null
            $options=if($optimize){@()}else{@('--mlir-pipeline','builtin.module()')}
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --project $project @options --emit-mlir "$output/input.mlir" "tests/$fixture.ts" "$output/App.dll"
            if($LASTEXITCODE){throw "MLIR decorator compilation failed: $fixture$suffix (optimized=$optimize)"}
            Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $output -Force
            '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}' | Set-Content "$output/App.runtimeconfig.json"
            $actual=(& dotnet "$output/App.dll") -join "`n"
            if($LASTEXITCODE -or $actual -cne $expected){throw "Decorator output mismatch: $fixture$suffix (optimized=$optimize)`nActual:`n$actual`nNode:`n$expected"}
            $actual | Set-Content "$output/output.txt" -Encoding UTF8
            Write-Host "PASS $fixture$suffix vs Node (optimized=$optimize)"
        }
    }
} finally { Pop-Location }
