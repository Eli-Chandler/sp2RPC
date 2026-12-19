"""Register the native SimplePlanes 2 mod in a closed game's profile."""

import argparse
import hashlib
import os
import tempfile
import urllib.request
import xml.etree.ElementTree as ET
import zipfile
from pathlib import Path, PureWindowsPath

ROOT = Path(__file__).resolve().parent
MOD = "sp2rpc.sp2-mod"
VERSION = "0.3"
UPDATED = "2026-12-19T00:00:00"
SERVICE = ("SimplePlanesRpc.dll", "SimplePlanesRpc.xml")
LIBRARIES = ("KRPC.Core.dll", "KRPC.Core.xml", "Google.Protobuf.dll")
PROFILE = Path("AppData/LocalLow/Jundroo/SimplePlanes 2")


def default_profile():
    if os.name == "nt":
        return Path.home() / PROFILE
    game = Path(
        os.environ.get(
            "SP2_GAME",
            Path.home() / ".local/share/Steam/steamapps/common/SimplePlanes 2",
        )
    )
    return (
        game.parent.parent / "compatdata/2840470/pfx/drive_c/users/steamuser" / PROFILE
    )


def windows_path(path):
    if os.name == "nt":
        return str(path.resolve()).lower()
    for parent in path.resolve().parents:
        if parent.name == "drive_c":
            return str(
                PureWindowsPath("C:/", *path.resolve().relative_to(parent).parts)
            ).lower()
    raise ValueError("Specify --profile inside the Proton prefix's drive_c")


def replace(path, data):
    path.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.NamedTemporaryFile(dir=path.parent, delete=False) as f:
        tmp = Path(f.name)
        f.write(data)
    try:
        tmp.replace(path)
    finally:
        tmp.unlink(missing_ok=True)


def dependencies():
    cache = ROOT / ".local"
    for line in (ROOT / "SHA256SUMS").read_text().splitlines():
        digest, name = line.split()
        path = cache / name
        source = Path(os.environ.get("KRPC_CACHE", cache)) / name
        if path.is_file():
            source = path
        if source.is_file():
            data = source.read_bytes()
        else:
            url = "https://github.com/krpc/krpc/releases/download/v0.8.0/" + name
            with urllib.request.urlopen(url, timeout=60) as response:
                data = response.read()
        if hashlib.sha256(data).hexdigest() != digest:
            raise ValueError(
                f"Checksum mismatch for {source}. Remove the invalid file and retry."
            )
        if source != path or not path.exists():
            replace(path, data)
    with zipfile.ZipFile(cache / "krpc-0.8.0.zip") as archive:
        return {name: archive.read("GameData/kRPC/" + name) for name in LIBRARIES}


def configure(profile, source, remove=False):
    settings = profile / "AppSettings.xml"
    original = settings.read_bytes()
    root = ET.fromstring(
        original, parser=ET.XMLParser(target=ET.TreeBuilder(insert_comments=True))
    )
    mods = root.find("Mods")
    if mods is None:
        mods = ET.SubElement(root, "Mods")
    if not remove and mods.get("modSupportEnabled", "true").lower() == "false":
        raise ValueError("Mod support is disabled in this profile")
    enabled = mods.find("EnabledMods")
    if enabled is None:
        enabled = ET.SubElement(mods, "EnabledMods")
    folder = profile / "Mods"
    path = windows_path(folder / MOD)
    for mod in enabled.findall("EnabledMod"):
        if mod.get("path", "").lower() == path:
            if mod.get("name") != "sp2RPC":
                raise ValueError(f"Another mod uses {path}")
            enabled.remove(mod)
        elif mod.get("name") == "sp2RPC" and not remove:
            raise ValueError(
                "An existing sp2RPC mod is registered in a different directory"
            )
    files = folder / "sp2RPC"
    if not remove:
        payload = {name: (source / name).read_bytes() for name in SERVICE}
        bundle = (source / MOD).read_bytes()
        payload.update(dependencies())
        ET.SubElement(
            enabled,
            "EnabledMod",
            name="sp2RPC",
            version=VERSION,
            lastUpdated=UPDATED,
            path=path,
        )
    updated = ET.tostring(root, encoding="utf-8", xml_declaration=True)
    if settings.read_bytes() != original:
        raise RuntimeError(
            "AppSettings.xml changed during installation. Close the game and retry."
        )
    backup = profile / "AppSettings.xml.sp2rpc-backup"
    if not backup.exists():
        replace(backup, original)
    if not remove:
        for name, data in payload.items():
            replace(files / name, data)
        replace(folder / MOD, bundle)
    replace(settings, updated)
    if remove:
        (folder / MOD).unlink(missing_ok=True)
        for name in SERVICE + LIBRARIES:
            (files / name).unlink(missing_ok=True)
        if files.is_dir() and not any(files.iterdir()):
            files.rmdir()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--profile", type=Path, default=default_profile())
    parser.add_argument("--uninstall", action="store_true")
    args = parser.parse_args()
    source = ROOT if (ROOT / MOD).exists() else ROOT / ".local/SimplePlanesRpc"
    if not (args.profile / "AppSettings.xml").exists():
        parser.error(
            "Start the game once, close it and specify --profile with the folder containing AppSettings.xml"
        )
    configure(args.profile, source, args.uninstall)
    print("Removed" if args.uninstall else "Installed", "sp2RPC in", args.profile)
