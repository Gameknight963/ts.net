param([switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
$fixture = $null
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    if (!$SkipBuild) {
        foreach ($project in 'compiler', 'runtime') {
            dotnet build $project -c Release -v:q
            if ($LASTEXITCODE) { throw "Failed to build $project" }
        }
    }

    # Keep intentionally broken source out of the example and exercise paths with spaces.
    $directory = 'artifacts/esproj test'
    [IO.Directory]::CreateDirectory((Join-Path $PWD $directory)) | Out-Null
    Copy-Item examples/jsx/Article.esproj, examples/jsx/tsconfig.json, examples/jsx/article.tsx $directory -Force
    $project = "$directory/Article.esproj"
    $output = "$directory/bin/Release/net10.0"
    dotnet build $project -c Release -v:q
    if ($LASTEXITCODE) { throw 'JSX project failed to build' }
    $html = & dotnet run --project $project -c Release --no-build
    if ($LASTEXITCODE -or $html -cne '<article><h1>Fish &amp; Chips</h1><p>Ready in 10 minutes</p></article>') {
        throw "Unexpected JSX output: $html"
    }
    $debugHtml = & dotnet run --project $project -c Debug --no-restore
    if ($LASTEXITCODE -or $debugHtml -cne $html) { throw "Unexpected Debug output: $debugHtml" }

    $key = [System.Security.Cryptography.RSACryptoServiceProvider]::new(2048)
    $key.PersistKeyInCsp = $false
    try { [IO.File]::WriteAllBytes("$directory/test key.snk", $key.ExportCspBlob($true)) }
    finally { $key.Dispose() }
    dotnet build $project -c Release --no-restore -v:q -p:AssemblyVersion=3.4.5.6 -p:SignAssembly=true "-p:AssemblyOriginatorKeyFile=test key.snk"
    if ($LASTEXITCODE) { throw 'Signed .esproj build failed' }
    $identity = [Reflection.AssemblyName]::GetAssemblyName((Resolve-Path "$output/Article.dll"))
    if ($identity.Version.ToString() -ne '3.4.5.6' -or $identity.GetPublicKeyToken().Length -ne 8) {
        throw "Incorrect signed assembly identity: $identity"
    }

    Set-Content "$directory/article.tsx" 'const n: number = "bad";'
    $diagnostics = (& dotnet build $project -c Release --no-restore -v:q) -join "`n"
    if (!$LASTEXITCODE -or $diagnostics -notmatch '(?m)^article\.tsx\(1,7\): error TS2322:') {
        throw "Missing MSBuild source diagnostic: $diagnostics"
    }

    Set-Content "$directory/article.tsx" 'const n: number = 42; console.log(n);'
    dotnet build $project -c Release --no-restore -p:TsnetNoDynamic=true -v:q
    if ($LASTEXITCODE) { throw 'Typed build failed' }
    $answer = & dotnet "$output/Article.dll"
    if ($LASTEXITCODE -or $answer -cne '42') { throw "Stale project output: $answer" }

    # Only the top-level library is referenced. Both assemblies must reach the
    # compiler and the output directory, including paths containing spaces.
    $library = "$directory/Managed Library"
    $dependency = "$directory/Dependency"
    New-Item -ItemType Directory -Force $library, $dependency | Out-Null
    $sdk = '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>'
    Set-Content "$dependency/Values.csproj" "$sdk</Project>"
    Set-Content "$dependency/Values.cs" 'namespace Values; public static class Data { public sealed class Result { public int Value => 42; } }'
    Set-Content "$library/Api.csproj" ($sdk + '<ItemGroup><ProjectReference Include="../Dependency/Values.csproj" /></ItemGroup></Project>')
    Set-Content "$library/Api.cs" 'namespace Example; public static class Api { public static Values.Data.Result Get() => new(); }'
    $template = (Get-Content $project -Raw).Replace('</PropertyGroup>', '<TsnetReferenceTypes>obj/Release/interop types.d.ts</TsnetReferenceTypes></PropertyGroup>')
    $config = Get-Content "$directory/tsconfig.json" -Raw
    Set-Content "$directory/tsconfig.json" ($config.Replace('"article.tsx"', '"article.tsx", "obj/Release/interop types.d.ts", "../../frontend/dotnet.d.ts"'))
    foreach ($reference in '<ProjectReference Include="Managed Library/Api.csproj" />',
        '<Reference Include="Api" Aliases="service"><HintPath>Managed Library/bin/Release/net10.0/Api.dll</HintPath></Reference>',
        '<Reference Include="Api"><HintPath>Managed Library/bin/Release/net10.0/Api.dll</HintPath></Reference>') {
        $module = if ($reference.Contains('Aliases=')) { 'dotnet:@service.Example' } else { 'dotnet:Example' }
        Set-Content "$directory/article.tsx" "import { Api } from `"$module`"; console.log(Api.Get().Value);"
        Set-Content $project ($template.Replace('</Project>', "<ItemGroup>$reference</ItemGroup></Project>"))
        dotnet build $project -c Release -p:TsnetNoDynamic=true -p:UseSharedCompilation=false -v:q
        if ($LASTEXITCODE) { throw "Failed to build with $reference" }
        tsc.cmd -p $directory --noEmit
        if ($LASTEXITCODE) { throw "TypeScript could not use the generated declarations for $reference" }
        $answer = & dotnet "$output/Article.dll"
        if ($LASTEXITCODE -or $answer -cne '42') { throw "Unexpected result with $reference" }
        dotnet clean $project -c Release -v:q -p:BuildProjectReferences=false
        if ($LASTEXITCODE) { throw 'Clean failed' }
        if (Test-Path "$directory/obj/Release/interop types.d.ts") { throw 'Clean left generated declarations behind' }
        foreach ($file in 'Article.dll', 'Article.runtimeconfig.json', 'Tsnet.Runtime.dll', 'Api.dll', 'Values.dll') {
            if (Test-Path "$output/$file") { throw "Clean left $file behind" }
        }
    }

    # A managed consumer needs the assembly path even for GetTargetPath without
    # a build. The .NET SDK otherwise treats esproj references as build-only.
    $app = "$directory/Managed App"
    New-Item -ItemType Directory -Force $app | Out-Null
    Set-Content "$app/App.csproj" ($sdk + '<PropertyGroup><OutputType>Exe</OutputType></PropertyGroup>
        <ItemGroup><ProjectReference Include="../Article.esproj" ReferenceOutputAssembly="true" /></ItemGroup></Project>')
    Set-Content "$app/Program.cs" 'System.Console.WriteLine(Bridge.Operations.add(8));'
    Set-Content "$directory/article.tsx" @'
import { Api } from "dotnet:Example";
import type { int } from "dotnet";
/** @dotnet Bridge.Operations */
export function add(value: int): int { return Api.Get().Value + value; }
'@
    Set-Content $project ($template.Replace('</Project>', '<ItemGroup><ProjectReference Include="Managed Library/Api.csproj" /></ItemGroup></Project>'))
    dotnet build "$app/App.csproj" -c Release -p:TsnetNoDynamic=true -p:UseSharedCompilation=false -v:q
    if ($LASTEXITCODE) { throw 'C# project could not reference the TypeScript project' }
    $result = & dotnet "$app/bin/Release/net10.0/App.dll"
    if ($LASTEXITCODE -or $result -cne '50') { throw "Unexpected cross-project result: $result" }
    dotnet build "$app/App.csproj" -c Release --no-dependencies --no-restore -v:q
    if ($LASTEXITCODE) { throw 'C# project could not resolve the existing TypeScript assembly' }

    # Replace one library at a time without rebuilding its caller.
    $client = "$app/bin/Release/net10.0"
    $clientHash = (Get-FileHash "$client/App.dll").Hash
    $bridgeHash = (Get-FileHash "$client/Article.dll").Hash
    Set-Content "$library/Api.cs" 'namespace Example; public static class Api {
        public static int Added() => 1;
        public static Values.Data.Result Get() => new();
    }'
    Set-Content "$dependency/Values.cs" 'namespace Values; public static class Data { public sealed class Result { public int Value => 52; } }'
    dotnet build "$library/Api.csproj" -c Release --no-restore -p:UseSharedCompilation=false -v:q
    if ($LASTEXITCODE) { throw 'Failed to rebuild managed libraries' }
    Copy-Item "$library/bin/Release/net10.0/Api.dll", "$library/bin/Release/net10.0/Values.dll" $client -Force
    $result = & dotnet "$client/App.dll"
    if ($LASTEXITCODE -or $result -cne '60' -or (Get-FileHash "$client/Article.dll").Hash -ne $bridgeHash) {
        throw "TypeScript caller failed after replacing managed libraries: $result"
    }
    $source = Get-Content "$directory/article.tsx" -Raw
    Set-Content "$directory/article.tsx" ($source.Replace('+ value;', '+ value + Api.Added();'))
    dotnet build $project -c Release --no-restore -p:TsnetNoDynamic=true -v:q
    if ($LASTEXITCODE) { throw 'Failed to rebuild TypeScript library' }
    Copy-Item "$output/Article.dll" $client -Force
    $result = & dotnet "$client/App.dll"
    if ($LASTEXITCODE -or $result -cne '61' -or (Get-FileHash "$client/App.dll").Hash -ne $clientHash) {
        throw "C# caller failed after replacing TypeScript library: $result"
    }
    Set-Content "$directory/article.tsx" 'const unfinished: number = ;'
    Set-Content "$library/Api.cs" 'namespace Example; public static class Api {
        public static int NewMethod() => 1;
        public static Values.Data.Result Get() => new();
    }'
    dotnet msbuild $project -t:TsnetGenerateReferenceTypes -p:Configuration=Release -p:UseSharedCompilation=false -v:q
    if ($LASTEXITCODE -or !(Select-String -Path "$directory/obj/Release/interop types.d.ts" -SimpleMatch 'NewMethod(')) {
        throw 'Could not refresh .NET declarations independently of TypeScript compilation'
    }
    $editorTypes = "$directory/obj/Release/interop types.d.ts"
    $assemblyHash = (Get-FileHash "$output/Article.dll").Hash
    $design = @('-t:ResolveReferences', '-p:DesignTimeBuild=true', '-p:BuildProjectReferences=false', '-p:Configuration=Release', '-v:q')
    Set-Content "$library/Api.cs" 'this is deliberately unfinished C#'
    Set-Content $editorTypes "// Generated by tsnetc --emit-reference-types"
    dotnet msbuild $project @design
    if ($LASTEXITCODE -or !(Select-String -Path $editorTypes -SimpleMatch 'NewMethod(') -or
        (Get-FileHash "$output/Article.dll").Hash -ne $assemblyHash) {
        throw 'Design-time reference resolution should refresh declarations using existing assemblies'
    }
    $typesHash = (Get-FileHash $editorTypes).Hash
    Set-Content $project ($template.Replace('</Project>', '<ItemGroup><Reference Include="Missing"><HintPath>missing.dll</HintPath></Reference></ItemGroup></Project>'))
    dotnet msbuild $project @design
    if ($LASTEXITCODE -or (Get-FileHash $editorTypes).Hash -ne $typesHash) {
        throw 'Design-time build discarded declarations while a dependency was unavailable'
    }
    Set-Content $project $template
    dotnet msbuild $project @design
    if ($LASTEXITCODE -or (Select-String -Path $editorTypes -SimpleMatch 'NewMethod(')) {
        throw 'Design-time build retained a removed reference'
    }

    # Restore from a local feed. Only Api is referenced directly. Its ref DLL
    # can be used for compilation but cannot execute in place of its lib DLL.
    # A reused NuGet cache would hide changes to a package with the same version.
    $fixture = New-Item -ItemType Directory -Path "$directory/nuget-$([Guid]::NewGuid().ToString('N'))"
    $feed = Join-Path $fixture.FullName 'feed'
    $packages = Join-Path $fixture.FullName 'packages'
    $version = '1.0.0-test'
    foreach ($name in 'Values', 'Api') {
        $folder = if ($name -eq 'Api') { $library } else { $dependency }
        $file = "$folder/$name.csproj"
        Set-Content $file ((Get-Content $file -Raw).Replace('</Project>',
            '<ItemGroup><None Include="obj/Release/net10.0/ref/$(AssemblyName).dll" Pack="true" PackagePath="ref/net10.0/" /></ItemGroup></Project>'))
        dotnet pack $file --no-build -c Release -o $feed "-p:Version=$version" -v:q
        if ($LASTEXITCODE) { throw "Failed to pack $name" }
    }
    Set-Content $project ($template.Replace('</Project>', "<ItemGroup><PackageReference Include=""Api"" Version=""$version"" /></ItemGroup></Project>"))
    Set-Content "$directory/article.tsx" 'import { Api } from "dotnet:Example"; console.log(Api.Get().Value);'
    dotnet restore $project --source $feed --packages $packages -v:q
    if ($LASTEXITCODE) { throw 'Failed to restore .esproj packages' }
    $resolved = dotnet msbuild $project -t:TsnetResolveReferences -p:Configuration=Release -getItem:_TsnetReference | ConvertFrom-Json
    if ($LASTEXITCODE -or ($resolved.Items._TsnetReference.FullPath -match '[/\\]ref[/\\]net10\.0[/\\]').Count -ne 2) {
        throw 'Expected compile-time references for both NuGet packages'
    }
    dotnet build $project --no-restore -c Release -p:TsnetNoDynamic=true -v:q
    if ($LASTEXITCODE) { throw 'Failed to compile with NuGet references' }
    $answer = & dotnet "$output/Article.dll"
    if ($LASTEXITCODE -or $answer -cne '52') { throw "Unexpected NuGet result: $answer" }
    foreach ($name in 'Api', 'Values') {
        $runtime = "$packages/$($name.ToLowerInvariant())/$version/lib/net10.0/$name.dll"
        if ((Get-FileHash "$output/$name.dll").Hash -ne (Get-FileHash $runtime).Hash) {
            throw "Expected the runtime assembly for $name"
        }
    }

    # The consumer only sees the package, including its transitive dependencies.
    Set-Content $project ((Get-Content $project -Raw).Replace('</Project>',
        '<ItemGroup><FrameworkReference Include="Microsoft.AspNetCore.App" /></ItemGroup></Project>'))
    dotnet restore $project --source $feed --packages $packages -v:q
    if ($LASTEXITCODE) { throw 'Failed to restore ASP.NET Core framework reference' }

    Set-Content "$directory/article.tsx" @'
import { attribute, target, type Ptr, type byte } from "dotnet";
import { STAThreadAttribute as STA } from "dotnet:System";
import { Thread, ApartmentState } from "dotnet:System.Threading";
import { Utf8StringMarshaller } from "dotnet:System.Runtime.InteropServices.Marshalling";

attribute(target.entryPoint, STA());
console.log(Thread.CurrentThread.GetApartmentState() === ApartmentState.STA);
const data: Ptr<byte> = Utf8StringMarshaller.ConvertToUnmanaged("abc");
data[1] = 66;
console.log(data[0], data[1], data[2], data[3], Utf8StringMarshaller.ConvertToManaged(data));
Utf8StringMarshaller.Free(data);
'@
    $diagnostics = (& dotnet build $project --no-restore -c Release -v:minimal) -join "`n"
    if (!$LASTEXITCODE -or $diagnostics -notmatch '--allow-unsafe') {
        throw "Pointer use should require an explicit opt-in: $diagnostics"
    }
    dotnet build $project --no-restore -c Release -p:TsnetNoDynamic=true -p:TsnetAllowUnsafe=true -v:q
    if ($LASTEXITCODE) { throw 'Failed to compile with TsnetAllowUnsafe' }
    $bytes = & dotnet "$output/Article.dll"
    if ($env:OS -eq 'Windows_NT' -and $bytes[0] -cne 'true') { throw "Generated entry point did not start in STA: $bytes" }
    if ($LASTEXITCODE -or $bytes.Count -ne 2 -or $bytes[1] -cne '97 66 99 0 aBc') { throw "Unexpected UTF-8 buffer: $bytes" }

    Set-Content "$directory/article.tsx" ($source + @'

import { Result } from "dotnet:Values.Data";
import { HttpMethods } from "dotnet:Microsoft.AspNetCore.Http";
import { String as Text } from "dotnet:System";
/** @dotnet Bridge.Operations */
export function read(result: Result): int { return result.Value; }
/** @dotnet Bridge.Operations */
export function isGet(suffix: string): boolean { return HttpMethods.IsGet(Text.Concat("G", suffix)); }
'@)
    dotnet pack $project --no-restore -c Release -o $feed "-p:PackageVersion=$version" -p:TsnetNoDynamic=true -v:q
    if ($LASTEXITCODE) { throw 'Failed to pack TypeScript library' }
    $consumer = "$directory/Package Consumer"
    New-Item -ItemType Directory -Force $consumer | Out-Null
    Set-Content "$consumer/Consumer.csproj" ($sdk + "<PropertyGroup><OutputType>Exe</OutputType></PropertyGroup>
        <ItemGroup><PackageReference Include=""Article"" Version=""$version"" /></ItemGroup></Project>")
    Set-Content "$consumer/Program.cs" @'
System.Func<int, int> add = Bridge.Operations.add;
System.Func<Values.Data.Result, int> read = Bridge.Operations.read;
if (!Bridge.Operations.isGet("ET") || Bridge.Operations.isGet("ONE")) throw new System.Exception("Framework call failed");
if (typeof(Bridge.Operations).Assembly.GetType("Program", true).IsPublic) throw new System.Exception("Public entry helper");
System.Console.WriteLine(add(read(Example.Api.Get())));
'@
    dotnet restore "$consumer/Consumer.csproj" --source $feed --packages $packages -v:q
    if ($LASTEXITCODE) { throw 'Failed to restore TypeScript library package' }
    $answer = & dotnet run --no-restore --project "$consumer/Consumer.csproj" -c Release
    if ($LASTEXITCODE -or $answer -cne '104') { throw "Unexpected packaged library result: $answer" }
    $installed = "$packages/article/$version"
    $declarations = "$installed/types/Article.d.ts"
    if (!(Test-Path $declarations) -or (Select-String -Path $declarations -Pattern '__tsnet_|declare module "dotnet:(Example|Values)')) {
        throw 'Expected declarations for just the packaged library'
    }
    Set-Content "$consumer/use.ts" @'
import type { int } from "dotnet";
import { Operations } from "dotnet:Bridge";
import { Api } from "dotnet:Example";
import { HttpMethods } from "dotnet:Microsoft.AspNetCore.Http";
const answer: int = Operations.add(Operations.read(Api.Get()));
console.log(answer);
console.log(Operations.isGet("ET"), HttpMethods.IsPost("POST"));
'@
    Set-Content "$consumer/invalid.ts" @'
import { Operations } from "dotnet:Bridge";
// @ts-expect-error The class from the dependency is required.
Operations.read("invalid");
'@
    tsc.cmd --strict --target es2022 --module commonjs --noEmit frontend/dotnet.d.ts $editorTypes $declarations "$consumer/use.ts" "$consumer/invalid.ts"
    if ($LASTEXITCODE) { throw 'TypeScript could not use the published library declarations' }
    $tsClient = "$directory/TypeScript Consumer"
    New-Item -ItemType Directory -Force $tsClient | Out-Null
    Copy-Item "$consumer/use.ts" $tsClient -Force
    Set-Content "$tsClient/tsconfig.json" '{"compilerOptions":{"strict":true,"target":"ES2022"},"files":["use.ts"]}'
    Set-Content "$tsClient/Client.esproj" ((Get-Content examples/jsx/Article.esproj -Raw).
        Replace('../../build/', '../../../build/').Replace('article.tsx', 'use.ts').
        Replace('</Project>', "<ItemGroup><PackageReference Include=""Article"" Version=""$version"" /></ItemGroup></Project>"))
    dotnet restore "$tsClient/Client.esproj" --source $feed --packages $packages -v:q
    if ($LASTEXITCODE) { throw 'Failed to restore TypeScript consumer' }
    dotnet build "$tsClient/Client.esproj" --no-restore -c Release -p:TsnetNoDynamic=true -v:q
    if ($LASTEXITCODE) { throw 'Failed to compile TypeScript consumer' }
    $answer = & dotnet "$tsClient/bin/Release/net10.0/Client.dll"
    if ($LASTEXITCODE -or ($answer -join '|') -cne '104|true true') { throw "Unexpected TypeScript library result: $answer" }
    foreach ($configFile in "$output/Article.runtimeconfig.json", "$tsClient/bin/Release/net10.0/Client.runtimeconfig.json") {
        $folder = Split-Path -Parent $configFile
        if (Get-ChildItem $folder -Filter 'Microsoft.AspNetCore*.dll') { throw 'Copied shared framework assemblies' }
        $config = Get-Content $configFile -Raw | ConvertFrom-Json
        if ($config.runtimeOptions.frameworks.name -notcontains 'Microsoft.AspNetCore.App') {
            throw 'Missing ASP.NET Core runtime framework'
        }
    }
    Set-Content $project ($template.Replace('</Project>', '<ItemGroup><FrameworkReference Include="No.Such.Framework" /></ItemGroup></Project>'))
    $diagnostic = (& dotnet build $project --no-restore -c Release -v:q) -join " "
    if (!$LASTEXITCODE -or $diagnostic -notmatch 'NETSDK1073.*No.Such.Framework') {
        throw "Unknown framework was not diagnosed: $diagnostic"
    }
    foreach ($name in 'Article', 'Tsnet.Runtime') {
        if ((Get-FileHash "$installed/lib/net10.0/$name.dll").Hash -ne (Get-FileHash "$output/$name.dll").Hash) {
            throw "Wrong $name assembly in package"
        }
    }
    if ((Get-ChildItem "$installed/lib" -Recurse -File).Count -ne 2 -or
        (Get-ChildItem $installed -Recurse -File -Filter '*.tsx')) {
        throw 'TypeScript package bundled source files or dependency assemblies'
    }
} finally {
    if ($fixture) {
        $root = (Resolve-Path -LiteralPath $directory).Path
        if ($fixture.Parent.FullName -eq $root -and $fixture.Name -match '^nuget-[0-9a-f]{32}$') {
            Remove-Item -LiteralPath $fixture.FullName -Force -Recurse
        }
    }
    Pop-Location
}
