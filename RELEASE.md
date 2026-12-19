sp2RPC now loads through the native SimplePlanes 2 mod system. Tested in a rendered single-player flight on Linux with Proton, Steam build 27450468.

Download the **plugin ZIP**, close the game and run `python3 install.py` inside the extracted folder. Set Steam launch options to `SP2_RPC=1 %command%`. See the [installation guide](https://github.com/Eli-Chandler/sp2RPC#install) for Python setup, custom profiles and removal.

If upgrading, move the old `BepInEx/plugins/SimplePlanesRpc` folder outside the game first to avoid loading two servers.

Use `import krpc` and `krpc.connect()` directly. The separate sp2rpc wheel is optional. The source ZIP is for developers who want to build against their own installation. No game binaries are included.
