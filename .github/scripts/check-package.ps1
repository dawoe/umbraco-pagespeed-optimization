# Asserts that the packed NuGet packages are complete and wired together correctly.
# Guards against a stale --no-build manifest or a broken pack target producing packages without the bundled
# persistence assemblies or the compiled backoffice client assets, and against a dependency on a package that
# does not exist (the persistence projects are bundled into the main package, never published on their own).
param(
    [Parameter(Mandatory = $true)]
    [string] $PackageDirectory
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

$mainId = 'Umbraco.Community.PagespeedOptimizer'
$coreId = "$mainId.Core"
$infrastructureId = "$mainId.Infrastructure"
$backOfficeId = "$mainId.BackOffice"
$expectedIds = @($mainId, $coreId, $infrastructureId, $backOfficeId)

$clientPrefix = 'staticwebassets/App_Plugins/pagespeedoptimizer/'

# Reads the nuspec and the entry names of a package.
function Read-Package([System.IO.FileInfo] $file) {
    $zip = [System.IO.Compression.ZipFile]::OpenRead($file.FullName)
    try {
        $nuspecEntry = @($zip.Entries | Where-Object { $_.FullName -notlike '*/*' -and $_.FullName -like '*.nuspec' })
        if ($nuspecEntry.Count -ne 1) {
            throw "Package '$($file.Name)' has $($nuspecEntry.Count) nuspec files at its root, expected 1."
        }

        $reader = New-Object System.IO.StreamReader($nuspecEntry[0].Open())
        try { [xml] $nuspec = $reader.ReadToEnd() }
        finally { $reader.Dispose() }

        # The client is configured at runtime from Umbraco's auth context: no dev-machine server URL may end up
        # in the shipped bundle (entry-point.js, umbraco-package.json and every other App_Plugins file).
        $withLocalhost = @($zip.Entries |
            Where-Object { $_.FullName.StartsWith($clientPrefix) -and $_.Length -gt 0 } |
            Where-Object {
                $entryReader = New-Object System.IO.StreamReader($_.Open())
                try { $entryReader.ReadToEnd() -match 'localhost' }
                finally { $entryReader.Dispose() }
            } |
            ForEach-Object { $_.FullName })

        [pscustomobject] @{
            File          = $file
            Id            = $nuspec.package.metadata.id
            Version       = $nuspec.package.metadata.version
            Nuspec        = $nuspec
            Entries       = @($zip.Entries | ForEach-Object { $_.FullName })
            WithLocalhost = $withLocalhost
        }
    }
    finally {
        $zip.Dispose()
    }
}

# Symbol packages (.snupkg, or .symbols.nupkg in the legacy format) are not checked.
$files = @(Get-ChildItem -Path $PackageDirectory -Filter '*.nupkg' -Recurse |
    Where-Object { $_.Extension -eq '.nupkg' -and $_.Name -notlike '*.symbols.nupkg' })

$packages = @($files | ForEach-Object { Read-Package $_ })
$problems = New-Object System.Collections.Generic.List[string]

# Exactly the four packages, no fifth one (e.g. a persistence project or the test site) and none missing.
$actualIds = @($packages | ForEach-Object { $_.Id } | Sort-Object)
$sortedExpectedIds = @($expectedIds | Sort-Object)
if (($actualIds -join ';') -ne ($sortedExpectedIds -join ';')) {
    throw "Expected exactly the packages $($sortedExpectedIds -join ', ') in '$PackageDirectory' but found $($packages.Count): $($files.Name -join ', ')"
}

$main = $packages | Where-Object { $_.Id -eq $mainId }
$backOffice = $packages | Where-Object { $_.Id -eq $backOfficeId }

# The main package bundles the two persistence providers (they are not published as packages).
$expectedMainFiles = @(
    'lib/net10.0/Umbraco.Community.PagespeedOptimizer.dll',
    'lib/net10.0/Umbraco.Community.PagespeedOptimizer.Persistence.Sqlite.dll',
    'lib/net10.0/Umbraco.Community.PagespeedOptimizer.Persistence.SqlServer.dll'
)
$missingMainFiles = @($expectedMainFiles | Where-Object { $main.Entries -notcontains $_ })
if ($missingMainFiles.Count -gt 0) {
    $problems.Add("Package '$($main.File.Name)' is missing: $($missingMainFiles -join ', ')")
}

# Core, Infrastructure and BackOffice stay package dependencies and must not be bundled.
$wronglyBundled = @($expectedIds | Where-Object { $_ -ne $mainId } |
    ForEach-Object { "lib/net10.0/$_.dll" } |
    Where-Object { $main.Entries -contains $_ })
if ($wronglyBundled.Count -gt 0) {
    $problems.Add("Package '$($main.File.Name)' bundles assemblies of other packages: $($wronglyBundled -join ', ')")
}

# Dependencies of the main package: no persistence package (it does not exist), Infrastructure pinned to the
# exact same version (the bundled persistence assemblies use its internals), and BackOffice.
$dependencies = @($main.Nuspec.package.metadata.dependencies.group | ForEach-Object { $_.dependency })
$persistenceDependencies = @($dependencies | Where-Object { $_.id -like '*Persistence*' } | ForEach-Object { $_.id })
if ($persistenceDependencies.Count -gt 0) {
    $problems.Add("Package '$($main.File.Name)' depends on persistence packages that are not published: $($persistenceDependencies -join ', ')")
}

$expectedInfrastructureRange = "[$($main.Version)]"
$infrastructureDependencies = @($dependencies | Where-Object { $_.id -eq $infrastructureId })
if ($infrastructureDependencies.Count -eq 0) {
    $problems.Add("Package '$($main.File.Name)' has no dependency on $infrastructureId.")
}
foreach ($dependency in $infrastructureDependencies) {
    if ($dependency.version -ne $expectedInfrastructureRange) {
        $problems.Add("Package '$($main.File.Name)' depends on $infrastructureId '$($dependency.version)', expected exactly '$expectedInfrastructureRange'.")
    }
}

if (@($dependencies | Where-Object { $_.id -eq $backOfficeId }).Count -eq 0) {
    $problems.Add("Package '$($main.File.Name)' has no dependency on $backOfficeId.")
}

# The BackOffice package carries the built client bundle as static web assets.
$expectedClientFiles = @(
    "$($clientPrefix)umbraco-package.json",
    "$($clientPrefix)entry-point.js"
)
$missingClientFiles = @($expectedClientFiles | Where-Object { $backOffice.Entries -notcontains $_ })
if ($missingClientFiles.Count -gt 0) {
    $problems.Add("Package '$($backOffice.File.Name)' is missing: $($missingClientFiles -join ', ')")
}

$withLocalhost = @($packages | ForEach-Object { $_.WithLocalhost })
if ($withLocalhost.Count -gt 0) {
    $problems.Add("'localhost' found in the client bundle: $($withLocalhost -join ', ')")
}

if ($problems.Count -gt 0) {
    foreach ($package in $packages) {
        Write-Host "Package entries of '$($package.File.Name)':"
        $package.Entries | ForEach-Object { Write-Host "  $_" }
    }
    throw ($problems -join [Environment]::NewLine)
}

Write-Host "Packages $($files.Name -join ', ') contain all expected files and dependencies."
