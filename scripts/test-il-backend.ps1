param([switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    if (-not $SkipBuild) {
        dotnet build compiler -c Release --nologo -v quiet -p:UseSharedCompilation=false
        if ($LASTEXITCODE) { throw 'Compiler build failed' }
        dotnet build runtime -c Release --nologo -v quiet -p:UseSharedCompilation=false
        if ($LASTEXITCODE) { throw 'Runtime build failed' }
    }
    $destination = Join-Path $root 'artifacts/il-backend-tests'
    [IO.Directory]::CreateDirectory($destination) | Out-Null
    $fixtures = @('hybrid-switches','hybrid-classes','csharp-backend-call-order',
        'csharp-backend-switch','csharp-backend-control','csharp-backend-closures',
        'csharp-backend-parameter-environments','csharp-backend-constructor-calls',
        'csharp-backend-array-push','csharp-backend-field-access')
    $failures = [Collections.Generic.List[string]]::new()
    foreach ($fixture in $fixtures) {
      try {
        $directory = Join-Path $destination $fixture
        [IO.Directory]::CreateDirectory($directory) | Out-Null
        tsc.cmd "tests/$fixture.ts" --strict --target ES2022 --module commonjs --lib ESNext,DOM --outDir "$directory/node"
        if ($LASTEXITCODE) { throw "Reference compilation failed: $fixture" }
        $expected = (& node "$directory/node/$fixture.js") -join "`n"
        if ($LASTEXITCODE) { throw "Node failed: $fixture" }
        dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend il "tests/$fixture.ts" "$directory/App.dll"
        if ($LASTEXITCODE) { throw "Compilation failed: $fixture" }
        Copy-Item -LiteralPath runtime/bin/Release/net10.0/Tsnet.Runtime.dll -Destination "$directory/Tsnet.Runtime.dll" -Force
        '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}' | Set-Content "$directory/App.runtimeconfig.json"
        $actual = (& dotnet "$directory/App.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw "Output differs: $fixture`n$actual`nExpected:`n$expected" }
        Write-Host "PASS $fixture vs Node"
      } catch {
        $failures.Add($fixture)
        Write-Host "FAIL $fixture : $_"
      }
    }
    if ($failures.Count) { throw ('Differential failures: ' + ($failures -join ', ')) }
} finally { Pop-Location }
