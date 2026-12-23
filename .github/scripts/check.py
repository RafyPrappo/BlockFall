#!/usr/bin/env python3
"""No-licence structure/syntax checks for BlockFall CI.

Runs anywhere Python 3 does — no Unity licence needed. Catches the
bug classes that previously shipped unseen: unbalanced braces,
duplicate/missing .meta GUIDs, scripts outside the BlockFall.*
namespaces, malformed asmdef/manifest JSON, and template leftovers
creeping back into Build Settings.

This is NOT a compile check. Real compilation + EditMode tests run
in the unity-tests job once a Unity licence secret is configured
(see .github/workflows/unity-ci.yml).
"""
import json
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
errors = []


def fail(msg):
    errors.append(msg)
    print("FAIL:", msg)


def strip_strings_and_comments(src):
    src = re.sub(r"//.*", "", src)
    src = re.sub(r"/\*.*?\*/", "", src, flags=re.S)
    src = re.sub(r'\$?"(?:\\.|[^"\\])*"', '""', src)
    src = re.sub(r"'(?:\\.|[^'\\])'", "''", src)
    return src


# 1. Every game script: namespace + brace balance.
for base in ("Assets/Scripts", "Assets/Editor", "Assets/Tests"):
    for dirpath, _dirs, files in os.walk(os.path.join(ROOT, base)):
        for name in files:
            if not name.endswith(".cs"):
                continue
            path = os.path.join(dirpath, name)
            rel = os.path.relpath(path, ROOT)
            src = open(path, encoding="utf-8").read()
            if not re.search(r"^namespace BlockFall(\.|\s|{)", src, re.M):
                fail(f"{rel}: no BlockFall.* namespace")
            code = strip_strings_and_comments(src)
            if code.count("{") != code.count("}"):
                fail(f"{rel}: unbalanced braces "
                     f"({code.count('{')} open, {code.count('}')} close)")

# 2. .meta GUID uniqueness + every asset has a .meta (and vice versa).
guids = {}
for dirpath, _dirs, files in os.walk(os.path.join(ROOT, "Assets")):
    for name in files:
        path = os.path.join(dirpath, name)
        rel = os.path.relpath(path, ROOT)
        if name.endswith(".meta"):
            m = re.search(r"^guid: ([0-9a-f]{32})$",
                          open(path, encoding="utf-8", errors="ignore").read(), re.M)
            if not m:
                fail(f"{rel}: .meta without a GUID")
            elif m.group(1) in guids:
                fail(f"{rel}: duplicate GUID also in {guids[m.group(1)]}")
            else:
                guids[m.group(1)] = rel
            if not os.path.exists(path[:-5]):
                fail(f"{rel}: orphan .meta (asset missing)")
        elif not os.path.exists(path + ".meta"):
            fail(f"{rel}: asset without .meta")
    # folders need .meta too (except Assets itself)
    if dirpath != os.path.join(ROOT, "Assets"):
        if not os.path.exists(dirpath + ".meta"):
            fail(f"{os.path.relpath(dirpath, ROOT)}: folder without .meta")

# 3. asmdef + manifest JSON is valid; required asmdefs exist.
for rel in ("Assets/Scripts/BlockFall.Runtime.asmdef",
            "Assets/Editor/BlockFall.Editor.asmdef",
            "Assets/Tests/EditMode/BlockFall.Tests.asmdef",
            "Packages/manifest.json"):
    try:
        json.load(open(os.path.join(ROOT, rel)))
    except Exception as exc:  # noqa: BLE001
        fail(f"{rel}: invalid JSON ({exc})")

# 4. Template bloat stays deleted; Build Settings stay clean.
for rel in ("Assets/Welcome", "Assets/TextMesh Pro/Examples & Extras",
            "Assets/Scenes/SampleScene.unity"):
    if os.path.exists(os.path.join(ROOT, rel)):
        fail(f"{rel}: template bloat is back")
build = open(os.path.join(ROOT, "ProjectSettings/EditorBuildSettings.asset")).read()
if "SampleScene" in build:
    fail("EditorBuildSettings still lists SampleScene")
for scene in ("Assets/Scenes/MainMenu.unity", "Assets/Scenes/GameScene.unity"):
    if scene not in build:
        fail(f"EditorBuildSettings missing {scene}")

if errors:
    print(f"\n{len(errors)} check(s) failed")
    sys.exit(1)
print("All structure checks passed "
      f"({len(guids)} unique asset GUIDs).")
