[CmdletBinding()]
param([ValidateRange(1,20)][int]$Rounds=1,[switch]$LocalDB,[ValidateRange(1,65535)][int]$Port=1433,[string]$User='sa')
$ErrorActionPreference='Stop'
$old=$env:XCASH_TEST_SQL
$failed=$false
Push-Location $PSScriptRoot
try {
    if (!(Test-Path '../PhilippineWallet.Api/PhilippineWallet.Api.csproj')) {throw 'Copy the DeadlockTests folder inside the XCASH backend folder first.'}
    $dir=Join-Path $PSScriptRoot ('Results-'+(Get-Date -Format yyyyMMdd-HHmmss-fff))
    New-Item -ItemType Directory -Path $dir | Out-Null
    Write-Host "Evidence folder $dir"
    dotnet build PhilippineWallet.Tests.csproj -m:1
    if ($LASTEXITCODE -ne 0) {throw 'Build failed. Check the .NET 10 SDK and NuGet restore.'}
    if ($LocalDB) {
        $env:XCASH_TEST_SQL='Server=(localdb)\MSSQLLocalDB;Integrated Security=true;TrustServerCertificate=true'
    } elseif (!$old) {
        $password=Read-Host "Password for $User on disposable local SQL Server port $Port" -AsSecureString
        $credential=New-Object System.Management.Automation.PSCredential($User,$password)
        $builder=New-Object System.Data.Common.DbConnectionStringBuilder
        $builder['Server']="127.0.0.1,$Port"
        $builder['User ID']=$User
        $builder['Password']=$credential.GetNetworkCredential().Password
        $builder['TrustServerCertificate']='True'
        $env:XCASH_TEST_SQL=$builder.ConnectionString
    } else {Write-Host 'Using the existing XCASH_TEST_SQL local test connection.'}
    foreach ($i in 1..$Rounds) {
        Write-Host "Running round $i of $Rounds"
        $log=Join-Path $dir "round-$i.log"
        $stderr=Join-Path $dir "round-$i.stderr.log"
        $arguments='test PhilippineWallet.Tests.csproj --no-build -m:1 --filter "Database=SqlServer" --results-directory "' + $dir + '" --logger "trx;LogFileName=round-' + $i + '.trx" --logger "console;verbosity=detailed"'
        $proc=Start-Process -FilePath (Get-Command dotnet -CommandType Application | Select-Object -First 1).Source -ArgumentList $arguments -WorkingDirectory $PSScriptRoot -RedirectStandardOutput $log -RedirectStandardError $stderr -NoNewWindow -PassThru -Wait
        if ($proc.ExitCode -ne 0) {$failed=$true}
        $trx=Join-Path $dir "round-$i.trx"
        if (!(Test-Path $trx)) {Write-Warning "No TRX. Check $log and $stderr"; $failed=$true; continue}
        [xml]$doc=Get-Content $trx -Raw -Encoding UTF8
        $cases=@($doc.TestRun.Results.UnitTestResult)
        if ($cases.Count -ne 4) {Write-Warning "Expected four tests. See $log"; $failed=$true; continue}
        foreach ($case in $cases) {
            $out=[string]$case.Output.StdOut
            $details=($out -split '\r?\n' | Where-Object {$_ -match '^\s*(mode=|A=)'}) -join ' '
            if ($case.outcome -ne 'Passed' -or !$details) {$failed=$true}
            if (!$details) {$details="No measurements. Review $log"}
            if ($case.outcome -ne 'Passed') {
                $msg=([string]$case.Output.ErrorInfo.Message -replace '\s+',' ').Trim()
                $details+=" | $msg"
            }
            "$i $($case.outcome) $($case.testName) $details" | Tee-Object -FilePath (Join-Path $dir 'Summary.txt') -Append
        }
    }
} finally {
    $env:XCASH_TEST_SQL=$old
    Pop-Location
}
if ($failed) {Write-Host 'FAIL - check Summary.txt and the logs.';exit 1}
Write-Host 'PASS - all batches met the ledger and response checks with zero observed deadlocks.'
