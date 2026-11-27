param([switch]$SkipBuild,[switch]$CompareLegacy,[string[]]$Fixtures=@('async-binding-initialization','csharp-backend-async','await-return','await-expressions','await-assignments','await-exceptions','await-loops','await-switch','await-destructuring','await-destructuring-rest','await-optional-chaining','generators','async-generators','destructuring-assignment','destructuring-assignment-order','await-job-order','await-conditional-paths','await-statement-values','async-numeric-arguments','custom-async-iterables','await-return-modules','await-statements-modules','csharp-backend-module-await','await-class-definitions','await-class-context','await-using'))
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    if(-not $SkipBuild) {
        dotnet build compiler/Tsnet.Compiler.csproj -c Release --nologo -v quiet -p:UseSharedCompilation=false
        if($LASTEXITCODE){throw 'Compiler build failed'}
        dotnet build runtime/Tsnet.Runtime.csproj -c Release --nologo -v quiet -p:UseSharedCompilation=false
        if($LASTEXITCODE){throw 'Runtime build failed'}
    }
    $directory=Join-Path $root 'artifacts/csharp-async-tests'
    foreach($fixture in $Fixtures) {
        $module=if($fixture -in @('csharp-backend-module-await','await-class-definitions','await-class-context','await-using')){'ESNext'}else{'commonjs'}
        tsc.cmd "tests/$fixture.ts" --strict --target ES2022 --module $module --lib ESNext,DOM --skipDefaultLibCheck --outDir "$directory/node"
        if($LASTEXITCODE){throw "Node reference compilation failed: $fixture"}
        $reference="$directory/node/$fixture.js"
        if($module -eq 'ESNext') {Copy-Item -LiteralPath $reference -Destination "$directory/node/$fixture.mjs" -Force;$reference="$directory/node/$fixture.mjs"}
        $expected=(& node $reference) -join "`n"
        if($LASTEXITCODE){throw "Node execution failed: $fixture"}
        $backends=if($CompareLegacy){@('il','csharp','hybrid')}else{@('csharp')}
        foreach($backend in $backends) {
            $output=Join-Path $directory "$fixture/$backend"
            New-Item -ItemType Directory -Force $output | Out-Null
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend $backend "tests/$fixture.ts" "$output/App.dll"
            if($LASTEXITCODE){throw "Compilation failed: $fixture $backend"}
            Copy-Item -LiteralPath 'runtime/bin/Release/net10.0/Tsnet.Runtime.dll' -Destination "$output/Tsnet.Runtime.dll" -Force
            '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}' | Set-Content "$output/App.runtimeconfig.json"
            $actual=(& dotnet "$output/App.dll") -join "`n"
            if($LASTEXITCODE -or $actual -cne $expected){throw "Output differs from Node: $fixture $backend`n$actual`nExpected:`n$expected"}
            Write-Host "PASS $fixture $backend vs Node"
        }
    }
    $global:LASTEXITCODE=0
} finally {Pop-Location}
