$repoRoot = $PSScriptRoot

$userPath = [Environment]::GetEnvironmentVariable("Path", "User")
$userParts = @()

if (-not [string]::IsNullOrWhiteSpace($userPath)) {
    $userParts = $userPath.Split(';', [StringSplitOptions]::RemoveEmptyEntries)
}

if ($userParts -notcontains $repoRoot) {
    $newUserPath = if ([string]::IsNullOrWhiteSpace($userPath)) {
        $repoRoot
    }
    else {
        "$userPath;$repoRoot"
    }

    [Environment]::SetEnvironmentVariable("Path", $newUserPath, "User")
    Write-Host "Added to User PATH: $repoRoot"
}
else {
    Write-Host "User PATH already contains: $repoRoot"
}

$sessionParts = $env:Path.Split(';', [StringSplitOptions]::RemoveEmptyEntries)
if ($sessionParts -notcontains $repoRoot) {
    $env:Path = "$repoRoot;$env:Path"
}

Write-Host "go2web is now available in this terminal."
Write-Host "Try: go2web -h"