param([Parameter(Mandatory)][string]$Framework)

$source = 'tests/dotnet-forwarding'
$output = 'artifacts/dotnet-exports/forwarding'
$ErrorActionPreference = "Stop"
$compiler = 'compiler/bin/Release/net10.0/tsnetc.dll'
$runtime = 'compiler/bin/Release/net10.0/tsnetc.runtimeconfig.json'
$roslyn = dotnet msbuild tests/dotnet-exports/Consumer.csproj -nologo -getProperty:RoslynTargetsPath
$cs = @("$roslyn/bincore/csc.dll", '-nologo', '-optimize+', "-r:$Framework/System.Runtime.dll", "-r:$Framework/System.Console.dll")
[IO.Directory]::CreateDirectory($output) | Out-Null
Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $output -Force
function Build-ForwardingFixture([string]$name, [string]$file, [string[]]$options) {
    dotnet @cs -target:library "-out:$output/$name.dll" "$source/$file.cs" @options
    if ($LASTEXITCODE) { throw "Could not compile $name" }
}
# Compile the old caller before moving the types through two facades.
Build-ForwardingFixture Original Types
[IO.Directory]::CreateDirectory("$output/conflicts") | Out-Null
Build-ForwardingFixture conflicts/Relay Forward "-r:$output/Original.dll"
Build-ForwardingFixture conflicts/Moved Types -options '-define:OTHER_VERSION'
Build-ForwardingFixture Legacy Legacy "-r:$output/Original.dll"
Build-ForwardingFixture Relay Types
Build-ForwardingFixture Original Forward "-r:$output/Relay.dll"
Build-ForwardingFixture Moved Types -options '-define:DESTINATION'
Build-ForwardingFixture Relay Forward "-r:$output/Moved.dll"
$references = @('-r', "$output/Original.dll", '-r', "$output/Relay.dll", '-r', "$output/Moved.dll", '-r', "$output/Legacy.dll")

dotnet $compiler @references --emit-reference-types "$output/all.d.ts"
if ($LASTEXITCODE) { throw 'Could not generate forwarded declarations' }
tsc.cmd --noEmit --strict --target es2022 --module commonjs frontend/dotnet.d.ts "$output/all.d.ts" "$source/bridge.ts"
if ($LASTEXITCODE) { throw 'Forwarded declarations failed strict checking' }
dotnet $compiler -r "$output/Relay.dll" -r "$output/Moved.dll" --emit-reference-types "$output/facade.d.ts" "$output/Original.dll"
if ($LASTEXITCODE) { throw 'Could not generate facade declarations' }
$facade = Get-Content -Raw "$output/facade.d.ts"
if ($facade -notmatch 'class Packet ' -or $facade -notmatch 'class Tag ' -or $facade -notmatch 'function Code\(' -or $facade -match 'Unrelated') {
    throw 'Facade declarations did not select the forwarded types'
}
foreach ($mode in 'default', 'typed', 'debug') {
    $options = @()
    if ($mode -eq 'typed') { $options += '--no-dynamic' }
    if ($mode -eq 'debug') {
        $options += '--debug', '--no-optimize'
        $references = @('-r', "$output/Legacy.dll", '-r', "$output/Moved.dll", '-r', "$output/Relay.dll", '-r', "$output/Original.dll")
    }
    dotnet $compiler @options @references --emit-mlir "$output/$mode.mlir" "$source/bridge.ts" "$output/Bridge.dll"
    if ($LASTEXITCODE) { throw "Forwarding failed to compile in $mode" }
    $result = & dotnet exec --runtimeconfig $runtime "$output/Bridge.dll"
    if ($LASTEXITCODE -or $result -cne '41 42') { throw "Forwarded API calls failed in $mode" }
    dotnet @cs "-r:$output/Bridge.dll" "-r:$output/Moved.dll" "-out:$output/Caller.dll" "$source/Caller.cs"
    if ($LASTEXITCODE) { throw 'C# cannot consume forwarded signatures' }
    $managed = & dotnet exec --runtimeconfig $runtime "$output/Caller.dll"
    if ($LASTEXITCODE -or $managed -cne '41 42') { throw "C# forwarding check failed in $mode" }
}
if ((Get-FileHash "$output/default.mlir").Hash -ne (Get-FileHash "$output/typed.mlir").Hash) {
    throw 'Typed and default output differ for forwarded calls'
}

