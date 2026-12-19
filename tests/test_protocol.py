"""Exercise the live kRPC protocol against a deterministic flight fixture."""

import socket
import subprocess
import time
import unittest
from pathlib import Path

import krpc
import sp2rpc

ROOT = Path(__file__).resolve().parents[1]


class Protocol(unittest.TestCase):
    def test_contract(self):
        with socket.socket() as sock:
            sock.bind(("127.0.0.1", 0))
            port = sock.getsockname()[1]
        process = subprocess.Popen(
            ["dotnet", ROOT / ".local/publish/SimplePlanesRpc.dll", str(port)],
            stdin=subprocess.PIPE,
            text=True,
            cwd=ROOT,
        )

        def change(event):
            print(event, file=process.stdin, flush=True)

        self.addCleanup(process.stdin.close)
        self.addCleanup(process.wait, 5)
        self.addCleanup(process.terminate)
        for _ in range(100):
            try:
                with socket.create_connection(("127.0.0.1", port), timeout=0.1):
                    break
            except OSError:
                if process.poll() is not None:
                    self.fail("Server failed to start")
                time.sleep(0.05)
        else:
            self.fail("Server never accepted a connection")
        with krpc.connect(port=port) as c:
            s = c.simple_planes
            for _ in range(60):
                if s.phase == "flight":
                    break
                time.sleep(0.03)
            a = s.active_aircraft
            f = a.flight()
            world = s.world
            self.assertEqual(f.elevation, 1)
            self.assertEqual(f.bedrock_altitude, 1)
            self.assertEqual(world.surface_height(1, 3), 0)
            self.assertEqual(world.bedrock_height(1, 3), -2)
            self.assertEqual(world.surface_normal(0, 10), (0, 1, 0))
            for value, sign in zip(world.bedrock_normal(0, 10), (-1, 1, 1)):
                self.assertAlmostEqual(value, sign / 3**0.5)
            self.assertEqual(
                list(world.terrain_grid(0, 0, 2, 2)),
                [(-1, 0, -1), (1, 2, -1), (-1, 0, 1), (1, 0, 1)],
            )
            with self.assertRaises(ValueError):
                world.terrain_grid(0, 0, 2, 34)
            control = a.control
            self.assertEqual(s.screenshot_from(30, 15, 40), b"image")
            s.request_screenshot(30, 15, 40)
            control.roll = 0.25
            self.assertEqual(control.roll, 0.25)
            for _ in range(50):
                if s.screenshot_ready:
                    break
                time.sleep(0.01)
            self.assertEqual(s.read_screenshot(), b"image")
            for pose in [(0, 91, 10), (0, 0, 0), (float("nan"), 0, 1)]:
                for capture in (s.screenshot_from, s.request_screenshot):
                    with self.assertRaisesRegex(ValueError, "Invalid camera pose"):
                        capture(*pose)
            frames = s.ReferenceFrame
            self.assertEqual(
                a.transform_position((13, 2, 1), frames.world, frames.body), (0, 0, 10)
            )
            self.assertEqual(
                a.transform_direction((1, 2, 3), frames.body, frames.world), (3, 2, -1)
            )
            self.assertEqual(s.aircraft[1].angular_velocity(frames.body), (1, 2, 3))
            self.assertTrue(s.aircraft[1].shooting)
            self.assertEqual(s.aircraft[1].heading, 90)
            self.assertEqual(s.aircraft[1].velocity, (20, 0, 0))
            self.assertEqual(f.guns[0].muzzle_position, (4, 2, 1))
            self.assertEqual(f.guns[0].spread_velocity, 4)
            self.assertEqual(f.engine_rpm[5], 2000)
            self.assertTrue(f.engine_active[5] and f.propeller_connected[6])
            self.assertEqual(f.propeller_thrust[6], 2200)
            self.assertEqual(s.aircraft[1].launch, "rocket")
            self.assertTrue(f.incoming_missile)
            self.assertEqual(f.aerodynamics_model, "StandardV1")
            self.assertFalse(f.use_old_drag_calculation)
            self.assertEqual(f.drag_force, 300.5)
            self.assertEqual(tuple(f.terrain_profile[1]), (15, 75, 90))
            self.assertEqual(f.sample.terrain_profile[2][1], -1)
            self.assertEqual(f.warning, "Locked")
            self.assertEqual(f.part_damage, {3: 1})
            self.assertEqual(
                a.transform_position((13, 2, 1), frames.world, frames.horizon),
                (0, 0, 10),
            )
            self.assertEqual(a.angular_velocity(frames.body), (1, 2, 3))
            with c.add_stream(getattr, f, "sample") as samples:
                initial = samples()
                self.assertEqual(initial.true_air_speed, 10)
                self.assertEqual(initial.body_rates, (1, 2, 3))
                for _ in range(50):
                    if samples().time > initial.time:
                        break
                    time.sleep(0.01)
                self.assertGreater(samples().time, initial.time)
            other = s.aircraft[1]
            self.assertEqual(other.speed, 20)
            for read in (lambda: other.control, other.flight, lambda: other.damage):
                with self.assertRaisesRegex(RuntimeError, "Private"):
                    read()
            control.set_inputs(0.2, 0.3, -0.4, 0.8, True)
            self.assertEqual(
                (
                    control.pitch,
                    control.roll,
                    control.yaw,
                    control.throttle,
                    control.fire,
                ),
                (0.2, 0.3, -0.4, 0.8, True),
            )
            self.assertEqual(f.selected_weapon, "Missile")
            self.assertEqual(list(f.weapon_ammo), [1, 7])
            self.assertTrue(f.target_locked)
            self.assertEqual(f.missiles[0].seeker, "IRSeeker")
            self.assertFalse(f.missiles[0].fired)
            self.assertEqual(f.missiles[0].max_range, 1000)
            for prop in (
                "next_target",
                "previous_target",
                "cycle_targeting_mode",
                "next_weapon",
                "previous_weapon",
                "fire_weapon",
            ):
                setattr(control, prop, True)
                self.assertTrue(getattr(control, prop))
            control.pod_pitch = 0.25
            self.assertEqual(control.pod_pitch, 0.25)
            control.release()
            self.assertEqual(control.pod_pitch, 0)
            self.assertFalse(control.fire_weapon)
            control.roll = 0.3
            for value in (2.0, float("nan")):
                with self.assertRaises((ValueError, RuntimeError, IndexError)):
                    control.roll = value
            self.assertEqual(control.roll, 0.3)
            change("destroy")
            for _ in range(50):
                if not a.alive:
                    break
                time.sleep(0.02)
            with self.assertRaisesRegex(RuntimeError, "no longer alive"):
                control.roll = 0.4
            self.assertEqual(control.roll, 0.3)
            change("respawn")
            for _ in range(50):
                if s.active_aircraft.alive:
                    break
                time.sleep(0.02)
            with self.assertRaisesRegex(RuntimeError, "expired"):
                control.fire = True
            self.assertEqual(s.active_aircraft.flight().heading, 90)
            previous = s.active_aircraft
            change("switch")
            for _ in range(50):
                if s.active_aircraft.id == 1:
                    break
                time.sleep(0.02)
            self.assertEqual(s.active_aircraft.id, 1)
            with self.assertRaisesRegex(RuntimeError, "expired"):
                _ = previous.control
            with self.assertRaisesRegex(RuntimeError, "Private"):
                _ = s.aircraft[0].control
            self.assertIsNotNone(s.active_aircraft.control)
        with sp2rpc.connect(port=port) as c:
            self.assertTrue(c.simple_planes.active_aircraft.alive)
