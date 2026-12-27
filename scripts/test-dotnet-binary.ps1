param([Parameter(Mandatory)][string]$Framework)

$ErrorActionPreference = 'Stop'
$source = 'tests/dotnet-binary'
$output = 'artifacts/dotnet-exports/binary'
$compiler = 'compiler/bin/Release/net10.0/tsnetc.dll'
$runtime = 'compiler/bin/Release/net10.0/tsnetc.runtimeconfig.json'
$roslyn = dotnet msbuild tests/dotnet-exports/Consumer.csproj -nologo -getProperty:RoslynTargetsPath
$cs = @("$roslyn/bincore/csc.dll", '-nologo', '-optimize+', "-r:$Framework/System.Runtime.dll", "-r:$Framework/System.Console.dll", "-r:$Framework/System.Linq.dll")
[IO.Directory]::CreateDirectory($output) | Out-Null
Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $output -Force
$key = [System.Security.Cryptography.RSACryptoServiceProvider]::new(2048)
$key.PersistKeyInCsp = $false
try {
    [IO.File]::WriteAllBytes("$output/test.snk", $key.ExportCspBlob($true))
    [IO.File]::WriteAllBytes("$output/public.snk", $key.ExportCspBlob($false))
} finally { $key.Dispose() }

function Build-Values([string[]]$options) {
    dotnet @cs -target:library "-out:$output/Values.dll" "-keyfile:$output/test.snk" "$source/Values.cs" @options
    if ($LASTEXITCODE) { throw 'Could not compile signed C# library' }
}
function Build-Bridge([string]$version, [string]$mode, [string[]]$options) {
    dotnet $compiler @options --assembly-version $version --key-file "$output/test.snk" -r "$output/Values.dll" --emit-mlir "$output/$mode.mlir" "$source/api.ts" "$output/Bridge.dll"
    if ($LASTEXITCODE) { throw 'Could not compile signed TypeScript library' }
    $bridge = [Reflection.AssemblyName]::GetAssemblyName((Resolve-Path "$output/Bridge.dll"))
    $values = [Reflection.AssemblyName]::GetAssemblyName((Resolve-Path "$output/Values.dll"))
    if ($bridge.Version.ToString() -ne $version -or $bridge.GetPublicKeyToken().Length -ne 8 -or
        [BitConverter]::ToString($bridge.GetPublicKeyToken()) -ne [BitConverter]::ToString($values.GetPublicKeyToken())) {
        throw "Incorrect signed identity: $bridge and $values"
    }
    $sn = "${env:ProgramFiles(x86)}/Microsoft SDKs/Windows/v10.0A/bin/NETFX 4.8 Tools/sn.exe"
    if (Test-Path $sn) {
        & $sn -q -vf "$output/Bridge.dll"
        if ($LASTEXITCODE) { throw 'Invalid strong-name signature' }
    }
}
function Assert-BinaryResult([string]$version, [string]$expected) {
    $actual = & dotnet exec --runtimeconfig $runtime "$output/Caller.dll" $version
    if ($LASTEXITCODE -or $actual -cne $expected) { throw "Unexpected answer with $version -- $actual" }
}
function Assert-InvalidAssembly([string[]]$options, [string]$expected) {
    try {
        $ErrorActionPreference = 'Continue'
        $diagnostic = (& dotnet $compiler @options -r "$output/Values.dll" "$source/api.ts" "$output/Bridge.dll" 2>&1) -join "`n"
    } finally {
        $ErrorActionPreference = 'Stop'
    }
    if (!$LASTEXITCODE -or $diagnostic -notmatch $expected) { throw "Unexpected diagnostic for $options -- $diagnostic" }
}

Build-Values
Build-Bridge '1.2.3.4' default
dotnet @cs "-r:$output/Bridge.dll" "-out:$output/Caller.dll" "$source/Caller.cs"
if ($LASTEXITCODE) { throw 'C# cannot consume signed TypeScript assembly' }
Assert-BinaryResult '1.2.3.4' '41'
Build-Bridge '1.2.3.4' typed @('--no-dynamic')
if ((Get-FileHash "$output/default.mlir").Hash -ne (Get-FileHash "$output/typed.mlir").Hash) {
    throw 'Typed and default output differ for signed assemblies'
}
Assert-BinaryResult '1.2.3.4' '41'
Build-Bridge '1.2.3.5' debug @('--debug', '--no-optimize')
Assert-BinaryResult '1.2.3.5' '41'
Assert-InvalidAssembly @('--assembly-version', '1.65535.0') 'assembly-version'
Assert-InvalidAssembly @('--key-file', "$output/public.snk") 'private key'
Assert-InvalidAssembly @('--key-file', "$output/Bridge.dll") 'must differ'
Build-Values @('-define:CHANGED')
Assert-BinaryResult '1.2.3.5' '42'
Build-Values @('-define:CHANGED', '-define:BREAKING')
Assert-BinaryResult '1.2.3.5' 'incompatible'
Assert-InvalidAssembly @('--no-dynamic') 'TS2345'
