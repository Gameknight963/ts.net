param([switch]$SkipBuild,[switch]$CompareLegacy,[string[]]$Fixtures)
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
    $inspectionInputs=[Collections.Generic.List[string]]::new()
    if(-not $Fixtures){$fixtures=@('csharp-backend','csharp-backend-call-order','csharp-backend-switch','csharp-backend-objects','csharp-backend-iteration','csharp-backend-closures','csharp-backend-receivers','csharp-backend-parameter-environments','csharp-backend-class-order','csharp-backend-rest','csharp-backend-private','csharp-backend-accessors','classes','inheritance','accessors','optional-chaining','private-members','destructured-parameters','auto-accessors','functions','object-rest','csharp-backend-destructuring','csharp-backend-patterns','array-spread','csharp-backend-control','await-statements','csharp-backend-operators','logical-assignment','lvalue-assertions','delete','delete-super','number-predicates','dynamic-arithmetic','bitwise','exponentiation','csharp-backend-conversions','structural-runtime-objects','empty-structural-types','structural-fields','private-loop-targets','super-loop-targets','csharp-backend-namespaces','generic-types','classes-modules','inheritance-modules','private-members-modules','default-modules','enums','enums-namespaces','enums-modules','enums-nested-namespaces','enum-initialization','csharp-backend-proxy-types','csharp-backend-native-fields','csharp-backend-field-access','csharp-backend-constructor-calls','csharp-backend-literal-fields','csharp-backend-array-push','csharp-backend-method-dispatch','bigint-literals','bigint-operators','bigint-integration','collection-interfaces','decorators','using-declarations','using-for','using-for-of')}
    foreach($fixture in $fixtures) {
        tsc.cmd "tests/$fixture.ts" --strict --target ES2022 --module commonjs --lib ESNext,DOM --skipDefaultLibCheck --outDir "$directory/node"
        if($LASTEXITCODE){throw "Node reference compilation failed: $fixture"}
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
            if($fixture -eq 'csharp-backend-proxy-types' -and $backend -eq 'csharp'){$inspectionInputs.Add("$output/App.dll")}
            if($fixture -eq 'csharp-backend-native-fields' -and $backend -eq 'csharp'){$inspectionInputs.Add('--native');$inspectionInputs.Add("$output/App.dll")}
            if($fixture -eq 'csharp-backend-method-dispatch' -and $backend -eq 'csharp'){$inspectionInputs.Add('--methods');$inspectionInputs.Add("$output/App.dll")}
            if($fixture -eq 'csharp-backend-literal-fields' -and $backend -eq 'csharp'){$inspectionInputs.Add('--literals');$inspectionInputs.Add("$output/App.dll")}
            if($fixture -eq 'csharp-backend-array-push' -and $backend -eq 'csharp'){$inspectionInputs.Add('--push');$inspectionInputs.Add("$output/App.dll")}
        }
    }
    # Invalid input must preserve the frontend diagnostic and prior output.
    $invalid=@{
        functionAssignment='export {}; function f():number{return 1;} f=()=>2; console.log(f());'
    }
    foreach($entry in $invalid.GetEnumerator()) {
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
        if($compileExit -eq 0 -or [IO.File]::ReadAllText($output) -cne 'preserve existing output' -or $diagnostic -notmatch 'error TS2630') {
            throw "Invalid input was not rejected safely: $($entry.Key) $diagnostic"
        }
        Write-Host "PASS invalid $($entry.Key) preserves output"
    }
    # These deliberate type violations use the stricter checked-runtime policy.
    # Their expected errors differ from Node's erased assertions.
    $fixture='csharp-backend-invalid-conversions'
    $output=Join-Path $directory $fixture
    New-Item -ItemType Directory -Force $output | Out-Null
    dotnet $compiler --backend csharp "tests/$fixture.ts" "$output/App.dll"
    if($LASTEXITCODE){throw 'Checked conversion fixture compilation failed'}
    $actual=(& dotnet "$output/App.dll") -join "`n"
    $expected=@('shape true','array true','number true','nested true','argument true','return true','literal true','rest missing true','origin incompatible true','origin value true','constructor argument true','constructor check order AF','method argument true','method check order AE','class number true','class boolean true','class string true','constructor mutation true','field before check true') -join "`n"
    if($LASTEXITCODE -or $actual -cne $expected){throw "Checked conversions did not reject invalid values: $actual"}
    Write-Host 'PASS checked conversion errors'
    dotnet build tests/runtime-stored-objects/Tests.csproj -c Release --nologo -v quiet -p:BuildProjectReferences=false -p:UseSharedCompilation=false
    if($LASTEXITCODE){throw 'Stored object inspector build failed'}
    [string[]]$inspectionInputs=$inspectionInputs.ToArray()
    dotnet tests/runtime-stored-objects/bin/Release/net10.0/Tests.dll @inspectionInputs
    if($LASTEXITCODE){throw 'Stored object contract checks failed'}
    $global:LASTEXITCODE=0
} finally {Pop-Location}
