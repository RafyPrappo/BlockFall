# BlockFall updater: pull without the Unity-reimport abort, forever.
# Usage (PowerShell, Unity closed):  .\update.ps1
$ErrorActionPreference = 'Stop'
if (Get-Process Unity -ErrorAction SilentlyContinue) {
    Write-Host 'Close Unity first, then run .\update.ps1 again.' -ForegroundColor Yellow
    exit 1
}
git fetch origin
# Discard only Unity-generated / reimport churn; never touch real edits elsewhere.
git checkout -- Assets/Resources/Sprites Assets/Resources/Textures 2>$null
git checkout -- '*.meta' 2>$null
$dirty = git status --porcelain
if ($dirty) {
    Write-Host 'Local changes outside generated art; stashing them (git stash pop to restore):'
    Write-Host $dirty
    git stash push -u -m 'blockfall-update-autostash'
}
git checkout feature/expansion
git pull --ff-only origin feature/expansion
if ($LASTEXITCODE -ne 0) {
    Write-Host 'Fast-forward failed; resetting to origin/feature/expansion (stash kept).'
    git reset --hard origin/feature/expansion
}
Write-Host 'Updated. Open Unity and press Play from MainMenu (Apply Everything optional).'
