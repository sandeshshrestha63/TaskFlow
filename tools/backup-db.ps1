<#
.SYNOPSIS
    Backs up the TaskFlow database and deletes backups older than -KeepDays.
.DESCRIPTION
    Meant to run on a schedule (see README, "Backups"). Uses Windows authentication unless -ConnectionString is given.
    The backup file is written by SQL Server itself, so -Folder is a path on the database server.
    Old backups are only cleaned up when that folder is reachable from where this script runs.
.EXAMPLE
    .\backup-db.ps1
    .\backup-db.ps1 -Server ".\SQLEXPRESS" -Database TaskFlowDB -Folder "D:\Backups\TaskFlow" -KeepDays 30
#>
param(
    [string]$Server = ".\SQLEXPRESS",
    [string]$Database = "TaskFlowDB",
    [string]$Folder = "",          # default: the SQL Server instance's own backup folder
    [int]$KeepDays = 14,
    [string]$ConnectionString = "" # e.g. when using SQL logins; overrides -Server
)
$ErrorActionPreference = "Stop"

if (-not $ConnectionString) { $ConnectionString = "Server=$Server;Database=master;Integrated Security=True;TrustServerCertificate=True;" }
$connection = New-Object System.Data.SqlClient.SqlConnection $ConnectionString
$connection.Open()
try {
    $command = $connection.CreateCommand()
    $command.CommandTimeout = 0
    if (-not $Folder) {
        $command.CommandText = "SELECT SERVERPROPERTY('InstanceDefaultBackupPath')"
        $Folder = [string]$command.ExecuteScalar()
    }
    $file = Join-Path $Folder ("{0}_auto_{1:yyyyMMdd_HHmm}.bak" -f $Database, (Get-Date))
    # COPY_ONLY: doesn't disturb any other backup chain; CHECKSUM: detects corrupt pages while writing.
    $command.CommandText = "BACKUP DATABASE [$($Database.Replace(']', ']]'))] TO DISK = @file WITH COPY_ONLY, INIT, CHECKSUM"
    [void]$command.Parameters.AddWithValue("@file", $file)
    [void]$command.ExecuteNonQuery()
    Write-Output "Backed up $Database to $file"
}
finally { $connection.Close() }

if (Test-Path $Folder) {
    # Only files this script made ("_auto_"): manual backups in the same folder are never touched.
    Get-ChildItem $Folder -Filter "$($Database)_auto_*.bak" |
        Where-Object { $_.LastWriteTime -lt (Get-Date).AddDays(-$KeepDays) } |
        ForEach-Object { Remove-Item $_.FullName; Write-Output "Removed old backup $($_.Name)" }
}
