# Updating BlockFall (no more pull aborts)

Root cause of the old abort: `.gitattributes` claimed sprite PNGs were
Git LFS pointers while the repo stored them as plain files, and Unity
reimport dirtied tracked art. Fixed: **no LFS anywhere**, PNGs are
`binary -filter -diff -merge -text`, `.meta` are LF text, Unity-generated
folders are gitignored.

## Every update (Unity closed)
```powershell
.\update.ps1
```
Or manually:
```powershell
git fetch origin
git checkout -- Assets/Resources/Sprites Assets/Resources/Textures
git pull --ff-only origin feature/expansion
```
Then open Unity, Play from MainMenu. Apply Everything is optional
(runtime bootstrap builds anything missing).
