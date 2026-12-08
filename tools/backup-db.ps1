<#
.SYNOPSIS
    Backs up the TaskFlow database and its files (attachments, logos), and deletes backups older than -KeepDays.
.DESCRIPTION
    Meant to run on a schedule (see README, "Backups"). Uses Windows authentication unless -ConnectionString is given.
    The database backup is written by SQL Server itself, so -Folder is a path on the database server.
    The files are zipped into the same folder, so it must also be reachable from where this script runs
    (it is when the database is on this machine). Old backups are only cleaned up when the folder is reachable.
.EXAMPLE
    .\backup-db.ps1
    .\backup-db.ps1 -Server ".\SQLEXPRESS" -Database TaskFlowDB -Folder "D:\Backups\TaskFlow" -KeepDays 30
    .\backup-db.ps1 -FilesFolder "D:\TaskFlowFiles"
#>
param(
    [string]$Server = ".\SQLEXPRESS",
    [string]$Database = "TaskFlowDB",
    [string]$Folder = "",          # default: the SQL Server instance's own backup folder
    [int]$KeepDays = 14,
    [string]$ConnectionString = "", # e.g. when using SQL logins; overrides -Server
    # The app's AttachmentSettings:StorageRoot. Default: TaskFlowFiles inside the app folder next to this script.
    [string]$FilesFolder = (Join-Path $PSScriptRoot "..\TaskFlow\TaskFlowFiles")
)
$ErrorActionPreference = "Stop"
$stamp = "{0:yyyyMMdd_HHmm}" -f (Get-Date)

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
    $file = Join-Path $Folder "$($Database)_auto_$stamp.bak"
    # COPY_ONLY: doesn't disturb any other backup chain; CHECKSUM: detects corrupt pages while writing.
    $command.CommandText = "BACKUP DATABASE [$($Database.Replace(']', ']]'))] TO DISK = @file WITH COPY_ONLY, INIT, CHECKSUM"
    [void]$command.Parameters.AddWithValue("@file", $file)
    [void]$command.ExecuteNonQuery()
    Write-Output "Backed up $Database to $file"
}
finally { $connection.Close() }

if (-not (Test-Path $Folder)) {
    Write-Warning "$Folder isn't reachable from here: files not backed up and old backups not cleaned up."
    exit
}

# Files: attachments and logos aren't in the database. A file being written at this moment may be skipped by the zip;
# that's fine for a nightly run (it's in the next one).
if (Test-Path $FilesFolder) {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = Join-Path $Folder "TaskFlowFiles_auto_$stamp.zip"
    if (Test-Path $zip) { Remove-Item $zip }
    [IO.Compression.ZipFile]::CreateFromDirectory((Resolve-Path $FilesFolder).Path, $zip)
    Write-Output "Backed up files from $FilesFolder to $zip"
} else {
    Write-Warning "Files folder $FilesFolder not found: attachments and logos not backed up. Pass -FilesFolder."
}

# Only files this script made ("_auto_"): manual backups in the same folder are never touched.
Get-ChildItem $Folder | Where-Object { $_.Name -like "$($Database)_auto_*.bak" -or $_.Name -like "TaskFlowFiles_auto_*.zip" } |
    Where-Object { $_.LastWriteTime -lt (Get-Date).AddDays(-$KeepDays) } |
    ForEach-Object { Remove-Item $_.FullName; Write-Output "Removed old backup $($_.Name)" }
