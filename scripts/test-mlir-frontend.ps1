param([switch]$SkipBuild)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $native=Join-Path $root 'artifacts/mlir-native/build/Release/tsnet_mlir.dll'
    if(-not $SkipBuild) {
        & "$PSScriptRoot/test-mlir-bridge.ps1"
        dotnet build compiler -c Release --nologo -v quiet -p:UseSharedCompilation=false "-p:TsnetMlirNativeLibrary=$native"
        if($LASTEXITCODE){throw 'Compiler build failed'}
        dotnet build runtime -c Release --nologo -v quiet -p:UseSharedCompilation=false
        if($LASTEXITCODE){throw 'Runtime build failed'}
    }
    Copy-Item -LiteralPath $native -Destination compiler/bin/Release/net10.0/tsnet_mlir.dll -Force
    $destination=Join-Path $root 'artifacts/mlir-native/frontend'
    [IO.Directory]::CreateDirectory($destination) | Out-Null
    foreach($fixture in @('mlir-numeric','mlir-numeric-edge','mlir-strings','mlir-number-operators','mlir-values','mlir-value-operators','mlir-nullable-numbers','mlir-switch','mlir-optional-primitives','mlir-arrays','mlir-string-fallback','mlir-string-proof-fallback','mlir-parameters','mlir-parameter-strings','mlir-parameter-boundaries','mlir-objects','mlir-builtins','mlir-runtime-jobs','mlir-builtin-writes','mlir-builtin-constructor-writes','mlir-generics-assertions','mlir-generic-strings','mlir-assertion-boundaries','mlir-var','mlir-var-strings','mlir-enums','mlir-function-values','mlir-function-strings','mlir-closures','mlir-globals','mlir-arrow-captures','mlir-captured-strings','mlir-closure-boundaries','mlir-namespaces','mlir-receivers','mlir-function-constructors','mlir-direct-arguments')) {
        $directory=Join-Path $destination $fixture
        [IO.Directory]::CreateDirectory($directory) | Out-Null
        tsc.cmd "tests/$fixture.ts" --strict --target ES2022 --module commonjs --outDir "$directory/node"
        if($LASTEXITCODE){throw "Node compilation failed: $fixture"}
        $expected=(& node "$directory/node/$fixture.js") -join "`n"
        if($LASTEXITCODE){throw "Node failed: $fixture"}
        dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --emit-mlir "$directory/input.mlir" "tests/$fixture.ts" "$directory/App.dll"
        if($LASTEXITCODE){throw "MLIR compilation failed: $fixture"}
        $usedFallback=([IO.File]::ReadAllText("$directory/input.mlir")).StartsWith('// General string storage fallback:')
        if($usedFallback -ne ($fixture -in @('mlir-string-fallback','mlir-string-proof-fallback','mlir-parameter-strings','mlir-generic-strings','mlir-assertion-boundaries','mlir-var-strings','mlir-function-strings','mlir-captured-strings'))){throw "Unexpected string storage mode: $fixture"}
        if($fixture -eq 'mlir-string-proof-fallback' -and -not ([IO.File]::ReadAllText("$directory/input.mlir")).Contains('unproven required-string')){throw 'Expected unresolved proof retry was not exercised'}
        Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force
        '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}' | Set-Content "$directory/App.runtimeconfig.json"
        $actual=(& dotnet "$directory/App.dll") -join "`n"
        if($LASTEXITCODE -or $actual -cne $expected){throw "Output mismatch: $fixture`nActual:`n$actual`nNode:`n$expected"}
        $actual | Set-Content "$directory/output.txt" -Encoding UTF8
        if($fixture -eq 'mlir-optional-primitives') {
            dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll --check-defined-loop "$directory/input.mlir" typedLoop
            if($LASTEXITCODE){throw 'Defined scalar loop retained optional wrappers'}
        }
        if($fixture -eq 'mlir-parameter-boundaries') {
            dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll --check-parameters "$directory/App.dll"
            if($LASTEXITCODE){throw 'Parameter boundary checks failed'}
        }
        if($fixture -eq 'mlir-assertion-boundaries') {
            dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll --check-assertions "$directory/App.dll"
            if($LASTEXITCODE){throw 'Assertion boundary checks failed'}
        }
        if($fixture -eq 'mlir-closure-boundaries') {
            dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll --check-capture-boundaries "$directory/App.dll"
            if($LASTEXITCODE){throw 'Capture boundary checks failed'}
        }
        Write-Host "PASS $fixture vs Node"
    }
    $roots=Join-Path $destination 'mlir-closure-roots'
    [IO.Directory]::CreateDirectory($roots) | Out-Null
    dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --emit-mlir "$roots/input.mlir" tests/mlir-closure-roots.ts "$roots/App.dll"
    if($LASTEXITCODE){throw 'Capture root fixture compilation failed'}
    dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll --check-capture-roots "$roots/App.dll"
    if($LASTEXITCODE){throw 'Capture root checks failed'}
    $rejections=[ordered]@{
        object_accessor='const value={get x(){return 1;}}; console.log(value.x);'
        object_method_super='const value={__proto__:{x:1},method(){return super.x;}}; console.log(value.method());'
        function_write='function f(x:number):number{return x;} f=(x:number):number=>x+1; console.log(f(1));'
        captured_const="function make(){const value=1;return()=>{`n// @ts-expect-error Intentional constant assignment.`nvalue=2;};} make()();"
        function_redeclaration=([IO.File]::ReadAllText((Join-Path $root 'tests/mlir-function-redeclaration.ts')))
        value_assignment='function f(x:any):number {let n=1; n=x; return n;} console.log(f("bad"));'
        value_initializer='function f(x:any):number {let n:number=x; return n;} console.log(f("bad"));'
        value_argument='function f(x:number):number{return x;} function g(x:any):number{return f(x);} console.log(g("bad"));'
        value_return='function f(x:any):number{return x;} console.log(f("bad"));'
        value_conditional_return='function f(flag:boolean,x:any):number{return flag?42:x;} console.log(f(true,"bad"));'
        value_arithmetic_return='function f(x:any):number{return x+1;} console.log(f("bad"));'
        ambient='declare function f(x:number):number; console.log(f(1));'
        ambient_value='declare function f():unknown; console.log(f());'
        async='async function f():Promise<number>{return 1;} f();'
        self_default='function f(value:any=value):any{return value;} console.log(f());'
        later_default='function f(a=b,b=1):number{return a+b;} console.log(f());'
    }
    foreach($case in $rejections.GetEnumerator()) {
        $source=Join-Path $destination "$($case.Key).ts"
        $output=Join-Path $destination "$($case.Key).dll"
        [IO.File]::WriteAllText($source,'export {};'+$case.Value)
        [byte[]]$sentinel=1,2,3,4
        [IO.File]::WriteAllBytes($output,$sentinel)
        $previous=$ErrorActionPreference
        try {
            $ErrorActionPreference='Continue'
            $diagnostic=(& dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir $source $output 2>&1) -join "`n"
            $code=$LASTEXITCODE
        } finally { $ErrorActionPreference=$previous }
        if($code -eq 0){throw "Unsupported program accepted: $($case.Key)"}
        if([Convert]::ToBase64String([IO.File]::ReadAllBytes($output)) -ne [Convert]::ToBase64String($sentinel)){throw 'Failed compilation replaced existing assembly'}
        $diagnostic | Set-Content (Join-Path $destination "$($case.Key)-diagnostic.txt")
        Write-Host "PASS rejected $($case.Key), preserved output"
    }
    # Expected compiler failures above must not leak a failure exit code to a
    # caller that chains this script with other checks.
    $global:LASTEXITCODE=0
} finally { Pop-Location }
