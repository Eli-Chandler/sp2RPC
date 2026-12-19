"""Build a Windows UnityFS bundle containing the native entry point and manifest."""

import re
import struct
import sys
import uuid
from pathlib import Path

import UnityPy
from UnityPy.helpers.Tpk import UnityVersion, get_typetree_node
from UnityPy.helpers.TypeTreeHelper import write_typetree
from UnityPy.streams import EndianBinaryWriter

from install import UPDATED, VERSION

headers = sys.stdin.read()
major, minor = VERSION.split(".")
entry = Path(sys.argv[1])
build_id = uuid.uuid5(
    uuid.NAMESPACE_URL, "sp2RPC/" + VERSION + "/" + entry.read_bytes().hex()
)
v = "6000.3.20f1"


def p(f, *a):
    return struct.pack("<" + f, *a)


def b(f, *a):
    return struct.pack(">" + f, *a)


def pad(x, n):
    return x + b"\0" * (-len(x) % n)


def string(x):
    return pad(p("I", len(x)) + x, 4)


def wrap(k, x):
    h = headers.split(k + "Header =")[1].split("{")[1].split("}")[0]
    return bytes(map(int, re.findall("[0-9]+", h))) + b("I", len(x)) + x


names = [sys.argv[1]]
paths = ["assets/_modassets_/" + Path(x).name.lower() + ".bytes" for x in names]
assemblies = "".join(f'<Assembly path="{x}" />' for x in paths)
xml = f'<ModManifest buildID="{build_id}"><Mod name="sp2RPC" author="Eli Chandler" versionMajor="{major}" versionMinor="{minor}" lastUpdated="{UPDATED}" apiVersion="0.0.0.0" buildGameVersion="0.7.11.104" buildUnityVersion="{v}" buildOperatingSystem="Windows" description="Flight telemetry and control over kRPC"><Assemblies>{assemblies}</Assemblies><GameData/></Mod></ModManifest>'
assets = {
    "assets/_modassets_/modmanifest.xml.bytes": wrap(
        "Manifest", xml.encode("utf-8-sig")
    )
}
assets.update({k: wrap("Assembly", Path(f).read_bytes()) for k, f in zip(paths, names)})


def ptr(i):
    return dict(m_FileID=0, m_PathID=i)


def ref(i):
    return dict(preloadIndex=i, preloadSize=1, asset=ptr(i + 2))


bundle = dict(
    m_Name="sp2rpc",
    m_PreloadTable=[ptr(i + 2) for i in range(len(assets))],
    m_Container=[(k, ref(i)) for i, k in enumerate(assets)],
    m_MainAsset=dict(preloadIndex=0, preloadSize=0, asset=ptr(0)),
    m_RuntimeCompatibility=1,
    m_AssetBundleName="sp2rpc",
    m_Dependencies=[],
    m_IsStreamedSceneAssetBundle=False,
    m_ExplicitDataLayout=0,
    m_PathFlags=0,
    m_SceneHashes=[],
)
# SerializedFile format 22, Windows 64 target, type trees included.
m = v.encode() + b"\0" + p("i?i", 19, True, 2)
for t in [142, 49]:
    n = get_typetree_node(t, UnityVersion.from_str(v))
    w = EndianBinaryWriter(endian="<")
    for child in n.traverse():
        child.m_RefTypeHash = 0
        child.m_TypeFlags = int(child.m_Type == "Array")
    n.dump_blob(w, 22)
    m += p("i?h", t, False, -1) + bytes(16) + w.bytes + p("i", 0)
    if t == 142:
        w = EndianBinaryWriter(endian="<")
        write_typetree(bundle, n, w)
        ab = w.bytes
objs = [ab] + [string(Path(k).stem.encode()) + string(x) for k, x in assets.items()]
m += p("i", len(objs))
d = b""
for i, x in enumerate(objs):
    m = pad(m, 4) + p("qqIi", i + 1, len(d), len(x), int(i > 0))
    d = pad(d + x, 8)
m += bytes(13)
off = (48 + len(m) + 15) // 16 * 16
sf = pad(b("IIIIIIQQQ", 0, 0, 22, 0, 0, len(m), off + len(d), off, 0) + m, 16) + d
# One uncompressed block, one serialized file, UnityFS format 8.
info = (
    bytes(16)
    + b("IIIHIQQI", 1, len(sf), len(sf), 0, 1, 0, len(sf), 4)
    + b"CAB-"
    + build_id.hex.encode()
    + b"\0"
)
head = b"UnityFS\0" + b("I", 8) + b"5.x.x\0" + v.encode() + b"\0"
size = len(pad(head + bytes(20), 16)) + len(info) + len(sf)
fs = pad(head + b("QIII", size, len(info), len(info), 64), 16) + info + sf
if [o.type.name for o in UnityPy.load(fs).objects] != [
    "AssetBundle",
    "TextAsset",
    "TextAsset",
]:
    raise ValueError("Native bundle failed verification")
tag = b"SimplePlanes2ModHeaderV001"
Path(sys.argv[2]).write_bytes(tag + p("5q", len(tag) + 40, -1, -1, -1, -1) + fs)
