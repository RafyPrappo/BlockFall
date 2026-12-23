# _Project — target layout

This is the project's home for **new** assets. Existing scenes, scripts
and prefabs still live in their original folders (`Assets/Scenes`,
`Assets/Scripts`, `Assets/Prefabs`, ...) and were deliberately **not**
moved in the professional pass: moving assets without the Unity editor
risks GUID/.meta mismatches that silently break scene references.

## Migration path (do it in the editor, one folder at a time)

1. Open the project in Unity; let it import and compile clean.
2. Drag one folder's contents into the matching `_Project/` folder
   **inside the Project window** (Unity moves the `.meta` files with
   them, preserving GUIDs and references).
3. Press Play from MainMenu, confirm nothing is missing, commit.
4. Repeat per folder. Suggested order: Config (already here),
   Prefabs, Scenes, UI, Art, Audio, Scripts last (asmdefs move with
   the Scripts folder — `BlockFall.Runtime.asmdef` must stay at the
   root of wherever the runtime scripts live).

Until a folder is migrated, its README below says where things
currently live. New assets should be created directly in `_Project/`.
