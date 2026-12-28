<#
.SYNOPSIS
  Publishes the master and the worker, runs a group of load tests one after another and writes a summary.
.DESCRIPTION
  Set DbConnector__Provider and DbConnector__ConnectionString first. ALL DATA IN THAT DATABASE IS DELETED, so its name (for Oracle
  the user) must contain "loadtest". See README.md.
.EXAMPLE
  ./run.ps1 -Suite quick
.EXAMPLE
  ./run.ps1 -Suite full -DbContainer postgresql
#>
param(
    [ValidateSet('quick', 'scheduled', 'delayed', 'other', 'soak', 'full')] [string] $Suite = 'quick',
    # Process or container of the database, to measure its CPU and memory
    [int] $DbPid = 0,
    [string] $DbContainer = '',
    [string] $Results = (Join-Path $PSScriptRoot "results/$(Get-Date -Format 'yyyyMMdd-HHmmss')"),
    # Use the programs that the last run has published
    [switch] $SkipBuild
)
$ErrorActionPreference = 'Stop'
if (-not $env:DbConnector__ConnectionString) { throw 'Set DbConnector__Provider and DbConnector__ConnectionString first (see README.md)' }

$root = Split-Path $PSScriptRoot
$published = Join-Path $PSScriptRoot 'published'
$tool = Join-Path $published 'tool/loadtest.dll'
if (-not $SkipBuild) {
    $projects = [ordered]@{
        web    = "$root/backend/Hos.ScheduleMaster.Web"
        worker = "$root/backend/Hos.ScheduleMaster.QuartzHost"
        demo   = "$root/backend/Hos.ScheduleMaster.Demo"
        tool   = "$PSScriptRoot/src"
    }
    # The tests do not open the console, so an empty page saves building it with npm
    $stub = "$published/stub" -replace '\\', '/'
    New-Item -ItemType Directory -Force "$stub/dist" | Out-Null
    Set-Content "$stub/dist/index.html" '<html></html>'
    foreach ($name in $projects.Keys) {
        Write-Host "Publishing $name"
        $extra = if ($name -eq 'web') { "-p:BuildFrontend=false", "-p:FrontendDir=$stub/" } else { @() }
        dotnet publish $projects[$name] -c Release -o (Join-Path $published $name) -v quiet --nologo @extra
        if ($LASTEXITCODE) { throw "$name does not build" }
    }
}

$scheduled = @(
    's-rate50      run --rate 50 --seconds 30'
    's-rate100     run --rate 100 --seconds 30'
    's-rate150     run --rate 150 --seconds 30'
    's-rate200     run --rate 200 --seconds 30'
    's-rate250     run --rate 250 --seconds 30'
    's-rate200-w2  run --rate 200 --seconds 30 --workers 2'
    's-burst1000       run --burst 1000'
    's-burst1000-r2    run --burst 1000'
    's-burst1000-r3    run --burst 1000'
    's-burst2000       run --burst 2000'
    's-burst1000-w2    run --burst 1000 --workers 2 --assign 1'
    's-burst1000-w4    run --burst 1000 --workers 4 --assign 1'
    's-burst1000-w4-a4 run --burst 1000 --workers 4'
    's-burst1000-t50   run --burst 1000 --threads 50'
    's-burst1000-t100  run --burst 1000 --threads 100'
    's-burst300-1s     run --burst 300 --ms 1000'
    's-assembly300     run --burst 300 --kind assembly'
)
$delayed = @(
    'd-rate25      run --delayed-rate 25 --seconds 30'
    'd-rate50      run --delayed-rate 50 --seconds 30'
    'd-rate100     run --delayed-rate 100 --seconds 30'
    'd-rate100-w2  run --delayed-rate 100 --seconds 30 --workers 2'
    'd-rate150-w2  run --delayed-rate 150 --seconds 30 --workers 2'
    'd-backlog3000       run --backlog 3000 --drain 90'
    'd-backlog3000-w2    run --backlog 3000 --drain 90 --workers 2'
    'd-backlog3000-w2-a1 run --backlog 3000 --drain 90 --workers 2 --assign 1'
    'd-backlog3000-w4-a1 run --backlog 3000 --drain 90 --workers 4 --assign 1'
    'd-backlog1000-1s    run --backlog 1000 --ms 1000 --drain 90'
    'd-pending100k       run --delayed-rate 50 --seconds 30 --pending 100000'
    'd-pending500k       run --delayed-rate 50 --seconds 30 --pending 500000 --drain 150'
)
$other = @(
    'c-create1    create --concurrency 1'
    'c-create10   create --concurrency 10'
    'c-create50   create --concurrency 50'
    'k-http1000   capacity --tasks 1000'
    'k-http5000   capacity --tasks 5000'
    'k-http10000  capacity --tasks 10000'
    'k-assembly100 capacity --tasks 100 --kind assembly'
)
$soak = @('m-soak run --rate 100 --delayed-rate 50 --seconds 600 --workers 2')
$quick = @(
    's-rate100     run --rate 100 --seconds 30'
    's-burst1000   run --burst 1000'
    'd-rate50      run --delayed-rate 50 --seconds 30'
    'd-backlog3000 run --backlog 3000 --drain 90'
)
$tests = switch ($Suite) {
    'quick' { $quick }
    'scheduled' { $scheduled }
    'delayed' { $delayed }
    'other' { $other }
    'soak' { $soak }
    'full' { $scheduled + $delayed + $other + $soak }
}

$common = @('--published', $published, '--work', (Join-Path $PSScriptRoot 'work'), '--results', $Results)
if ($DbPid) { $common += '--db-pid', $DbPid }
if ($DbContainer) { $common += '--db-container', $DbContainer }
$number = 0
foreach ($test in $tests) {
    $name, $arguments = $test -split '\s+'
    $number++
    Write-Host "[$number/$($tests.Count)] $name"
    # A test that fails is noted in the results; the others can still run
    dotnet $tool @arguments --name $name @common
}

New-Item -ItemType Directory -Force $Results | Out-Null
$summary = Join-Path $Results 'summary.md'
dotnet $tool summary --results $Results | Out-File $summary -Encoding utf8
Write-Host "Summary: $summary"
