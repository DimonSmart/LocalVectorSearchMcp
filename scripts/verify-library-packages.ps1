param(
    [Parameter(Mandatory = $true)]
    [string] $PackageDirectory,
    [string] $Version = "0.1.0"
)

$ErrorActionPreference = "Stop"
Set-StrictMode -Version Latest

$packageDirectory = (Resolve-Path -LiteralPath $PackageDirectory).Path
$escapedDirectory = [System.Security.SecurityElement]::Escape($packageDirectory)
$workingDirectory = Join-Path ([System.IO.Path]::GetTempPath()) "local-vector-search-package-smoke-$([Guid]::NewGuid().ToString('N'))"
New-Item -ItemType Directory -Path $workingDirectory | Out-Null
$configPath = Join-Path $workingDirectory "NuGet.Config"
$cachePath = Join-Path $workingDirectory "packages"
$project = Join-Path $PSScriptRoot "../examples/PackageSmoke/PackageSmoke.csproj"
$oldVersion = $env:LocalVectorSearchVersion
try {
    # Use source mapping so the consumer always tests the freshly packed
    # library, even if the same version exists on nuget.org.
    @"
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="local" value="$escapedDirectory" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="local">
      <package pattern="DimonSmart.LocalVectorSearch" />
      <package pattern="DimonSmart.LocalVectorSearch.Core" />
    </packageSource>
    <packageSource key="nuget.org">
      <package pattern="*" />
    </packageSource>
  </packageSourceMapping>
</configuration>
"@ | Set-Content -LiteralPath $configPath -Encoding utf8

    $env:LocalVectorSearchVersion = $Version
    dotnet restore $project --configfile $configPath --packages $cachePath
    if ($LASTEXITCODE -ne 0) { throw "Consumer restore failed" }
    dotnet run --project $project --configuration Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw "Consumer smoke failed" }
}
finally {
    $env:LocalVectorSearchVersion = $oldVersion
    Remove-Item -LiteralPath $workingDirectory -Recurse -Force
}
