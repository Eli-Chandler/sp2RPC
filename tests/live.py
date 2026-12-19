"""With a stationary plane in single-player, test ownership, frames and release."""

import math
import time

import krpc


def wait_for(read, timeout=15):
    deadline = time.monotonic() + timeout
    while time.monotonic() < deadline:
        value = read()
        if value:
            return value
        time.sleep(0.08)
    raise TimeoutError("No expected response from the active aircraft")


with krpc.connect(name="observer") as observer:
    view = wait_for(lambda: observer.simple_planes.active_aircraft, 60)
    assert view.speed < 2, "Park the test plane first"
    with krpc.connect(name="pilot") as pilot:
        sp = pilot.simple_planes
        a = wait_for(lambda: sp.active_aircraft)
        control = a.control
        initial = view.control.roll
        assert abs(initial) < 0.1
        with pilot.add_stream(getattr, a.flight(), "sample") as stream:
            start = stream().time
            wait_for(lambda: stream().time > start)
            assert math.isfinite(stream().surface_altitude)
        assert sp.screenshot().startswith(b"\x89PNG")
        control.roll = 0.34
        wait_for(lambda: abs(view.control.roll - 0.34) < 0.01)
        try:
            view.control.roll = 0.5
        except RuntimeError as exc:
            assert "Another client" in str(exc)
        else:
            raise AssertionError("Two clients can write controls concurrently")
    wait_for(lambda: abs(view.control.roll - initial) < 0.01)
    view.control.roll = -0.25
    wait_for(lambda: abs(view.control.roll + 0.25) < 0.01)
    view.control.release()
    wait_for(lambda: abs(view.control.roll - initial) < 0.01)
    print(
        "Stream, screenshot, writer exclusion, disconnect and explicit release passed"
    )
