Control a single-player SimplePlanes 2 aircraft and stream telemetry from Python using kRPC 0.8.0.

- **Plugin ZIP** (when attached) contains the compiled sp2RPC plugin and a Bash installer. Extract it and run `./install-plugin.sh` with the game closed.
- **Source ZIP** includes the plugin build scripts, Python client, optional arena adapter and tests. Building the plugin requires a local game installation, BepInEx 5 and .NET 10.
- **Python wheel** contains the connector only. Install it alongside the pinned upstream kRPC client downloaded by the installer.

See the included README for Steam launch options and examples. Tested on Linux with Proton. No game files or third-party binaries are bundled.
