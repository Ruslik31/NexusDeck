[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = Join-Path ([IO.Path]::GetTempPath()) ('NexusDeck-FeedQA-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($root)
try {
    $project = Join-Path $root 'FeedQa.csproj'
    $source = [Security.SecurityElement]::Escape((Join-Path $PSScriptRoot '../../src/Updates/AppUpdateFeed.cs'))
    $test = [Security.SecurityElement]::Escape((Join-Path $PSScriptRoot '../Native/AppUpdateFeedQa.cs'))
    @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0-windows</TargetFramework>
    <OutputType>Exe</OutputType>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="$source" Link="AppUpdateFeed.cs" />
    <Compile Include="$test" Link="AppUpdateFeedQa.cs" />
  </ItemGroup>
</Project>
"@ | Set-Content -LiteralPath $project -Encoding utf8NoBOM
    'await AppUpdateFeedQa.RunAsync();' | Set-Content -LiteralPath (Join-Path $root 'Program.cs') -Encoding utf8NoBOM
    dotnet run --project $project --configuration Release
    if ($LASTEXITCODE -ne 0) { throw "Update feed QA failed ($LASTEXITCODE)." }
}
finally {
    $temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    $resolved = (Resolve-Path -LiteralPath $root -ErrorAction SilentlyContinue).ProviderPath
    if ($resolved -and $resolved.StartsWith($temp, [StringComparison]::OrdinalIgnoreCase) -and
        (Split-Path -Leaf $resolved) -match '^NexusDeck-FeedQA-[0-9a-f]{32}$' -and
        -not ((Get-Item -LiteralPath $resolved).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
