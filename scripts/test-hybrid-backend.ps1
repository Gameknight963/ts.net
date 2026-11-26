param([switch]$SkipBuild)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    if(-not $SkipBuild){dotnet build compiler -c Release --nologo -v quiet -p:UseSharedCompilation=false;if($LASTEXITCODE){throw 'Build failed'}}
    $base=Join-Path $root 'artifacts/hybrid-tests'
    foreach($fixture in @('hybrid-switches','hybrid-classes')) {
        New-Item -ItemType Directory -Force "$base/node" | Out-Null
        & tsc.cmd "tests/$fixture.ts" --strict --target ES2022 --module commonjs --lib ESNext,DOM --outDir "$base/node"
        if($LASTEXITCODE){throw 'Reference compilation failed'}
        $expected=(& node "$base/node/$fixture.js") -join "`n"
        if($LASTEXITCODE){throw 'Reference failed'}
        $backends=if($fixture -eq 'hybrid-switches'){@('il','csharp','hybrid')}else{@('il','hybrid')}
        foreach($backend in $backends) {
            $directory="$base/$fixture/$backend";New-Item -ItemType Directory -Force $directory|Out-Null
            & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend $backend "tests/$fixture.ts" "$directory/App.dll"
            if($LASTEXITCODE){throw "Compilation failed: $fixture $backend"}
            Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll "$directory/Tsnet.Runtime.dll" -Force
            '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}'|Set-Content "$directory/App.runtimeconfig.json"
            $actual=(& dotnet "$directory/App.dll") -join "`n"
            if($LASTEXITCODE -or $actual -cne $expected){throw "Output differs: $fixture $backend`n$actual`nExpected:`n$expected"}
            Write-Host "PASS $fixture $backend vs Node"
        }
    }
    $directory="$base/lifecycle-$([Guid]::NewGuid().ToString('N'))";New-Item -ItemType Directory -Force $directory|Out-Null
    $source="$directory/input.ts";$output="$directory/App.dll"
    foreach($result in @(1,2)) {
        $extra=if($result -eq 2){"case 'extra':return 9;"}else{''}
        "export {}; function choose(value:string):number {switch(value){$extra case 'key':return $result;default:return 0;}} console.log(choose('key'));"|Set-Content $source
        & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend hybrid $source $output
        if($LASTEXITCODE){throw 'Lifecycle compilation failed'}
    }
    if(@(Get-ChildItem "$directory/Tsnet.Switches.*.dll").Count -ne 2){throw 'Helper identity did not change with content'}
    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll "$directory/Tsnet.Runtime.dll" -Force
    '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}'|Set-Content "$directory/App.runtimeconfig.json"
    if((& dotnet $output) -ne '2' -or $LASTEXITCODE){throw 'Replacement app did not use the new helper'}
    $hash=(Get-FileHash $output).Hash
    $helper=(Get-ChildItem "$directory/Tsnet.Switches.*.dll"|Sort-Object LastWriteTimeUtc -Descending|Select-Object -First 1).FullName
    $savedHelper=$helper+'.saved';[IO.File]::Move($helper,$savedHelper);[IO.Directory]::CreateDirectory($helper)|Out-Null
    $preference=$ErrorActionPreference
    try {
        $ErrorActionPreference='Continue'
        $diagnostic=(& dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend hybrid $source $output 2>&1) -join "`n"
        $failed=$LASTEXITCODE
        'export {}; console.log(7);'|Set-Content "$directory/no-helper.ts"
        & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend hybrid "$directory/no-helper.ts" "$directory/NoHelper.dll"
        $withoutHelper=$LASTEXITCODE
    }finally{$ErrorActionPreference=$preference;[IO.Directory]::Delete($helper);[IO.File]::Move($savedHelper,$helper)}
    if($failed -eq 0 -or (Get-FileHash $output).Hash -ne $hash){throw 'Failed helper compilation changed the main output'}
    if($withoutHelper -ne 0){throw 'A program without switches unnecessarily requires the helper'}
    if((& dotnet $output) -ne '2' -or $LASTEXITCODE){throw 'Previous output no longer runs after failed compilation'}
    Write-Host 'PASS helper replacement, failed publication preserves output, compilation without a helper'
    $global:LASTEXITCODE=0
}finally{Pop-Location}
