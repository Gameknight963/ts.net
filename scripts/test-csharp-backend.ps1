param([switch]$SkipBuild,[switch]$CompareLegacy)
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
    $compiler=Join-Path $root 'compiler/bin/Release/net10.0/tsnetc.dll'
    $runtime=Join-Path $root 'runtime/bin/Release/net10.0/Tsnet.Runtime.dll'
    $directory=Join-Path $root 'artifacts/csharp-backend-tests'
    $fixtures=@('csharp-backend','csharp-backend-call-order','csharp-backend-switch','csharp-backend-objects','csharp-backend-iteration')
    $sources=@($fixtures | ForEach-Object {"tests/$_.ts"})
    tsc.cmd @sources --strict --target ES2022 --module commonjs --lib ESNext,DOM --skipDefaultLibCheck --outDir "$directory/node"
    if($LASTEXITCODE){throw 'Node reference compilation failed'}
    foreach($fixture in $fixtures) {
        $expected=(& node "$directory/node/$fixture.js") -join "`n"
        if($LASTEXITCODE){throw "Node execution failed: $fixture"}
        $backends=if($CompareLegacy){@('il','csharp')}else{@('csharp')}
        foreach($backend in $backends) {
            $output=Join-Path $directory "$fixture/$backend"
            New-Item -ItemType Directory -Force $output | Out-Null
            dotnet $compiler --backend $backend "tests/$fixture.ts" "$output/App.dll"
            if($LASTEXITCODE){throw "Compilation failed: $fixture $backend"}
            Copy-Item -LiteralPath $runtime -Destination "$output/Tsnet.Runtime.dll" -Force
            '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}' | Set-Content "$output/App.runtimeconfig.json"
            $actual=(& dotnet "$output/App.dll") -join "`n"
            if($LASTEXITCODE -or $actual -cne $expected){throw "Output differs from Node: $fixture $backend`n$actual`nExpected:`n$expected"}
            Write-Host "PASS $fixture $backend vs Node"
        }
    }
    # Unsupported input must not silently fall back or overwrite a prior output.
    $unsupported=@{
        classes='export {}; class Item {value=1;} console.log(new Item().value);'
        captures='export {}; function make(x:number){return ()=>x;} console.log(make(3)());'
        loopCaptures='export {}; const callbacks:(()=>number)[]=[];for(let i=0;i<3;i++)callbacks.push(()=>i);console.log(callbacks[0]());'
        loopBodyCaptures='export {}; const callbacks:(()=>number)[]=[];let i=0;while(i<3){const value=i;callbacks.push(()=>value);i++;}console.log(callbacks[0]());'
        destructuring='export {}; function f([unused]:number[]):number{return 0;} console.log(f([1]));'
        async='export {}; async function f():Promise<number>{return 1;} console.log(f());'
        accessors='export {}; const value={get x(){return 1;}}; console.log(value.x);'
    }
    foreach($entry in $unsupported.GetEnumerator()) {
        $source=Join-Path $directory ($entry.Key+'.ts')
        [IO.File]::WriteAllText($source,$entry.Value)
        $output=Join-Path $directory ($entry.Key+'.dll')
        [IO.File]::WriteAllText($output,'preserve existing output')
        $preference=$ErrorActionPreference
        try {
            $ErrorActionPreference='Continue'
            $diagnostic=(& dotnet $compiler --backend csharp $source $output 2>&1) -join "`n"
            $compileExit=$LASTEXITCODE
        } finally {$ErrorActionPreference=$preference}
        if($compileExit -eq 0 -or [IO.File]::ReadAllText($output) -cne 'preserve existing output' -or $diagnostic -notmatch 'does not yet support') {
            throw "Unsupported input was not rejected safely: $($entry.Key) $diagnostic"
        }
        Write-Host "PASS unsupported $($entry.Key) preserves output"
    }
    $global:LASTEXITCODE=0
} finally {Pop-Location}
