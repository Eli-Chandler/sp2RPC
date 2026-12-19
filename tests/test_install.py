import tempfile
import unittest
import xml.etree.ElementTree as ET
from pathlib import Path
from unittest.mock import patch

import install


class Installer(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.source = Path(temp.name)
        self.profile = self.source / "drive_c/users/steamuser" / install.PROFILE
        self.profile.mkdir(parents=True)
        self.settings = self.profile / "AppSettings.xml"
        self.original = b'<Settings><Mods><EnabledMods><EnabledMod name="Other" path="other"/></EnabledMods></Mods><Other value="5"/></Settings>'
        self.settings.write_bytes(self.original)
        for name in (*install.SERVICE, install.MOD):
            (self.source / name).write_bytes(name.encode())

    @patch("install.dependencies", return_value={"KRPC.Core.dll": b"dependency"})
    def test_install_upgrade_remove(self, _):
        for _ in range(2):
            install.configure(self.profile, self.source)
        mods = ET.parse(self.settings).findall("Mods/EnabledMods/EnabledMod")
        self.assertEqual([m.get("name") for m in mods], ["Other", "sp2RPC"])
        self.assertEqual(
            mods[1].get("path"),
            r"c:\users\steamuser\appdata\locallow\jundroo\simpleplanes 2\mods\sp2rpc.sp2-mod",
        )
        self.assertEqual(
            (self.profile / "AppSettings.xml.sp2rpc-backup").read_bytes(), self.original
        )
        folder = self.profile / "Mods/sp2RPC"
        self.assertEqual((folder / "KRPC.Core.dll").read_bytes(), b"dependency")
        (folder / "user.txt").touch()
        for _ in range(2):
            install.configure(self.profile, self.source, remove=True)
        root = ET.parse(self.settings)
        self.assertEqual(root.find("Other").get("value"), "5")
        self.assertEqual(
            [m.get("name") for m in root.findall("Mods/EnabledMods/EnabledMod")],
            ["Other"],
        )
        self.assertEqual(list(folder.iterdir()), [folder / "user.txt"])
        self.assertFalse((self.profile / "Mods" / install.MOD).exists())

    @patch("install.dependencies", side_effect=ValueError("checksum failed"))
    def test_failed_download_preserves_profile(self, _):
        with self.assertRaises(ValueError):
            install.configure(self.profile, self.source)
        self.assertEqual(self.settings.read_bytes(), self.original)
        self.assertFalse((self.profile / "Mods").exists())