function Assert-InvalidForwarding([string[]]$assemblies, [string]$message) {
    $options = foreach ($name in $assemblies) { '-r'; "$output/$name.dll" }
    try {
        $ErrorActionPreference = 'Continue'
        $diagnostic = (& dotnet $compiler @options "$source/bridge.ts" "$output/Invalid.dll" 2>&1) -join "`n"
    } finally {
        $ErrorActionPreference = 'Stop'
    }
    if (!$LASTEXITCODE -or $diagnostic -notmatch $message) {
        throw "Unexpected result with $assemblies -- $diagnostic"
    }
}
Assert-InvalidForwarding @('Legacy', 'Original', 'Relay') 'Moving.Api'
Assert-InvalidForwarding @('Legacy', 'Original', 'Relay', 'conflicts/Moved') 'Moving.Api'
Assert-InvalidForwarding @('Legacy', 'Original', 'conflicts/Relay') 'Type forwarding cycle for Moving.Packet'

# The two libraries intentionally publish identical type and method names.
Build-ForwardingFixture Other Types
$aliases = @('-r', "first=$output/Moved.dll", '-r', "second=$output/Other.dll", '-r', "old=$output/Legacy.dll",
    '-r', "$output/Relay.dll", '-r', "$output/Original.dll")
Set-Content "$output/aliases.txt" @('Original.dll', 'Relay.dll', 'old=Legacy.dll', 'second=Other.dll', 'first=Moved.dll')
dotnet $compiler --reference-list "$output/aliases.txt" --emit-reference-types "$output/aliases.d.ts"
if ($LASTEXITCODE) { throw 'Failed to generate aliased declarations' }
tsc.cmd --noEmit --strict --target es2022 --module commonjs frontend/dotnet.d.ts "$output/aliases.d.ts" "$source/aliases.ts"
if ($LASTEXITCODE) { throw 'Invalid alias declarations' }
foreach ($mode in 'default', 'typed', 'debug') {
    $options = @()
    if ($mode -eq 'typed') { $options += '--no-dynamic' }
    if ($mode -eq 'debug') { $options += '--debug', '--no-optimize' }
    dotnet $compiler @options @aliases --emit-mlir "$output/alias-$mode.mlir" "$source/aliases.ts" "$output/Aliases.dll"
    if ($LASTEXITCODE) { throw "Aliases failed to compile in $mode" }
    $actual = & dotnet exec --runtimeconfig $runtime "$output/Aliases.dll"
    if ($LASTEXITCODE -or $actual -cne '42 42 42') { throw "Aliased .NET calls failed in $mode" }
    dotnet @cs "-r:$output/Aliases.dll" "-r:first=$output/Moved.dll" "-r:second=$output/Other.dll" "-out:$output/AliasCaller.dll" "$source/AliasCaller.cs"
    if ($LASTEXITCODE) { throw 'C# alias consumer failed to compile' }
    $actual = & dotnet exec --runtimeconfig $runtime "$output/AliasCaller.dll"
    if ($LASTEXITCODE -or $actual -cne '42 42 42') { throw "Aliased TypeScript calls failed in $mode" }
}
if ((Get-FileHash "$output/alias-default.mlir").Hash -ne (Get-FileHash "$output/alias-typed.mlir").Hash) {
    throw 'Typed and default output differ for aliases'
}
Assert-InvalidForwarding @('Moved', 'Other') 'Ambiguous CLR type Moving.Packet.*--reference'
Assert-InvalidForwarding @('Moved', 'conflicts/Moved') 'Version=0.0.0.0.*Version=2.0.0.0'
Set-Content "$output/Mixed.ts" @'
import { Packet as First } from "dotnet:@first.Moving";
import { Packet as Second } from "dotnet:@second.Moving";
const value: Second = new First(1);
'@
try {
    $ErrorActionPreference = 'Continue'
    $diagnostic = (& dotnet $compiler @aliases "$output/Mixed.ts" "$output/Invalid.dll" 2>&1) -join "`n"
} finally {
    $ErrorActionPreference = 'Stop'
}
if (!$LASTEXITCODE -or $diagnostic -notmatch 'TS(2322|2741)') {
    throw "Incorrect assignment across aliases -- $diagnostic"
}
