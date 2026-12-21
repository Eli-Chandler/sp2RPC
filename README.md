# sp2RPC

Fly a SimplePlanes 2 aircraft from Python. Read flight instruments, stream terrain and aircraft motion, take screenshots, and control individual inputs through a local [kRPC](https://github.com/krpc/krpc/releases/tag/v0.8.0) service.

[Releases](https://github.com/Eli-Chandler/sp2RPC/releases) · [Protocol tests](https://github.com/Eli-Chandler/sp2RPC/actions/workflows/ci.yml) · [Telemetry example](examples/telemetry.py)

```python
import krpc

with krpc.connect() as conn:
    aircraft = conn.simple_planes.active_aircraft
    if aircraft is not None:
        sample = aircraft.flight().sample
        print(sample.true_air_speed, sample.surface_altitude)
```

## Install

Tested in single-player on Linux with Proton, Steam build 27450468 (0.7.11.104). The plugin uses internal game APIs, so updates can break compatibility. Native Windows installation is untested.

The game loads sp2RPC as a native `.sp2-mod`. Your Python program only needs [upstream kRPC 0.8.0](https://github.com/krpc/krpc/releases/tag/v0.8.0).

**Upgrading from v0.2 or earlier?** Close the game and move the old `BepInEx/plugins/SimplePlanesRpc` folder outside the game directory first. Leave other plugins in place. Remove the winhttp launch override if nothing else uses it.

1. Start SimplePlanes 2 once to create your profile, then close the game. Extract the **plugin ZIP** from [the latest release](https://github.com/Eli-Chandler/sp2RPC/releases/latest).
2. From the extracted directory, use Python 3.10+ with venv to install the mod and client.

   ```sh
   python3 install.py
   python3 -m venv .venv
   .venv/bin/python -m pip install .local/krpc-*.whl
   ```

3. In Steam on Linux, set the game's launch options to `SP2_RPC=1 %command%`. Start the game and choose **Fly → Fly Solo**.
4. Run `.venv/bin/python telemetry.py` from the plugin ZIP or `.venv/bin/python examples/telemetry.py` from source.

The installer verifies the kRPC downloads, copies the mod into the profile's `Mods` directory and registers it in `AppSettings.xml`. It keeps the original as `AppSettings.xml.sp2rpc-backup`. It leaves the game binaries untouched. For a custom Steam library set `SP2_GAME` to the game directory or pass `--profile` with the directory containing `AppSettings.xml`. The usual Proton path ends in `compatdata/2840470/pfx/drive_c/users/steamuser/AppData/LocalLow/Jundroo/SimplePlanes 2`.

Check `ModLoadLog.txt` and `Player.log` in your profile for the registration and listener. Remove `SP2_RPC=1` to disable the listener. To uninstall, close the game and run `python3 install.py --uninstall` with the same profile.

The listener accepts local clients on 127.0.0.1 port 50000. Any local process can read flight data and request controls. Use a trusted machine. Do not forward the port. The plugin exposes no aircraft in multiplayer, the menu or the designer. Flight controls only affect hardware and inputs the aircraft actually uses.

## Read a consistent flight sample

```python
import krpc

with krpc.connect(name="instruments") as conn:
    sp = conn.simple_planes
    plane = sp.active_aircraft
    if plane is None:
        raise SystemExit("Start a single-player flight first")
    with conn.add_stream(getattr, plane.flight(), "sample") as read:
        read.rate = 100
        for _ in range(10):
            sample = read()
            print(sample.time, sample.surface_altitude, sample.body_rates)
            with read.condition:
                read.wait(timeout=1)
```

The optional `sp2rpc` wheel wraps `krpc.connect()` and reads `SP2_RPC_HOST`. The client discovers types and documentation from the running server. Use `help(type(plane))` and `dir(plane.flight())` to explore it. A stream repeats the procedure on the server. Its value is the latest sample. Use sample.time to skip duplicates. Reacquire aircraft, flight, gun and control handles and recreate their streams on respawn. Old handles cannot control a new plane.

## Controls

The first client to write owns the flight controls until it calls `plane.control.release()`, disconnects or the plane changes. Other clients can read concurrently. Only channels you write are overridden. Release removes those overrides. Group changes persist in the game.

```python
control = plane.control  # inside the connection context
control.throttle = 0.6
control.set_inputs(0.0, 0.0, 0.0, 0.6, False)  # pitch, roll, yaw, throttle, fire
control.set_action_group(2, True)
control.release()
```

Read a control property to see the applied input. The simulator may need another frame before the change appears. Pitch, roll, yaw, trim, flaps and vtol accept −1 to 1. Throttle and brake accept 0 to 1. Brakes is a boolean convenience for full brake. Gear, fire and countermeasures are booleans. Use get_action_group, set_action_group or toggle_action_group with groups 1–8. Prefer absolute commands when retrying. Control response depends on your surface bindings. No automatic flight controller runs.

## Flight API

- `sp.phase`, `sp.ut`, `sp.world`, `sp.aircraft`, `sp.active_aircraft` and `sp.screenshot()` expose lifecycle, elapsed simulation seconds, aircraft handles and PNG bytes. Flight phases are idle and flight.
- Aircraft position, velocity, angular_velocity(frame), direction, up, pitch, heading, bank, speed and alive describe motion. World coordinates are X, up, Z. Body coordinates are right, up, forward. Use `plane.transform_position(point, src, dst)` for points and `plane.transform_direction(vector, src, dst)` for free vectors. Pass `sp.ReferenceFrame.world`, `sp.ReferenceFrame.body` or `sp.ReferenceFrame.horizon` (level with aircraft heading). Angular velocity uses `plane.angular_velocity(frame)` in rad/s.
- Your aircraft also exposes fuel, fuel_capacity, thrust in newtons, damage, control and flight().
- Contacts expose shooting for 0.2 s after gunfire and launch for 0.3 s after release. Engine and propeller dictionaries on your own flight object use part IDs as keys. Read engine_rpm, engine_active, engine_torque, propeller_rpm, propeller_connected and propeller_thrust (signed forward newtons).
- Flight sample includes time, position, direction, up, velocity, acceleration, body_rates, pitch, roll, heading, angle_of_attack, sideslip_angle, true_air_speed, mean_altitude, surface_altitude, vertical_speed, g_force, thrust, fuel and damage. Angles use degrees, distances metres and velocities m/s. Positive pitch is nose up, positive roll is right wing down. Positive body rates turn the nose down, turn it right and raise the right wing respectively. Fuel is in game units. G force is estimated from acceleration minus gravity. Ignore acceleration during spawn.
- Individual flight properties include horizontal_speed, atmosphere_density, static_pressure, dynamic_pressure, static_air_temperature, speed_of_sound, mach, air_velocity and guns. Air velocity is wind-relative in body axes. Each gun exposes part_id, direction, armed, damaged, shots_fired, ammo (−1 when unlimited), cooldown, muzzle_position, body_velocity, spread, spread_velocity (maximum random velocity in m/s), muzzle_speed, rounds_per_second, burst_size, burst_pause and lifetime.

Use `sp.screenshot_from(yaw,pitch,distance)` for a private camera in degrees and metres. For asynchronous capture, call `sp.request_screenshot(yaw,pitch,distance)` and continue sending controls while capture runs. Once `sp.screenshot_ready` is true, `sp.read_screenshot()` returns PNG bytes. One capture may be pending per service. Standalone rendering runs on Unity’s main thread.

## Weapons and targeting

Use `control.pod_pitch`, `pod_yaw` and `pod_zoom` for targeting pod axes (−1 to 1). Use `control.fire` for guns and `control.fire_weapon` for the selected weapon. Pulse `cycle_targeting_mode`, `next_weapon`, `previous_weapon`, `next_target` or `previous_target` by setting the property true, observing it on the next applied sample, and releasing it. Use `control.parking_brake` to set the parking brake. Read `plane.grounded`, `plane.mass`, `plane.center_of_mass`, `flight.part_damage`, `flight.warning` and `flight.incoming_missile` on your aircraft.

Read `flight.targeting_mode`, `selected_weapon`, `weapon_names`, `weapon_ammo`, `countermeasure_ammo`, `target_selected`, `target_distance` (metres), `target_locking` and `target_locked`. Weapon names and ammo share indices. Unlimited ammunition is reported as −1. A fired missile that remains in the mounted list has not separated. Launch and incoming signals require separation. Each entry in `flight.missiles` exposes part_id, armed, fired, seeker, angle, min_range and max_range. The flight also exposes target_angle, target_occluded, target_lock_progress, weapon_min_range and weapon_angle. These readings are private to the pilot.

## Architecture and verification

`src/` defines the service and remote types using upstream kRPC attributes. `unity/` reads game objects and applies inputs on Unity's main thread.

To build from source on Linux, install the .NET 10 SDK, Bash, curl, unzip and sha256sum. Install `ilspycmd` with `dotnet tool install --global ilspycmd` and add the tool directory to PATH. Install `UnityPy==1.25.4` in a Python virtual environment. Run `./install-plugin.sh` with that environment active. The builder reads the bundle format identifiers from your local Game.dll. The native entry point loads the DLLs from the adjacent sp2RPC folder so kRPC can locate its XML documentation.

Run `./build.sh` then `python -m pip install .local/krpc-*.whl ./python` and `python -m unittest discover -s tests` for the wire test. It starts a local kRPC process and a deterministic feed, exercises streams, frame transforms, privacy, stale handles, controls and reconnection. Run `.venv/bin/python tests/live.py` on a parked single-player aircraft for the real plugin test. It briefly moves the roll axis and takes a screenshot. Build a Python wheel with `uv build --wheel python`.

The bootstrap script verifies upstream release hashes. kRPC and Google.Protobuf remain third-party dependencies under their respective licenses. This project is independent of Jundroo and the kRPC maintainers. No game files are included.


## Terrain sampling

Use `sp.world` for map queries during a flight. Coordinates are absolute X and Z in metres. Heights are relative to sea level. The methods follow [kRPC’s terrain API](https://github.com/krpc/krpc/blob/v0.8.0/service/SpaceCenter/src/Services/CelestialBody.cs) with planar coordinates.

```python
x, y, z = plane.position
world = sp.world
print(world.surface_height(x, z), world.surface_normal(x, z))
print(world.bedrock_height(x, z), world.bedrock_normal(x, z))
points = world.terrain_grid(x, z, 500, 11)
```

The grid spans 500 metres with 11 points per side in this example. Rows advance along +Z and columns along +X. Choose 2–33 points per side. Normals use samples 4 m either side of the point. Unknown heights and normals return NaN. Open ocean can have a known surface and no available seabed.

`flight.elevation` is the terrain height under the aircraft, negative for mapped seabed. `flight.surface_altitude` and `flight.bedrock_altitude` give clearance above the surface and terrain respectively.

Read `flight.terrain_profile` and `flight.sample.terrain_profile`. The first point is below the aircraft. Then come seven groups of three points, 50, 100, 200, 400, 800, 1600 and 3200 metres ahead along horizontal velocity. Each group is left, centre, right. The side samples are half the forward distance away from the centreline. Below 1 m/s horizontal speed, sampling uses the nose direction, falling back to +Z when vertical.

Each point is [world X, surface elevation above sea level, world Z] in metres. Water is zero. A height of −1 means the game returned no surface. Treat missing samples as unknown. The profile uses terrain tiles, structure colliders and the water surface. They can miss obstacles between points. Subtract elevation from your current altitude above sea level for level-flight clearance. Account for descent and turning when estimating future clearance.


## Releases

Push a version tag matching the Python package version, such as `v0.1.0`. GitHub Actions runs the protocol tests on Python 3.10 and 3.14, builds the connector wheel and source ZIP, and publishes them with checksums. Hosted CI has no access to SimplePlanes 2.

To add the plugin, check out the same tag on a machine with the game installed, run `./package-plugin.sh`, and verify the installed build with `tests/live.py`. Upload the plugin ZIP and its checksum with `gh release upload "$(git describe --tags --exact-match)" dist/*-plugin.zip dist/*-plugin.zip.sha256`. The packager includes only the plugin, its XML documentation, installer, connector wheel, example and supporting text files.

## License

sp2RPC is licensed under the [MIT + NO CLAUDE License (MITNC-1.0)](LICENSE). This license covers the original sp2RPC code and documentation. The game, [kRPC](https://github.com/krpc/krpc/blob/v0.8.0/LICENSE) and other dependencies retain their own terms.
