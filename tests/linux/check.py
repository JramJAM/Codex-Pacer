# SPDX-FileCopyrightText: 2026 JramJAM
# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

"""Run on an isolated D-Bus session with a fictional CLI and no user profile."""
import json
import os
import re
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import time

ROOT = Path(__file__).resolve().parents[2] / "dist/linux/JAM Codex Pacer"
LAUNCHER = ROOT / "jam-codex-pacer"
CLI = """#!/usr/bin/python3
import json, os, sys, time
assert sys.argv[1:] == ['app-server']
for line in sys.stdin:
    request = json.loads(line)
    method = request['method']
    if method == 'initialized':
        continue
    assert method in ('initialize', 'account/rateLimits/read')
    while method != 'initialize' and os.path.exists(os.path.join(os.environ['HOME'], 'hold')):
        time.sleep(.05)
    used = 40 if os.path.exists(os.path.join(os.environ['HOME'], 'ahead')) else 55
    window = dict(usedPercent=used, windowDurationMins=10080, resetsAt=int(time.time())+4731*60)
    fixture = os.path.join(os.environ['HOME'], 'rollover-reading')
    if method != 'initialize' and os.path.exists(fixture):
        with open(os.path.join(os.environ['HOME'], 'reads'), 'a') as log:
            log.write('1')
        with open(fixture) as stream:
            window.update(json.load(stream))
    if method != 'initialize' and os.path.exists(os.path.join(os.environ['HOME'], 'offline')):
        print(json.dumps(dict(id=request['id'], error=dict(message='private diagnostic'))), flush=True)
        continue
    result = {} if method == 'initialize' else {'rateLimits': {'secondary': window}}
    print(json.dumps(dict(id=request['id'], result=result)), flush=True)
"""


def isolate():
    with tempfile.TemporaryDirectory(prefix="Pacer Linux Î© ") as folder:
        home = Path(folder)
        cli = home / "codex"
        cli.write_text(CLI)
        cli.chmod(0o700)
        env = dict(os.environ, HOME=folder, CODEX_HOME=str(home / ".codex"),
                   XDG_CONFIG_HOME=str(home / "config"), XDG_STATE_HOME=str(home / "state"),
                   XDG_CACHE_HOME=str(home / "cache"), XDG_DATA_HOME=str(home / "data"),
                   PATH=folder + os.pathsep + os.environ["PATH"])
        # A private accessibility bus must not compete with the desktop's socket.
        runtime = home / "runtime"
        runtime.mkdir(mode=0o700)
        if env.get("WAYLAND_DISPLAY") and env.get("XDG_RUNTIME_DIR"):
            env["WAYLAND_DISPLAY"] = str(Path(env["XDG_RUNTIME_DIR"]) / env["WAYLAND_DISPLAY"])
        env["XDG_RUNTIME_DIR"] = str(runtime)
        subprocess.run(["dbus-run-session", "--", sys.executable, "-B", __file__, "isolated"],
                       check=True, env=env, timeout=180)


def check_signal_watcher():
    from types import ModuleType
    from unittest.mock import patch
    from pacer import GLib, signal_watcher

    unix = ModuleType("gi.repository.GLibUnix")
    with patch.dict(sys.modules, {unix.__name__: unix}), patch("gi.require_version") as require, \
            patch.object(GLib, "unix_signal_add", create=True) as legacy:
        assert signal_watcher() is legacy
        unix.signal_add = object()
        assert signal_watcher() is unix.signal_add
        require.side_effect = ValueError("Namespace GLibUnix not available")
        assert signal_watcher() is legacy


def check_tray_tip(tray, hint):
    from integration import GLib, ITEM, PATH, TITLE
    daily, weekly, forecast = hint.splitlines()
    assert daily.startswith("Daily Allowance") and weekly.startswith("Weekly Pace") and forecast
    assert TITLE not in hint and "private diagnostic" not in hint
    tip = tray._get(None, None, PATH, ITEM, "ToolTip").unpack()
    assert tip[2:] == (TITLE, GLib.markup_escape_text(hint))
    if tray.icon is not None:
        assert tray.icon.get_property("tooltip-text") == TITLE + "\n" + hint
    return forecast


def check_tray_startup():
    from integration import Tray, Gtk, ITEM, PATH
    from allowance import SettingsButton
    from unittest.mock import Mock
    app = Mock(updating=True, widget=Gtk.Window())
    app.full.points = Gtk.CheckButton(label="Show points on tray icon")
    app.full.settings = SettingsButton(app.full, app)
    tray = Tray(app)
    try:
        check_tray_tip(tray, "Daily Allowance · Checking…\nWeekly Pace · Checking…\nForecast unavailable")
        tray.registered = True
        tray.bus = Mock()
        app.full.settings.lock.set_active(True)
        tray.update_settings()
        app.set_locked.assert_not_called()
        changed = tray.bus.emit_signal.call_args.args
        assert changed[1:4] == ("/Menu", "com.canonical.dbusmenu", "ItemsPropertiesUpdated")
        assert changed[4].unpack() == ([(tray.lock_id, {"toggle-state": 1})], [])
        hint = "Daily Allowance <0.1 pts left\nWeekly Pace −<0.1 pts\nExpected depletion Mon 11:43, <1m before reset"
        tray.update("?", hint, True)
        check_tray_tip(tray, hint)
        tray.bus.emit_signal.assert_any_call(None, PATH, ITEM, "NewToolTip", None)
        tray.update("?", hint, False)
        check_tray_tip(tray, hint)
    finally:
        tray.close()
        app.full.points.destroy()
        app.full.settings.destroy()
        app.widget.destroy()


def check_close():
    sys.path.insert(0, str(ROOT / "app/Linux"))
    from pacer import Pacer, GLib
    from datetime import datetime, timedelta, timezone
    state = Path(os.environ["XDG_STATE_HOME"]) / "jam-codex-pacer"
    state.mkdir(parents=True, exist_ok=True)
    (state / "windows.json").write_text(json.dumps(dict(version=1, size=[2400, 1800], maximized=True)))
    now = datetime.now(timezone.utc)
    reset = (now + timedelta(minutes=4731)).strftime("%Y-%m-%dT%H:%M:%S.0000000+00:00")
    checked = (now - timedelta(minutes=5)).strftime("%Y-%m-%dT%H:%M:%S.0000000+00:00")
    (state / "budget.txt").write_text(f"1|46|{reset}|{checked}|46")
    hold = Path.home() / "hold"
    hold.touch()
    app = Pacer()
    samples = []

    def close_dashboard():
        if not app.ready or not app.full.get_mapped():
            return True
        samples.append((app.data["Checking"], app.data["Remaining"], app.full.card.status.get_text(),
                        app.full.labels["Notice"].get_visible(), app.full.get_size().height,
                        app.full.get_preferred_size()[0].height))
        if len(samples) == 4:
            hold.unlink()
        if len(samples) < 4 or any(sample[0] for sample in samples[-3:]):
            return True
        app.tray.available = True
        app.full.close()
        return False

    GLib.timeout_add(100, close_dashboard)
    assert app.run([str(LAUNCHER)]) == 0
    assert app.closing and app.engine.returncode == 0
    assert app.place.path.is_file()
    checking, fresh = samples[3], samples[-1]
    assert checking[0] and checking[1] == 46 and checking[2].startswith("Checking Codex")
    assert not fresh[0] and fresh[1] == 45 and fresh[2].startswith("Updated ")
    assert not any(sample[3] for sample in samples)
    assert checking[4] == fresh[4] < 1800, samples
    assert not app.full.is_maximized() and not app.full.get_resizable()
    assert not json.loads(app.place.path.read_text())["maximized"]
    assert checking[5] == fresh[5], samples


def check_x11_above(window, enabled):
    # GTK's cached ABOVE bit can reflect the last map rather than a live change.
    # Query the window manager directly on a supporting X11 test desktop.
    if os.environ.get("PACER_TEST_X11_ABOVE") == "1":
        from gi.repository import GdkX11
        assert isinstance(window.get_window(), GdkX11.X11Window)
        xid = window.get_window().get_xid()
        # A mapped GTK window may still be waiting for its first window-manager update.
        window.get_display().sync()
        deadline = time.monotonic() + 1
        while True:
            state = subprocess.check_output(["xprop", "-id", str(xid), "_NET_WM_STATE"], text=True, timeout=3)
            if "_NET_WM_STATE(ATOM)" in state and ("_NET_WM_STATE_ABOVE" in state) == enabled:
                break
            assert time.monotonic() < deadline, state
            time.sleep(.05)
        print("Verified X11 above:", enabled, flush=True)


def check_input_shape(window, locked):
    if os.environ.get("PACER_TEST_X11_INPUT") == "1":
        from Xlib import display
        from Xlib.ext import shape
        window.get_display().sync()
        connection = display.Display()
        try:
            card = connection.create_resource_object("window", window.get_window().get_xid())
            outline = card.shape_get_rectangles(shape.SK.Bounding).rectangles
            assert outline
            if window.mini:
                top = min(outline, key=lambda rect: rect.y)
                assert top.x > window.get_size().width // 4
            assert bool(card.shape_get_rectangles(shape.SK.Input).rectangles) != locked
        finally:
            connection.close()


def shift_click(button):
    from pacer import Gdk, Gtk
    from unittest.mock import patch
    with patch.object(Gtk, "get_current_event_state", return_value=(True, Gdk.ModifierType.SHIFT_MASK)):
        button.clicked()


def check_compact_restart(mini):
    sys.path.insert(0, str(ROOT / "app/Linux"))
    from pacer import Pacer, GLib, Gtk, Dashboard, Widget
    from unittest.mock import patch
    app = Pacer()
    requests = []

    def keep_above(window, enabled):
        requests.append((window, enabled, window.get_visible()))
        Gtk.Window.set_keep_above(window, enabled)

    checked = False

    def wait_for_card():
        if not app.ready or not app.window.get_mapped():
            return True
        # GDK queues the native shape until paint. Query X11 only after
        # the mapped card has presented a frame, even on a fast startup.
        app.widget.connect_after("draw", after_draw)
        app.widget.queue_draw()
        return False

    def after_draw(window, ctx):
        window.disconnect_by_func(after_draw)
        GLib.idle_add(finish)

    def finish():
        nonlocal checked
        try:
            check_x11_above(app.window, True)
            assert app.widget.locked and app.full.settings.lock.get_active() and app.tray.lock.get_active()
            assert app.window is app.widget and not app.widget.get_accept_focus()
            assert app.widget.mini == app.place.mini == mini
            assert app.widget.details.get_mapped() != mini and not app.widget.back.get_visible()
            check_input_shape(app.widget, True)
            assert {k for k, t in app.style.themes.items() if t["Personal"]} == {
                "sample-3", "sample-4", "sample-5", "sample-6"}
            assert any(not t["Personal"] for t in app.style.themes.values())
            assert app.style.current == "system"
            assert app.full.settings.opacity.scale.get_value() == 75
            assert app.data["WeeklyRingRange"] == 20
            assert app.full.settings.weekly_range.entry.get_text() == "20"
            assert app.tray.weekly_range.get_submenu().scale.get_value() == 20
            expected = .75 if app.widget.is_composited() else 1
            print("GTK restart", "Mini" if mini else "Compact", "opacity", expected, flush=True)
            assert abs(Gtk.Widget.get_opacity(app.widget) - expected) < .005
            if not mini:
                # Save a primary Mini window for a second clean launch.
                app.show_dashboard()
                shift_click(app.full.mini)
            checked = True
        finally:
            app.quit()
        return False

    GLib.timeout_add(120, wait_for_card)
    with patch.object(Dashboard, "set_keep_above", keep_above), patch.object(Widget, "set_keep_above", keep_above):
        assert app.run([str(LAUNCHER)]) == 0
    assert checked and app.place.compact and app.data["AlwaysOnTop"] and app.full.settings.topmost.get_active()
    assert (app.full, True, False) in requests and (app.widget, True, False) in requests


def check_independent():
    """Exercise the two-window session with its own settings and real GTK windows."""
    sys.path.insert(0, str(ROOT / "app/Linux"))
    from pacer import Pacer, Gdk, GLib
    from placement import Placement
    from types import SimpleNamespace

    app = Pacer()
    state = Path(os.environ["XDG_STATE_HOME"]) / "jam-codex-pacer"
    errors = []

    def launch(*args):
        with subprocess.Popen([str(LAUNCHER), *args]) as proc:
            deadline = time.monotonic() + 6
            while proc.poll() is None:
                assert time.monotonic() < deadline
                yield
            assert proc.returncode == 0

    def workflow():
        while not app.ready or app.data["Checking"]:
            yield
        full, card = app.full, app.widget
        button = full.compact
        assert full.get_mapped() and not card.get_visible()
        for control in (full.mini, button):
            hint = control.get_tooltip_text()
            assert "opens alongside" in hint and "Shift-click or press Shift+Enter to replace" in hint
            assert control.get_accessible().get_description() == hint
        shift = Gdk.ModifierType.SHIFT_MASK
        escape = SimpleNamespace(keyval=Gdk.KEY_Escape, state=0)

        def header():
            return [(item.translate_coordinates(full, 0, 0), item.get_allocated_width(),
                     item.get_allocated_height()) for item in (full, full.heading, full.mini, button, full.refresh)]

        def both():
            # GTK can still have a newly created one-pixel mnemonic label
            # when the compositor hasn't requested the next frame yet.
            full.check_resize()
            assert app.independent and not app.place.compact and app.window is full
            assert full.get_mapped() and card.get_mapped()
            assert len(app.get_windows()) == 2 and app.widget is card
            assert button.get_child().get_text() == "Close Compact"
            assert button.get_tooltip_text() == button.get_accessible().get_name() == "Close Compact Window"
            assert button.get_child().get_layout().get_pixel_size().width <= button.get_child().get_allocated_width()

        yield
        initial = header()
        button.clicked()
        yield
        yield
        both()
        assert header() == initial and not card.get_focus_on_map()
        if "X11" in type(card.get_display()).__name__:
            frame = full.get_window().get_frame_extents()
            x, y = card.get_position()
            area = card.get_display().get_monitor_at_window(full.get_window()).get_workarea()
            if area.width > frame.width + 2 * card.get_size().width + 32:
                assert x >= frame.x + frame.width or x + card.get_size().width <= frame.x
            card.move(area.x + 12, area.y + 14)
            yield
        position = card.get_position()
        card.switch.clicked()
        yield
        assert app.data["Weekly"] and full.weekly.get_active()
        assert full.card.left.get_text() == card.card.left.get_text()
        assert card.card.goal.get_text().replace("\u00a0", " ") == full.card.goal.get_text()
        full.daily.set_active(True)
        yield
        assert not app.data["Weekly"] and full.card.left.get_text() == card.card.left.get_text()
        app.tray.available = True
        full.hide_button.clicked()
        assert not full.get_visible() and card.get_mapped()
        marker = Path.home() / "ahead"
        marker.touch()
        app.refresh()
        while "refresh" in app.pending or app.data["Checking"]:
            yield
        marker.unlink()
        assert app.data["Remaining"] == 60 and card.card.left.get_text() == app.data["Texts"]["Left"]
        assert not full.get_visible() and card.get_mapped()
        yield from launch("--tray")
        assert not full.get_visible()
        yield from launch()
        both()
        for restore in (app.show_dashboard, app.tray.menu.get_children()[0].activate):
            assert app.key(full, escape)
            yield
            assert not full.get_visible() and card.get_mapped()
            restore()
            yield
            both()
            assert card.get_position() == position
        app.tray.available = False
        full.hide_button.clicked()
        yield
        assert card.get_mapped() and not card.get_window().get_state() & Gdk.WindowState.ICONIFIED
        app.show()
        yield
        both()
        assert not full.get_window().get_state() & Gdk.WindowState.ICONIFIED
        for locked in (True, False):
            full.settings.lock.clicked()
            while "lock" in app.pending or "unlock" in app.pending:
                yield
            yield
            assert card.locked == locked and full.get_accept_focus()
            check_input_shape(card, locked)
            check_x11_above(card, locked)
            check_x11_above(full, False)
            app.show()
            yield
            both()
            assert card.get_position() == position
        app.save()
        saved = Placement(state)
        assert not saved.compact
        if "X11" in type(card.get_display()).__name__:
            assert tuple(saved.positions["widget"]) == position
        button.clicked()
        yield
        assert not app.independent and full.get_mapped() and not card.get_visible()
        assert header() == initial and button.get_child().get_text() == "Compact"
        assert full.mini.get_child().get_text() == "Mini" and "Shift" in full.mini.get_tooltip_text()
        full.mini.clicked()
        yield
        assert card.mini and card.get_mapped() and app.independent and not card.get_focus_on_map()
        assert full.mini.get_child().get_text() == "Close Mini" and header() == initial
        app.save()
        saved = Placement(state)
        assert not saved.compact and not saved.mini
        button.clicked()
        yield
        both()
        assert not card.mini and card.back.get_mapped() and card.details.get_mapped()
        full.mini.clicked()
        yield
        assert card.mini and card.get_mapped() and not card.back.get_mapped() and not card.details.get_mapped()
        full.mini.clicked()
        yield
        assert not app.independent and full.get_mapped() and not card.get_visible()
        for control in (full.mini, button):
            for keyboard in (False, True):
                if keyboard:
                    control.grab_focus()
                    key = SimpleNamespace(keyval=Gdk.KEY_Return, state=shift)
                    assert app.key(full, key) and app.key(full, key)  # Holding Enter opens only once.
                    assert app.release_compact_key(full, key)
                else:
                    shift_click(control)
                yield
                assert app.place.compact and not app.independent and not full.get_visible()
                assert card.get_mapped() and card.mini == app.place.mini == (control == full.mini)
                assert app.key(card, escape)
                yield
                assert full.get_mapped() and not card.get_visible() and not app.place.compact

        def close_shifted():
            shift_click(button)

        for close in (close_shifted, card.back.clicked, lambda: app.key(card, escape), card.close):
            button.clicked()
            yield
            both()
            app.tray.available = True
            if close != close_shifted:
                app.dismiss()
                assert not full.get_visible() and card.get_mapped()
            close()
            yield
            assert full.get_mapped() and not card.get_visible() and not app.independent
        shift_click(button)
        yield
        assert not full.get_visible() and card.get_mapped() and app.place.compact and card.get_focus_on_map()
        app.tray.available = False
        app.dismiss()
        yield from launch("--tray")
        assert app.place.compact and not full.get_visible()
        yield from launch()
        assert full.get_mapped() and not card.get_visible() and not app.place.compact
        shift_click(button)
        yield
        app.tray.menu.get_children()[0].activate()
        yield
        assert full.get_mapped() and not card.get_visible() and not app.place.compact
        full.settings.lock.clicked()
        while "lock" in app.pending:
            yield
        button.clicked()
        yield
        both()
        assert card.locked
        button.clicked()
        yield
        assert not app.independent and not card.get_visible() and full.get_mapped()
        button.clicked()
        yield
        both()
        full.close()

    steps = workflow()

    def advance():
        try:
            next(steps)
            return True
        except StopIteration:
            return False
        except Exception as exc:
            errors.append(exc)
            app.quit()
            return False

    GLib.timeout_add(120, advance)
    assert app.run([str(LAUNCHER)]) == 0
    if errors:
        raise errors[0]
    assert app.closing and app.engine.returncode == 0 and not Placement(state).compact
    print("Independent compact window and dashboard restore passed.", flush=True)


def run(install):
    assert {path.name for path in ROOT.iterdir()} == {"app", LAUNCHER.name}
    assert os.access(LAUNCHER, os.X_OK)
    assert (ROOT / "app/Linux/Pacer.Engine.dll").is_file()
    manual = ROOT / "app/README.md"
    guide = manual.read_text()
    assert "app/README.md" in guide
    repo = Path(__file__).resolve().parents[2]
    assert (manual.parent / "LICENSE").read_bytes() == (repo / "LICENSE").read_bytes()
    assert "[MIT License with Commons Clause v1.0](LICENSE)" in guide and "source-available" in guide
    source = (repo / "tools/source-url.txt").read_text().strip()
    assert "$Format:" not in guide
    if re.search(r"/[0-9a-f]{40}\.zip$", source):
        assert source in guide
    images = re.findall(r"docs/screenshots/[A-Za-z0-9_-]+\.png", guide)
    assert images and all((manual.parent / name).is_file() for name in images)
    # Exercise editable installed defaults only on a disposable copy, even
    # when running against an extracted package without a source tree.
    shutil.copytree(ROOT, install)
    jam = install / "app/assets/JAM Themes.json"
    original_jam = jam.read_bytes()
    sys.path.insert(0, str(install / "app/Linux"))
    from pacer import Pacer, Gdk, GLib, Gtk, ENGINE
    backend = type(Gdk.Display.get_default()).__name__
    print("GTK display:", backend, flush=True)
    requested = os.environ.get("GDK_BACKEND")
    if requested in ("x11", "wayland"):
        assert requested in backend.lower(), backend
    assert ENGINE == install / "app/Linux/Pacer.Engine.dll"
    from placement import OpacityPreference, Placement, clamp, corner_position
    from integration import ITEM, PATH, set_startup, startup_enabled
    from types import SimpleNamespace
    from unittest.mock import patch
    check_signal_watcher()
    check_tray_startup()
    sample = Path.home() / "opacity-tests"
    pref = OpacityPreference(sample)
    assert pref.percent == 100 and not pref.path.exists()
    pref.save(64)
    with patch("placement.os.replace", side_effect=PermissionError):
        pref.save(72)
    assert pref.warning and OpacityPreference(sample).percent == 64
    pref.path.write_text("49")
    invalid = OpacityPreference(sample)
    assert invalid.percent == 100 and invalid.damaged
    invalid.save(101)
    assert pref.path.read_text() == "49"
    invalid.save(84)
    assert next(sample.glob("*.damaged")).read_text() == "49"
    assert OpacityPreference(sample).percent == 84
    assert clamp(-8000, 5000, 320, 140, SimpleNamespace(
        x=0, y=0, width=800, height=600)) == (0, 460)
    area = SimpleNamespace(x=-1700, y=-820, width=1600, height=800)
    assert corner_position(area, 300, 150, "Bottom Right") == (-400, -170)
    assert corner_position(area, 1700, 810, "Bottom Right") == (-1700, -820)
    state = Path(os.environ["XDG_STATE_HOME"]) / "jam-codex-pacer"
    legacy = Path(os.environ["XDG_CONFIG_HOME"]) / "jam-codex-pacer" / "sleep.txt"
    legacy.parent.mkdir(parents=True, exist_ok=True)
    legacy.write_text("1|on|480|1380")
    # Retire legacy palettes without merging, deleting or applying them.
    old_themes = legacy.parent / "themes.json"
    old_themes.write_bytes((repo / "tests/themes.json").read_bytes())
    combined = legacy.parent / "color-themes.json"
    combined.write_bytes(old_themes.read_bytes())
    installed = legacy.parent / "User Themes.json"
    old_choice = legacy.parent / "appearance.txt"
    old_choice.write_text("theme:sample-1")
    # Run the GTK close request in a separate process so hiding fails by timeout.
    subprocess.run([sys.executable, "-B", __file__, "close"], check=True, timeout=12,
                   env=dict(os.environ, XDG_STATE_HOME=str(Path.home() / "close-state")))
    subprocess.run([sys.executable, "-B", __file__, "independent"], check=True, timeout=25,
                   env=dict(os.environ, XDG_STATE_HOME=str(Path.home() / "independent-state"),
                            XDG_CONFIG_HOME=str(Path.home() / "independent-config")))
    app = Pacer()
    errors = []

    def snapshot(name, window=None):
        path = os.environ.get("PACER_LINUX_IMAGES")
        if path:
            import cairo
            win = window or app.window
            win.check_resize()
            surface = cairo.ImageSurface(cairo.FORMAT_ARGB32, win.get_allocated_width(), win.get_allocated_height())
            win.draw(cairo.Context(surface))
            surface.write_to_png(str(Path(path) / (name + ".png")))

    def check_sample(sample, theme):
        import cairo
        width, height = sample.get_allocated_width(), sample.get_allocated_height()
        assert height == 140 and width > 100, (width, height)
        surface = cairo.ImageSurface(cairo.FORMAT_ARGB32, width, height)
        sample.draw(cairo.Context(surface))
        image = Gdk.pixbuf_get_from_surface(surface, 0, 0, width, height)
        pixels = image.get_pixels()
        for i, color in enumerate(theme["Swatches"]):
            offset = (height - 8) * image.get_rowstride() + int((i + .5) * width / 5) * 4
            assert pixels[offset:offset+3] == bytes.fromhex(color[1:]), (theme["Name"], i)
        # Probe the tabs, balance bar and ring of the candidate dashboard.
        scale = min(width / 288, 1)
        left = (width - 288 * scale) / 2
        for role, x, y in (("appBackground", 198, 10), ("selectedBackground", 20, 35),
                           ("secondaryAction", 160, 35), ("surface", 80, 56),
                           ("primaryAction", 132, 96), ("graphicAccent", 69, 79)):
            offset = int(y * scale) * image.get_rowstride() + int(left + x * scale) * 4
            assert pixels[offset:offset+3] == bytes.fromhex(theme["Roles"][role][1:]), (theme["Name"], role)

    def check_fade():
        from style import FADE_MS, FADE
        style = app.style
        assert FADE_MS == 200 and "transition-timing-function: ease-out" in FADE
        assert not style.fade_tick
        animations = style.settings.props.gtk_enable_animations
        try:
            style.settings.props.gtk_enable_animations = True
            style.begin_fade()
            tick = style.fade_tick
            assert tick
            assert style.fade_frame(style.toggle, SimpleNamespace(get_frame_time=lambda: 50000))
            assert style.fade_frame(style.toggle, SimpleNamespace(get_frame_time=lambda: 249999))
            style.begin_fade()
            assert style.fade_tick == tick and style.fade_start is None
            style.settings.props.gtk_enable_animations = False
            assert not style.fade_tick
            style.apply(style.current, animate=True)
            assert not style.fade_tick
            style.settings.props.gtk_enable_animations = True
            style.begin_fade()
            deadline = time.monotonic() + 3
            while style.fade_tick and time.monotonic() < deadline:
                yield
            assert not style.fade_tick
        finally:
            style.settings.props.gtk_enable_animations = animations

    def check_meter(card, name=None):
        import cairo
        import math
        meter = card.meter
        side = min(meter.get_allocated_width(), meter.get_allocated_height())
        assert side >= 100
        # Sample inside each stroke at 3x to avoid anti-aliased edge pixels.
        size = 3 * side
        tip = max(5, side / 22)
        original = card.fraction
        cases = {"positive": .25, "negative": -.25}
        if name:
            cases.update(zero=0, small=.000001, tiny_minus=-.000001, half=-.5, full=1, over=-1.5,
                         corner_positive=.875, corner_negative=-.125)
        try:
            for case, fraction in cases.items():
                surface = cairo.ImageSurface(cairo.FORMAT_ARGB32, size, size)
                ctx = cairo.Context(surface)
                ctx.scale(3, 3)
                card.fraction = fraction
                card.draw(meter, ctx)
                if name and os.environ.get("PACER_LINUX_IMAGES"):
                    surface.write_to_png(str(Path(os.environ["PACER_LINUX_IMAGES"]) / f"{name}-{case}.png"))
                image = Gdk.pixbuf_get_from_surface(surface, 0, 0, size, size)
                rgba = image.get_pixels()
                assert image.get_n_channels() == 4 and image.get_rowstride() == size * 4
                if not fraction:
                    assert max(rgba[3::4]) <= 65  # Only the translucent track.
                    continue
                angle = math.tau * max(-1, min(1, fraction))
                x = side / 2 + (side / 2 - tip - 1) * math.sin(angle)
                y = side / 2 - (side / 2 - tip - 1) * math.cos(angle)

                def pixel(dx, dy):
                    i = int((y + dy * tip) * 3) * size + int((x + dx * tip) * 3)
                    return rgba[i*4:i*4+4]

                ink, accent = pixel(0, 0), pixel(.4, .4)
                assert ink[3] == accent[3] == 255 and ink != accent, case
                assert pixel(.4, 0) == pixel(-.4, 0) == ink, case
                assert pixel(0, .4) == pixel(0, -.4) == (ink if fraction > 0 else accent), case
                assert not any(rgba[3:size*4:4] + rgba[-size*4+3::4] + rgba[3::size*4] + rgba[size*4-1::size*4])
        finally:
            card.fraction = original

    def check_weekly_range():
        gear = app.full.settings
        control = gear.weekly_range
        slider, entry = control.scale, control.entry
        tray = app.tray.weekly_range
        submenu = tray.get_submenu()
        path = legacy.parent / "weekly-ring-range.txt"
        assert app.data["WeeklyRingRange"] == 10 and not path.exists()
        assert slider.get_value() == 10 and entry.get_text() == "10"
        assert slider.get_adjustment() == submenu.scale.get_adjustment()
        assert slider.get_accessible().get_name() == entry.get_accessible().get_name() == "Weekly Ring Range (points)"
        assert app.data["Weekly"] and -.25 < app.data["Fraction"] < -.15
        points = app.full.card.left.get_text()
        gear.clicked()
        yield
        menu = gear.get_popover()
        gear.opacity.scale.grab_focus()
        for target in (slider, entry):
            menu.child_focus(Gtk.DirectionType.TAB_FORWARD)
            assert app.full.get_focus() == target and target.get_mapped()
        for invalid in ("", "0", "-1", "1.5", "101", "1000", "x"):
            entry.set_text(invalid)
            entry.emit("activate")
            assert entry.get_text() == "10" and "weekly-range" not in app.pending
        slider.emit("move-slider", Gtk.ScrollType.END)
        assert entry.get_text() == "100"
        slider.emit("move-slider", Gtk.ScrollType.START)
        assert entry.get_text() == "1"
        entry.set_text("20")
        assert slider.get_value() == 20 and submenu.entry.get_text() == "20"
        assert app.pending.count("weekly-range") == 3
        history = []
        handler = slider.connect("value-changed", lambda scale: history.append(scale.get_value()))
        yield
        slider.disconnect(handler)
        assert not history and menu.get_mapped() and path.read_text() == "20"
        assert -.125 < app.full.card.fraction < -.075 and app.full.card.left.get_text() == points
        menu.hide()
        app.full.daily.set_active(True)
        yield
        daily = app.full.card.fraction, app.full.card.left.get_text()
        panel("Event", "(isvu)", app.tray.ids[tray], "clicked", GLib.Variant("i", 0), 0)
        yield
        dialog = gear.range_dialog
        editor = dialog.get_content_area().get_children()[0]
        assert dialog.get_focus() == editor.scale and editor.entry.get_text() == "20"
        editor.entry.set_text("30")
        assert slider.get_value() == 30 and "(30)" in tray.get_label()
        yield
        assert app.data["WeeklyRingRange"] == 30 and not app.data["Weekly"]
        assert (app.full.card.fraction, app.full.card.left.get_text()) == daily
        dialog.response(Gtk.ResponseType.CLOSE)
        assert gear.range_dialog is None
        app.full.weekly.set_active(True)
        yield
        for mini in (False, True):
            (app.full.mini if mini else app.full.compact).clicked()
            yield
            assert app.independent and app.widget.mini == mini
            for value in (1, 20):
                submenu.scale.set_value(value)
                yield
                assert app.widget.card.fraction == app.full.card.fraction == app.data["Fraction"]
                assert app.widget.card.left.get_text() == app.full.card.left.get_text() == points
                assert app.data["Fraction"] == -1 if value == 1 else -.125 < app.data["Fraction"] < -.075
            app.select(False)
            yield

    def check_opacity():
        button = app.full.settings
        menu = button.get_popover()
        opacity = button.opacity
        slider = opacity.scale
        assert slider.get_can_focus() and slider.is_ancestor(menu) and not slider.get_mapped()
        assert slider.get_accessible().get_name() == "Mini and Compact opacity (percent)"
        caption = slider.list_mnemonic_labels()[0]
        assert caption.get_text() == "Mini and Compact opacity"
        adjustment = slider.get_adjustment()
        assert (adjustment.get_lower(), adjustment.get_upper(), slider.get_value()) == (50, 100, 100)
        assert not opacity.preference.path.exists()
        button.grab_focus()
        button.clicked()
        yield
        assert menu.get_mapped() and slider.get_mapped()
        # Wayland can defer the first allocation until the next frame.
        menu.check_resize()
        button.startup.grab_focus()
        menu.child_focus(Gtk.DirectionType.TAB_FORWARD)
        assert app.full.get_focus() == slider
        menu.child_focus(Gtk.DirectionType.TAB_BACKWARD)
        assert app.full.get_focus() == button.startup
        menu.child_focus(Gtk.DirectionType.TAB_FORWARD)
        assert app.full.get_focus() == slider
        assert opacity.value.get_text() == "100%"
        yield
        snapshot("settings", menu)
        w = app.widget
        with patch.object(w, "is_composited", return_value=True):
            for step, percent in ((Gtk.ScrollType.STEP_BACKWARD, 99), (Gtk.ScrollType.PAGE_BACKWARD, 94),
                                  (Gtk.ScrollType.START, 50), (Gtk.ScrollType.END, 100)):
                slider.emit("move-slider", step)
                assert abs(Gtk.Widget.get_opacity(w) - percent / 100) < .005
                assert Gtk.Widget.get_opacity(app.full) == 1 and menu.get_mapped()
                assert opacity.value.get_text() == f"{percent}%"
                assert f"{percent}%" in slider.get_accessible().get_description()
            slider.set_value(75)
        with patch.object(w, "is_composited", return_value=False):
            w.emit("composited-changed")
            assert Gtk.Widget.get_opacity(w) == 1 and "compositing" in slider.get_tooltip_text()
        w.emit("composited-changed")
        app.key(app.full, SimpleNamespace(keyval=Gdk.KEY_Escape))
        yield
        assert app.full.get_mapped() and app.full.get_focus() == button
        assert not slider.get_mapped() and opacity.preference.path.read_text() == "75"
        tray_slider = app.tray.opacity
        assert "75%" in tray_slider.get_label()
        panel("Event", "(isvu)", app.tray.ids[tray_slider], "clicked", GLib.Variant("i", 0), 0)
        yield
        control = opacity.dialog.get_focus()
        assert control.get_adjustment() == slider.get_adjustment()
        control.set_value(67)
        assert slider.get_value() == 67 and "67%" in tray_slider.get_label()
        opacity.dialog.response(Gtk.ResponseType.CLOSE)
        assert opacity.dialog is None and opacity.preference.path.read_text() == "67"
        slider.set_value(75)
        opacity.flush()

    def panel(method, signature, *args):
        reply = []
        app.tray._method(None, "panel", "/Menu", "com.canonical.dbusmenu", method,
                         GLib.Variant(signature, args), SimpleNamespace(return_value=reply.append))
        return reply[0].unpack() if reply[0] else None

    def check_tray_settings():
        tray, gear = app.tray, app.full.settings
        layout = panel("GetLayout", "(iias)", 0, -1, [])[1][2]
        labels = [props.get("label", "|") for _, props, _ in layout]
        assert labels == ["Open JAM Codex Pacer", "Refresh", "Show points on tray icon", "Mini/Compact Position", "|",
                          "Always on top", "Daily allowance time…", "Forecast refresh",
                          "Lock Mini and Compact", "Start at sign-in", "Mini and Compact opacity (100%)…",
                          "Weekly Ring Range (10)…", "|", "Quit"]
        points = app.full.points
        original = points.get_active()
        panel("Event", "(isvu)", layout[2][0], "clicked", GLib.Variant("i", 0), 0)
        while "points" in app.pending or "clock" in app.pending:
            yield
        assert points.get_active() == app.data["ShowPoints"] != original
        points.clicked()
        while "points" in app.pending or "clock" in app.pending:
            yield
        assert tray.controls[points].get_active() == app.data["ShowPoints"] == original
        intervals = layout[7][2]
        assert [(props["label"], props["toggle-type"], props["toggle-state"]) for _, props, _ in intervals] == [
            (f"{value} seconds", "radio", int(value == 60)) for value in (5, 15, 30, 60)]
        for choice, value in ((intervals[1], 15), (intervals[-1], 60)):
            panel("Event", "(isvu)", choice[0], "clicked", GLib.Variant("i", 0), 0)
            while "interval" in app.pending:
                yield
            assert app.data["ForecastSeconds"] == value
            assert gear.intervals[value].get_active() and tray.controls[gear.intervals[value]].get_active()
        for enabled in (True, False):
            tray.controls[gear.startup].activate()
            assert startup_enabled() == gear.startup.get_active() == enabled
            tray.controls[gear.topmost].activate()
            yield
            check_topmost(enabled)
        panel("Event", "(isvu)", tray.ids[tray.controls[gear.allowance]], "clicked", GLib.Variant("i", 0), 0)
        yield
        assert gear.picker.get_mapped()
        # Both editors can submit before the first engine reply. A new
        # draft must survive even when its earlier save succeeds.
        gear.custom.set_active(True)
        gear.entry.set_text("800")
        gear.picker.response(Gtk.ResponseType.OK)
        editor = tray.allowance
        editor.reset()
        editor.custom.set_active(True)
        editor.entry.set_text("900")
        editor.submit()
        editor.entry.set_text("1015")
        assert app.pending.count("allowance") == 2
        while "allowance" in app.pending:
            yield
        assert gear.picker is None and editor.save.get_sensitive()
        assert app.data["AllowanceTime"] == 540 and editor.entry.get_text() == "1015"
        editor.automatic.set_active(True)
        editor.submit()
        while "allowance" in app.pending:
            yield
        assert app.data["AllowanceTime"] is None

    def check_corner_menu():
        # Dispatch to the mapped GTK menus inside this process only. Direct
        # item.activate() skips the menu shell's normal auto-dismiss path.
        tray, card = app.tray, app.widget
        root, corners = tray.menu, tray.snap.get_submenu()
        items = corners.get_children()[:4] + corners.get_children()[5:6]

        def click(item=None, offset=8):
            if item is None:
                window, offset = root.get_window(), -12
            else:
                window = next(w for w in item.get_window().get_children() if w.get_user_data() == hash(item))
            _, x, y = window.get_origin()
            for kind in (Gdk.EventType.BUTTON_PRESS, Gdk.EventType.BUTTON_RELEASE):
                event = Gdk.Event.new(kind)
                event.window = window
                event.set_device(window.get_display().get_default_seat().get_pointer())
                event.button.button = 1
                event.time = (GLib.get_monotonic_time() // 1000) & 0xffffffff
                event.x, event.y = offset, 8 if item else offset
                event.x_root, event.y_root = x + event.x, y + event.y
                if kind == Gdk.EventType.BUTTON_RELEASE:
                    event.state = Gdk.ModifierType.BUTTON1_MASK
                Gtk.main_do_event(event)

        for outside in (True, False):
            tray._popup((120, 140))
            root.select_item(tray.snap)
            deadline = time.monotonic() + 2
            while not corners.get_mapped():
                assert time.monotonic() < deadline
                yield
            area = tray.area
            hidden = []
            signals = [(menu, menu.connect("unmap", hidden.append)) for menu in (root, corners)]
            try:
                with patch.object(app, "snap_compact", wraps=app.snap_compact) as snap:
                    for index, item in enumerate(items, 1):
                        corners.select_item(item)
                        if outside:
                            click(item)
                        else:
                            assert Gtk.bindings_activate(corners, Gdk.KEY_Return, 0)
                        yield
                        assert snap.call_count == index
                        if index <= 4:
                            assert snap.call_args.args[1] == item.get_label()
                            assert card.get_position() == corner_position(area, *card.get_size(), item.get_label())
                        else:
                            assert len(snap.call_args.args) == 1
                            assert card.get_position() == centered(area)
                        assert not card.get_focus_on_map()
                        assert root.get_mapped() and corners.get_mapped() and not hidden
            finally:
                for menu, handler in signals:
                    menu.disconnect(handler)
            if outside:
                click()
            else:
                assert Gtk.bindings_activate(corners, Gdk.KEY_Escape, 0)
            yield
            assert not root.get_mapped() and not corners.get_mapped()

        def open_submenu(item):
            item.get_parent().select_item(item)
            deadline = time.monotonic() + 2
            while not item.get_submenu().get_mapped():
                assert time.monotonic() < deadline
                yield

        def key(menu, keyval):
            event = Gdk.Event.new(Gdk.EventType.KEY_PRESS)
            event.window = menu.get_window()
            event.set_device(menu.get_display().get_default_seat().get_keyboard())
            event.keyval = keyval
            Gtk.main_do_event(event)

        gear = app.full.settings
        tray._popup((120, 140))
        area = tray.area
        hidden = []
        handler = root.connect("unmap", hidden.append)
        try:
            for source in (gear.topmost, gear.lock, gear.startup):
                item = tray.controls[source]
                root.select_item(item)
                click(item)
                yield
                assert root.get_mapped() and item.get_active() and source.get_active()
                assert Gtk.bindings_activate(root, Gdk.KEY_Return, 0)
                yield
                assert not item.get_active() and not source.get_active()
            yield from open_submenu(tray.controls[gear.forecast])
            for seconds in (15, 60):
                choice = tray.controls[gear.intervals[seconds]]
                choice.get_parent().select_item(choice)
                click(choice)
                yield
                assert choice.get_mapped() and choice.get_active() and app.data["ForecastSeconds"] == seconds
            yield from open_submenu(tray.opacity)
            slider = tray.opacity.get_submenu()
            click(slider.row, slider.row.get_allocated_width() - 8)
            yield
            assert slider.get_mapped() and gear.opacity.scale.get_value() == 100
            key(slider, Gdk.KEY_Left)
            yield
            assert slider.get_mapped() and gear.opacity.scale.get_value() == 99
            slider.scale.set_value(75)
            key(slider, Gdk.KEY_Return)
            assert slider.get_mapped()
            key(slider, Gdk.KEY_Tab)
            yield
            assert not slider.get_mapped() and root.get_mapped()
            yield from open_submenu(tray.weekly_range)
            weekly = tray.weekly_range.get_submenu()
            click(weekly.row, weekly.row.get_allocated_width() - 8)
            assert weekly.entry.get_text() == "100"
            key(weekly, Gdk.KEY_Left)
            assert gear.weekly_range.entry.get_text() == "99"
            key(weekly, Gdk.KEY_Tab)
            for digit in "20":
                key(weekly, ord(digit))
            key(weekly, Gdk.KEY_Return)
            yield
            assert weekly.get_mapped() and app.data["WeeklyRingRange"] == 20
            yield from open_submenu(tray.controls[gear.allowance])
            editor = tray.allowance
            assert gear.opacity.preference.path.read_text() == "75"
            click(editor.custom)
            yield
            assert editor.custom.get_active() and editor.get_selected_item() == editor.field
            for digit in "730":
                key(editor, ord(digit))
            assert editor.entry.get_text() == "730"
            key(editor, Gdk.KEY_Return)
            assert not editor.save.get_sensitive()
            yield
            assert editor.get_mapped() and app.data["AllowanceTime"] == 450
            editor.entry.set_text("2500")
            click(editor.save)
            assert editor.notice.get_visible()
            click(editor.cancel)
            assert editor.get_mapped() and editor.entry.get_text() == "7:30 AM"
            editor.entry.set_text("245pm")
            for part, index in zip(editor.parts, (11, 17, 0)):
                yield from open_submenu(part)
                choices = part.get_submenu()
                choice = choices.get_children()[index]
                choices.select_item(choice)
                click(choice)
                yield
                assert editor.get_mapped() and not choices.get_mapped()
            assert editor.entry.get_text() == "12:17 AM"
            click(editor.save)
            yield
            assert app.data["AllowanceTime"] == 17 and editor.get_mapped()
            click(editor.automatic)
            assert not editor.entry.get_sensitive()
            assert not any(item.is_sensitive() for item in editor.parts)
            click(editor.save)
            yield
            assert app.data["AllowanceTime"] is None and editor.get_mapped()
            yield from open_submenu(tray.snap)
            click(items[0])
            yield
            assert corners.get_mapped() and tray.area is area and not hidden
            assert card.get_position() == (area.x, area.y)
        finally:
            root.disconnect(handler)
        refresh = root.get_children()[1]
        root.select_item(refresh)
        click(refresh)
        yield
        assert not root.get_mapped()

    def centered(area):
        width, height = app.widget.get_size()
        return area.x + (area.width - width) // 2, area.y + (area.height - height) // 2

    def check_snap():
        tray, card, full = app.tray, app.widget, app.full
        settings = full.settings.position
        assert settings.get_label() == "Mini/Compact Position"
        assert settings.get_sensitive() == tray.x11
        submenu = tray.snap.get_submenu().get_children()[:4]
        index = tray.ids[tray.snap]
        children = panel("GetLayout", "(iias)", index, 1, [])[1][2]
        assert [props["label"] for _, props, _ in children[:4]] == [
            "Top Left", "Top Right", "Bottom Left", "Bottom Right"]
        assert children[4][1]["type"] == "separator"
        assert len(children[5:]) == full.get_display().get_n_monitors() > 0
        assert children[5][1]["label"].startswith("Monitor 1")
        assert tray.snap.get_sensitive() == tray.x11
        tray.snap.set_sensitive(False)
        with patch.object(app, "snap_compact") as move:
            panel("Event", "(isvu)", children[0][0], "clicked", GLib.Variant("i", 0), 0)
            move.assert_not_called()
        tray.update_settings()
        if not tray.x11:
            shift_click(app.full.compact)
            yield
            assert card.get_mapped() and not full.get_visible()
            tray._method(None, "panel", PATH, ITEM, "ContextMenu", GLib.Variant("(ii)", (0, 0)),
                         SimpleNamespace(return_value=lambda _: None))
            yield
            assert full.get_mapped() and not card.get_visible()
            assert full.settings.get_popover().get_mapped() and not tray.menu.get_mapped()
            full.settings.get_popover().hide()
            yield
            return
        # Simulate a monitor with panels on all four sides. Opening a submenu
        # or moving the pointer after the root opens must not change target.
        display = full.get_display()
        work = display.get_monitor_at_window(full.get_window()).get_workarea()
        area = SimpleNamespace(x=work.x + 32, y=work.y + 45, width=work.width - 76, height=work.height - 95)
        original = full.get_position()
        with patch.object(display, "get_monitor_at_point") as monitor, \
                patch.object(tray.menu, "popup_at_rect") as popup:
            tray._method(None, "panel", PATH, ITEM, "ContextMenu", GLib.Variant("(ii)", (-240, 80)),
                         SimpleNamespace(return_value=lambda _: None))
            scale = Gdk.get_default_root_window().get_scale_factor()
            monitor.assert_called_once_with(-240 // scale, 80 // scale)
            popup.assert_called_once()
        with patch.object(display, "get_monitor_at_point") as monitor:
            monitor.return_value.get_workarea.return_value = area
            panel("AboutToShow", "(i)", 0)
            monitor.return_value.get_workarea.return_value = work
            panel("Event", "(isvu)", 0, "opened", GLib.Variant("i", 0), 0)
            panel("AboutToShow", "(i)", index)
            panel("Event", "(isvu)", children[0][0], "clicked", GLib.Variant("i", 0), 0)
            monitor.assert_called_once()
        yield
        assert card.get_mapped() and app.independent and full.get_mapped()
        assert not card.mini
        assert card.get_position() == (area.x, area.y)
        # A different tray area must never override the existing card's monitor.
        tray.area = area
        for mini in (False, True):
            if mini:
                full.mini.clicked()
                yield
                yield from settle_card()
            for item in submenu + settings.get_popup().get_children()[:4]:
                item.activate()
                yield
                expected = corner_position(work, *card.get_size(), item.get_label())
                assert card.mini == mini and app.independent
                assert card.get_position() == expected and full.get_position() == original
                assert tuple(Placement(state).positions["widget"]) == expected
            for source in ("settings", "panel"):
                card.move(-9000, -8000)
                app.place.positions["widget"] = [-9000, -8000]
                if source == "settings":
                    settings.get_popup().get_children()[5].activate()
                else:
                    panel("Event", "(isvu)", children[5][0], "clicked", GLib.Variant("i", 0), 0)
                yield
                assert app.widget is card and card.mini == mini and app.independent
                assert card.get_position() == centered(work) == tuple(Placement(state).positions["widget"])
                assert full.get_position() == original
        # Duplicate and missing models, changed topology and delayed shell clicks.
        models = [SimpleNamespace(get_model=lambda name=name: name, get_workarea=lambda: area)
                  for name in ("Display", "Display", None)]
        with patch.object(display, "get_n_monitors", return_value=3), \
                patch.object(display, "get_monitor", side_effect=models.__getitem__):
            before = tray.revision
            assert panel("AboutToShow", "(i)", index) == (True,)
            revision, layout = panel("GetLayout", "(iias)", index, 1, [])
            assert revision > before
            labels = ["Monitor 1 — Display", "Monitor 2 — Display", "Monitor 3"]
            assert [props["label"] for _, props, _ in layout[2][5:]] == labels
            assert [item.get_label() for item in settings.get_popup().get_children()[5:]] == labels
            panel("Event", "(isvu)", layout[2][-1][0], "clicked", GLib.Variant("i", 0), 0)
        yield
        assert card.get_position() == centered(area)
        tray.refresh_monitors()
        with patch.object(app, "snap_compact") as move:
            panel("Event", "(isvu)", layout[2][-1][0], "clicked", GLib.Variant("i", 0), 0)
            move.assert_not_called()
        tray.available = True
        app.dismiss()
        submenu[0].activate()
        yield
        assert not full.get_visible() and card.get_mapped() and app.independent
        app.select(False)
        yield
        # Exercise the legacy GTK popup signal separately from D-Bus,
        # restoring even an intentionally overlapping card on a plain Compact click.
        with patch.object(display, "get_monitor_at_point") as monitor, \
                patch.object(tray.menu, "popup_at_pointer") as popup:
            monitor.return_value.get_workarea.return_value = SimpleNamespace(
                x=original[0], y=original[1], width=work.width, height=work.height)
            tray.icon.emit("popup-menu", 3, 0)
            popup.assert_called_once()
            submenu[0].activate()
            monitor.assert_called_once()
        yield
        assert card.get_position() == original
        app.select(False)
        full.compact.clicked()
        yield
        assert card.get_position() == original
        app.select(False)
        tray.area = area
        shift_click(full.compact)
        tray.lock.activate()
        yield
        app.dismiss()
        assert not card.get_visible()
        submenu[-1].activate()
        yield
        assert card.get_mapped() and card.locked and app.place.compact and not app.independent
        assert card.get_position() == corner_position(area, *card.get_size(), "Bottom Right")
        assert not full.get_visible()
        tray.lock.activate()
        yield
        app.dismiss()
        yield from check_corner_menu()
        assert app.place.compact and not app.independent and not full.get_visible()
        app.select(False)
        yield
        assert full.get_mapped() and not card.get_visible() and not card.locked

    def check_startup():
        button = app.full.settings
        menu = button.get_popover()
        item = button.startup
        assert menu.get_child().get_children()[:6] == [
            button.position, button.topmost, button.allowance, button.forecast, button.lock, item]
        assert menu.get_child().get_children()[-2:] == [button.opacity, button.weekly_range]
        assert isinstance(item, Gtk.CheckButton)
        assert button.get_accessible().get_name() == button.get_tooltip_text() == "Settings"

        def check_state(value):
            state = "Unavailable" if value is None else "On" if value else "Off"
            label = f"Start at sign-in ({state})"
            assert item.get_child().get_text() == item.get_accessible().get_name() == label
            assert item.get_active() == (value is True)
            assert item.get_sensitive() == (value is not None)
            assert item.get_inconsistent() == (value is None)
            tray_item = app.tray.controls[item]
            assert tray_item.get_active() == item.get_active()
            assert tray_item.get_sensitive() == item.get_sensitive()
            assert tray_item.get_inconsistent() == item.get_inconsistent()

        button.grab_focus()
        button.clicked()
        yield
        assert menu.get_mapped() and button.get_active()
        assert button.allowance.get_child().get_text() == "Daily allowance time…"
        check_state(False)
        item.grab_focus()
        assert app.full.get_focus() == item
        item.clicked()
        assert not menu.get_visible() and startup_enabled()
        check_state(True)
        button.clicked()
        check_state(True)
        with patch("pacer.set_startup", side_effect=PermissionError) as write:
            item.clicked()
            write.assert_called_once_with(False)
        assert startup_enabled() and app.startup_warning and app.full.labels["Notice"].get_visible()
        check_state(True)
        button.clicked()
        item.clicked()
        assert not startup_enabled() and not app.startup_warning
        check_state(False)

        # Reconcile outside changes without writing on menu open or replacing an unfamiliar entry.
        entry = legacy.parent.parent / "autostart/jam-codex-pacer.desktop"
        with patch("pacer.set_startup") as write:
            set_startup(True)
            button.clicked()
            check_state(True)
            menu.hide()
            entry.write_text("managed externally")
            button.clicked()
            check_state(None)
            assert app.startup_warning and button.allowance.get_sensitive()
            menu.hide()
            assert entry.read_text() == "managed externally"
            entry.unlink()
            button.clicked()
            check_state(False)
            menu.hide()
            assert not app.startup_warning
            write.assert_not_called()

    def check_intervals():
        button = app.full.settings
        menu = button.get_popover()
        submenu = button.forecast.get_popup()
        items = submenu.get_children()
        seconds = (5, 15, 30, 60)
        assert len(items) == len(seconds)
        for item, value in zip(items, seconds):
            assert isinstance(item, Gtk.RadioMenuItem) and item.get_use_underline()
            assert item.get_child().get_text() == item.get_accessible().get_name() == f"{value} seconds"
        assert button.forecast.get_use_underline()
        assert button.forecast.get_accessible().get_description() == button.forecast.get_tooltip_text()

        def selected(value):
            assert app.data["ForecastSeconds"] == value
            assert [s for s, item in zip(seconds, items) if item.get_active()] == [value]
            label = f"Forecast refresh ({value} seconds)"
            assert button.forecast.get_label().lstrip("_") == button.forecast.get_accessible().get_name() == label

        selected(60)
        for value, item in zip(seconds, items):
            button.grab_focus()
            button.clicked()
            button.forecast.grab_focus()
            button.forecast.clicked()
            # GTK can defer opening a submenu until the desktop's popup delay.
            deadline = time.monotonic() + 2
            while not submenu.get_mapped() and time.monotonic() < deadline:
                yield
            assert submenu.get_mapped()
            submenu.select_item(item)
            assert submenu.get_selected_item() == item
            submenu.activate_item(item, True)
            assert app.pending.count("interval") == 1
            while "interval" in app.pending:
                yield
            selected(value)
            assert not app.data["Checking"] and not menu.get_visible()
            assert 0 < app.data["TickDelay"] <= value * 1000
            if value == 5:
                assert app.data["TickDelay"] == 5000
                timer = app.timer
                deadline = time.monotonic() + 7
                while app.timer == timer or "tick" in app.pending:
                    assert time.monotonic() < deadline
                    yield
                assert not app.data["Checking"] and app.data["TickDelay"] == 5000
                result = subprocess.run(["mono", str(ENGINE), str(legacy.parent), str(Path.home() / "empty-state")],
                                        input='["full","tick"]\n', text=True, capture_output=True, check=True, timeout=5)
                assert json.loads(result.stdout.splitlines()[1])["ForecastSeconds"] == 5

    def check_topmost(enabled):
        item = app.full.settings.topmost
        label = "Always on top (On)" if enabled else "Always on top (Off)"
        assert isinstance(item, Gtk.CheckButton)
        assert item.get_child().get_text() == item.get_accessible().get_name() == label
        assert item.get_accessible().get_description() == item.get_tooltip_text()
        assert item.get_active() == app.data["AlwaysOnTop"] == enabled
        assert app.window.get_mapped()
        check_x11_above(app.window, enabled)

    def toggle_topmost(enabled):
        button = app.full.settings
        menu = button.get_popover()
        button.grab_focus()
        button.clicked()
        button.topmost.grab_focus()
        with patch.object(app.full, "set_keep_above", wraps=app.full.set_keep_above) as full, \
                patch.object(app.widget, "set_keep_above", wraps=app.widget.set_keep_above) as compact:
            button.topmost.clicked()
            yield
            while "topmost" in app.pending or "normal" in app.pending:
                yield
            full.assert_called_once_with(enabled)
            compact.assert_called_once_with(enabled)
        assert app.full.get_focus() == button and not app.widget.get_visible()
        assert not menu.get_visible() and not startup_enabled()
        yield
        check_topmost(enabled)

    def check_lock(locked):
        item = app.full.settings.lock
        label = "Lock Mini and Compact (On)" if locked else "Lock Mini and Compact (Off)"
        assert item.get_child().get_text() == item.get_accessible().get_name() == label
        assert item.get_active() == app.widget.locked == app.data["Locked"] == locked
        assert isinstance(app.tray.lock, Gtk.CheckMenuItem) and app.tray.lock.get_active() == locked
        reply = []
        app.tray._method(None, "panel", "/Menu", "com.canonical.dbusmenu", "GetLayout",
                         GLib.Variant("(iias)", (0, -1, [])), SimpleNamespace(return_value=reply.append))
        children = reply[0].unpack()[1][2]
        props = [attrs for _, attrs, _ in children if attrs.get("label") == "Lock Mini and Compact"]
        assert props == [{"label": "Lock Mini and Compact", "enabled": True,
                          "toggle-type": "checkmark", "toggle-state": int(locked)}]
        if app.place.compact:
            assert app.widget.get_mapped() and app.widget.back.get_visible() == (not locked and not app.widget.mini)
            assert app.widget.get_accept_focus() != locked and app.widget.switch.get_can_focus() != locked
            check_input_shape(app.widget, locked)
        check_x11_above(app.window, app.data["AlwaysOnTop"] or (app.place.compact and locked))

    def settle_card():
        # A remapped Wayland surface can keep its previous allocation until
        # the compositor acknowledges the new size.
        widget = app.widget
        deadline = time.monotonic() + 3
        while time.monotonic() < deadline:
            widget.check_resize()
            size = widget.get_preferred_size()[1]
            if widget.get_size() == (size.width, size.height):
                return
            yield

    def check_mini():
        w = app.widget
        shift_click(app.full.mini)
        yield
        yield from settle_card()
        saved = Placement(state)
        assert saved.compact and saved.mini and w.mini
        assert w.get_mapped() and not app.full.get_visible() and w.get_focus() == w.switch
        assert not w.back.get_visible() and not w.details.get_mapped()
        assert w.card.left.get_mapped() and w.card.unit.get_mapped()
        assert w.card.left.get_text() == app.data["Texts"]["Left"]
        assert w.card.unit.get_text() == app.data["Texts"]["Unit"]
        side = w.card.meter.get_allocated_width()
        assert w.get_size() == (side, side) and w.card.meter.translate_coordinates(w, 0, 0) == (0, 0)
        check_input_shape(w, False)
        check_meter(w.card)
        snapshot("mini-" + app.style.current)
        w.switch.set_state_flags(Gtk.StateFlags.PRELIGHT, False)
        yield
        assert w.get_size() == (side, side)
        w.switch.unset_state_flags(Gtk.StateFlags.PRELIGHT)
        if app.style.current == "system":
            assert abs(Gtk.Widget.get_opacity(w) - (.75 if w.is_composited() else 1)) < .005
            weekly = app.data["Weekly"]
            event = SimpleNamespace(button=1, type=Gdk.EventType.BUTTON_PRESS, x_root=20, y_root=30,
                                    state=Gdk.ModifierType.BUTTON1_MASK, time=1)
            with patch.object(w, "begin_move_drag") as move:
                w.press(w.switch, event)
                event.x_root += 80
                w.motion(w.switch, event)
                w.release(w.switch, event)
                move.assert_called_once()
            assert not {"daily", "weekly"}.intersection(app.pending)
            w.switch.clicked()
            yield
            assert app.data["Weekly"] != weekly and w.card.left.get_text() == app.data["Texts"]["Left"]
            assert app.key(w, SimpleNamespace(keyval=Gdk.KEY_Return))
            yield
            assert app.data["Weekly"] == weekly
            for locked in (True, False):
                app.tray.lock.activate()
                yield
                check_lock(locked)
        assert app.key(w, SimpleNamespace(keyval=Gdk.KEY_Escape))
        yield
        assert app.full.get_mapped() and not w.get_visible() and not Placement(state).mini

    def check_rollover():
        import math
        marker = Path.home() / "rollover-reading"
        reads = Path.home() / "reads"
        saved = legacy.parent / "rollover.txt"
        window, card = app.full, app.full.card
        toggle = card.rollover
        day_four = int(time.time()) + 5400 * 60

        def reading(remaining, reset):
            # Keep the reset identical for several readings of the same day.
            marker.write_text(json.dumps(dict(usedPercent=100 - remaining, resetsAt=reset)))
            app.refresh()
            while "refresh" in app.pending or app.data["Checking"]:
                yield
            yield

        def unavailable():
            assert not app.data["CanRollover"]
            assert not toggle.get_visible() and not toggle.get_mapped()
            assert not toggle.get_sensitive() and not toggle.get_active()
            assert not toggle.get_can_focus() and window.get_focus() != toggle

        unavailable()  # 45 points over four days.
        yield from reading(100, day_four)
        assert app.data["CanRollover"] and not app.data["Rollover"] and app.data["Target"] == 75
        assert not saved.exists()
        assert toggle.get_mapped() and toggle.get_accessible().get_name() == "Rollover Mode"
        assert toggle.get_can_focus() and toggle.get_sensitive() and not toggle.get_active()
        assert toggle.translate_coordinates(card.meter, 0, 0) == (0, 0)
        side = card.meter.get_allocated_width()
        corner = toggle.get_allocated_width()
        assert corner == toggle.get_allocated_height() and corner >= 17
        # Even at the closest angle (fraction .875 or -.125), the tip
        # stays inside this circle. The entire hit target is outside it.
        assert math.hypot(side / 2 - corner, side / 2 - corner) > side / 2
        controls = [window, card.box, card.meter, card.left, card.unit, card.status,
                    card.advice, card.goal, card.detail, window.heading, window.compact,
                    window.refresh, window.daily, window.weekly, window.settings,
                    window.track, window.hide_button]

        def geometry():
            return [(item.translate_coordinates(window, 0, 0), item.get_allocated_width(),
                     item.get_allocated_height()) for item in controls]

        def check_hint(*lines):
            hint = app.data["DailyHint"]
            assert window.daily.get_has_tooltip() and window.daily.get_tooltip_text() == hint
            assert window.daily.get_accessible().get_description() == hint
            assert window.daily_tip.get_child().get_text() == hint
            assert [" ".join(line.split()) for line in hint.splitlines()] == list(lines)

        standard = ("Equal share 25 pts", "Rollover 0 pts", "Stop at 75%")
        rollover = ("Base pace 14.3 pts", "Rollover 42.9 pts", "Stop at 42.9%")
        initial = geometry()
        check_hint(*standard)
        keyboard = window.get_focus_visible()
        window.set_focus_visible(True)
        window.daily.grab_focus()
        yield
        assert window.get_focus() == window.daily and geometry() == initial
        if window.is_active():
            tip = window.daily_tip
            assert tip.get_mapped() and not tip.get_modal() and not tip.get_can_focus()
            assert tip.get_window().get_pass_through()
            snapshot("daily-hint", tip)
        toggle.hide()
        yield
        assert geometry() == initial
        toggle.show()
        toggle.grab_focus()
        toggle.set_state_flags(Gtk.StateFlags.PRELIGHT, False)
        yield
        assert window.get_focus() == toggle and geometry() == initial
        assert not window.daily_tip.get_visible() and not window.daily_tip_timer
        toggle.unset_state_flags(Gtk.StateFlags.PRELIGHT)
        window.daily.grab_focus()
        toggle.clicked()
        while "rollover" in app.pending:
            yield
        yield
        assert not app.data["Weekly"] and app.data["Rollover"] and toggle.get_active()
        check_hint(*rollover)
        if window.daily.has_visible_focus():
            assert window.daily_tip.get_mapped()
        window.set_focus_visible(keyboard)
        toggle.grab_focus()
        assert "On" in toggle.get_tooltip_text() and card.left.get_text() == "57.1"
        assert card.advice.get_text() == "Stop at 42.9%" and app.data["TrayLabel"] == "57.1"
        assert not hasattr(app.widget.card, "rollover") and app.widget.card.left.get_text() == "57.1"
        assert geometry() == initial and card.advice.get_layout().get_line_count() == 1
        assert saved.read_text() == "on"
        snapshot("rollover")
        shift_click(window.compact)
        yield
        widget = app.widget
        yield from settle_card()
        assert widget.get_mapped() and widget.get_focus() == widget.switch
        assert widget.card.advice.get_text() == "Stop at 42.9%" and widget.card.left.get_text() == "57.1"
        assert widget.card.advice.get_layout().get_line_count() == 1
        compact_size = widget.get_size()
        ring_position = widget.card.meter.translate_coordinates(widget, 0, 0)
        snapshot("rollover-compact")
        assert reads.read_text() == "1"
        yield from reading(70, day_four)
        assert widget.card.left.get_text() == "27.1" and widget.card.advice.get_text() == "Stop at 42.9%"
        assert widget.card.meter.translate_coordinates(widget, 0, 0) == ring_position
        assert widget.card.advice.get_layout().get_line_count() == 1
        assert widget.card.advice.get_layout().get_pixel_size().width <= widget.card.advice.get_allocated_width()
        print("Compact rollover opening and after spending 30", compact_size, widget.get_size(), flush=True)
        widget.back.clicked()
        yield
        # Remaining/4 is now below pace, but the opening still qualifies.
        yield from reading(50, day_four)
        check_hint(*rollover)
        assert app.data["CanRollover"] and toggle.get_active() and card.left.get_text() == "7.1"
        assert widget.card.left.get_text() == "7.1" and app.data["TrayLabel"] == "7.1"
        toggle.grab_focus()
        offline = Path.home() / "offline"
        offline.touch()
        yield from reading(50, day_four)
        check_hint("Waiting for a current reading.")
        unavailable()
        assert app.data["Rollover"] and saved.read_text() == "on"
        offline.unlink()

        # Different reset timestamps start independent plans. Nine points
        # per day and exactly 100/7 both leave the saved preference dormant.
        for remaining, reset, left in ((36, day_four + 600, "9"),
                                       (100, int(time.time()) + 10080 * 60, "14.3")):
            yield from reading(remaining, reset)
            unavailable()
            assert app.data["Rollover"] and saved.read_text() == "on"
            assert card.left.get_text() == widget.card.left.get_text() == app.data["TrayLabel"] == left
        yield from reading(100, day_four)
        assert app.data["CanRollover"] and toggle.get_mapped() and toggle.get_can_focus()
        assert toggle.get_active() and card.left.get_text() == "57.1"
        window.weekly.set_active(True)
        while "weekly" in app.pending:
            yield
        unavailable()
        assert app.data["Weekly"] and app.data["Rollover"]
        check_hint(*rollover)
        window.daily.set_active(True)
        while "daily" in app.pending:
            yield
        yield
        assert toggle.get_mapped() and toggle.get_active() and card.left.get_text() == "57.1"
        before = reads.read_text()
        toggle.clicked()
        while "standard" in app.pending:
            yield
        yield
        assert not app.data["Rollover"] and card.left.get_text() == "25"
        check_hint(*standard)
        assert geometry() == initial and saved.read_text() == "off"
        shift_click(window.compact)
        yield
        yield from settle_card()
        assert widget.get_size() == compact_size and widget.card.left.get_text() == "25"
        widget.back.clicked()
        yield
        assert reads.read_text() == before
        marker.unlink()
        app.refresh()
        while "refresh" in app.pending or app.data["Checking"]:
            yield

    def check_lock_workflow():
        button, w, tray = app.full.settings, app.widget, app.tray
        check_lock(False)
        assert not (legacy.parent / "compact-lock.txt").exists()
        button.clicked()
        button.lock.grab_focus()
        assert app.full.get_focus() == button.lock
        button.lock.clicked()
        yield
        assert not button.get_popover().get_visible() and app.full.get_accept_focus()
        check_lock(True)
        assert (legacy.parent / "compact-lock.txt").read_text() == "on"
        shift_click(app.full.compact)
        yield
        check_lock(True)
        before = w.get_position()
        w.back.clicked()
        w.switch.clicked()
        event = SimpleNamespace(button=1, type=Gdk.EventType.BUTTON_PRESS, x_root=10, y_root=10,
                                state=Gdk.ModifierType.BUTTON1_MASK, time=1)
        with patch.object(w, "begin_move_drag") as move:
            w.press(w.switch, event)
            event.x_root += 80
            w.motion(w.switch, event)
            w.release(w.switch, event)
            move.assert_not_called()
        app.key(w, SimpleNamespace(keyval=Gdk.KEY_Escape))
        assert not w.start and not {"daily", "weekly"}.intersection(app.pending)
        ahead = Path.home() / "ahead"
        ahead.touch()
        app.refresh()
        while "refresh" in app.pending or app.data["Checking"]:
            yield
        assert app.data["Remaining"] == 60 and w.card.left.get_text() == app.data["Texts"]["Left"]
        assert not app.data["AlwaysOnTop"] and w.get_position() == before
        check_lock(True)
        snapshot("locked")
        tray.lock.activate()
        yield
        check_lock(False)
        assert w.get_position() == before and w.get_focus() == w.switch
        assert (legacy.parent / "compact-lock.txt").read_text() == "off"
        params = GLib.Variant("(isvu)", (tray.lock_id, "clicked", GLib.Variant("i", 0), 0))
        tray._method(None, "panel", "/Menu", "com.canonical.dbusmenu", "Event", params,
                     SimpleNamespace(return_value=lambda _: None))
        yield
        check_lock(True)
        tray.menu.get_children()[0].activate()
        yield
        assert app.full.get_mapped() and not w.get_visible()
        check_lock(True)
        button.clicked()
        button.lock.clicked()
        ahead.unlink()
        app.refresh()
        while "refresh" in app.pending or app.data["Checking"]:
            yield
        check_lock(False)

    def check_reset():
        from datetime import date, timedelta
        reset = app.full.reset

        def check_days(today):
            assert len(reset.date.get_children()) == 8
            for offset, button in enumerate(reset.days):
                day = today + timedelta(days=offset)
                assert reset.date.get_child_at(offset % 4, offset // 4) == button
                assert button.get_mapped() and button.get_can_focus()
                assert button.iso_date == day.isoformat()
                weekday = day.strftime("%a") if offset else "Today"
                assert button.get_label() == f"{weekday}\n{day:%b} {day.day}"
                assert day.strftime("%A, %B %d, %Y") in button.get_accessible().get_name()

        def selected():
            assert reset.day.get_text() == reset.parts[0]
            for button in reset.days:
                assert button.get_active() == (button.iso_date == reset.day.get_text())
            hour = reset.hour.get_active_text()
            minute = reset.minute.get_active_text()
            period = reset.period.get_active_text()
            assert reset.clock.get_text() == f"{hour}:{minute} {period}"
            hour24 = int(hour) % 12 + (12 if period == "PM" else 0)
            return f"{reset.day.get_text()} {hour24:02d}:{minute}"

        def blur(entry):
            # A headless GTK test window may not have real desktop focus.
            entry.emit("focus-out-event", Gdk.Event.new(Gdk.EventType.FOCUS_CHANGE))

        assert reset.get_mapped() and reset.get_child().get_text() == "Weekly reset"
        with patch.object(reset.menu, "popup_at_pointer") as popup:
            assert not reset.press(reset, SimpleNamespace(button=1))
            event = SimpleNamespace(button=3)
            assert reset.press(reset, event)
            popup.assert_called_once_with(event)
        action, = reset.menu.get_children()
        assert action.get_label() == "Set One-Time Reset"
        action.activate()
        yield
        assert reset.picker.get_modal()
        assert reset.picker.get_focus() == next((b for b in reset.days if b.get_active()), reset.day)
        assert reset.picker.get_widget_for_response(Gtk.ResponseType.REJECT) is None
        assert isinstance(reset.date, Gtk.Grid) and reset.date.get_mapped()
        check_days(date.today())
        assert reset.date.get_accessible().get_name() == "Reset date"
        assert [row[0] for row in reset.hour.get_model()] == [str(n) for n in range(1, 13)]
        assert [row[0] for row in reset.minute.get_model()] == [f"{n:02d}" for n in range(60)]
        assert [row[0] for row in reset.period.get_model()] == ["AM", "PM"]
        for combo in (reset.hour, reset.minute, reset.period):
            assert combo.get_accessible().get_name()
            combo.grab_focus()
            focus = reset.picker.get_focus()
            assert focus == combo or focus.is_ancestor(combo)
        assert selected() == app.data["ResetDefault"]
        reset.days[0].grab_focus()
        assert reset.picker.get_focus() == reset.days[0]
        reset.days[0].clicked()
        assert selected().startswith(date.today().isoformat())
        reset.days[0].clicked()
        assert reset.days[0].get_active()
        # Simulate midnight with no real clock changes or drafts submitted.
        with patch("allowance.date") as local:
            local.today.return_value = date(2028, 12, 29)
            reset.check_day()
            check_days(local.today())
            reset.days[7].clicked()
            assert selected().startswith("2029-01-05")
            reset.clock.set_text("9:")
            local.today.return_value += timedelta(days=1)
            reset.check_day()
            check_days(local.today())
            assert reset.days[6].get_active() and reset.clock.get_text() == "9:"
            local.today.return_value = date(2029, 3, 9)
            reset.check_day()
            check_days(local.today())
            assert not any(b.get_active() for b in reset.days)
            assert reset.day.get_text() == "2029-01-05"
        reset.check_day()
        check_days(date.today())
        reset.days[7].clicked()
        reset.clock.set_text("12am")
        blur(reset.clock)
        yield
        assert selected() == (date.today() + timedelta(days=7)).isoformat() + " 00:00"
        reset.hour.set_active(11)
        reset.minute.set_active(0)
        reset.period.set_active(0)
        assert reset.clock.get_text() == "12:00 AM" and selected().endswith(" 00:00")
        reset.period.set_active(1)
        assert reset.clock.get_text() == "12:00 PM" and selected().endswith(" 12:00")
        reset.minute.set_active(59)
        reset.period.set_active(0)
        assert reset.clock.get_text() == "12:59 AM" and selected().endswith(" 00:59")
        tomorrow = date.today() + timedelta(days=1)
        friday = date.today() + timedelta(days=(4 - date.today().weekday()) % 7 or 7)
        for entry in (reset.day, reset.clock):
            for draft, expected in (("tomorrow 4pm", "16:00"), ("915am", "09:15"),
                                    ("9am", "09:00"), ("245pm", "14:45"),
                                    ("09:00", "09:00"), ("14:45", "14:45"),
                                    ("tomorrow 23:59", "23:59"), ("00:00", "00:00"),
                                    ("12pm", "12:00"), ("12am", "00:00"),
                                    ("9:17 PM", "21:17"), ("1234", "12:34"), ("4pm", "16:00")):
                entry.set_text(draft)
                blur(entry)
                yield
                assert selected() == tomorrow.isoformat() + " " + expected
                if expected in ("09:00", "14:45"):
                    assert reset.clock.get_text() == ("9:00 AM" if expected == "09:00" else "2:45 PM")
            entry.set_text("next Friday")
            blur(entry)
            yield
            assert selected() == friday.isoformat() + " 16:00"

        # Partial edits must not change the other field. A late reply must
        # respect both a replacement draft and a newer picker selection.
        reset.day.set_text("2027")
        blur(reset.day)
        yield
        assert reset.day.get_text() == "2027" and reset.clock.get_text() == "4:00 PM" and reset.notice.get_visible()
        reset.day.set_text(tomorrow.isoformat())
        blur(reset.day)
        reset.clock.set_text("9")
        yield
        assert reset.clock.get_text() == "9" and reset.hour.get_active_text() == "4" and reset.period.get_active() == 1
        reset.clock.set_text("9:")
        blur(reset.clock)
        reset.clock.set_text("21:33")
        yield
        assert reset.clock.get_text() == "21:33" and not reset.notice.get_visible()
        blur(reset.clock)
        reset.minute.set_active(17)
        yield
        assert selected() == tomorrow.isoformat() + " 21:17"
        reset.clock.set_text("22:41")
        blur(reset.clock)
        reset.period.set_active(0)
        yield
        assert selected() == tomorrow.isoformat() + " 10:41"

        reset.clock.set_text("24:00")
        reset.picker.response(Gtk.ResponseType.OK)
        yield
        assert reset.notice.get_visible() and "reset" not in app.pending
        reset.day.set_text("tomorrow 4pm")
        blur(reset.day)
        yield
        assert reset.clock.get_text() == "24:00"
        reset.hour.set_active(0)
        yield
        assert selected() == tomorrow.isoformat() + " 13:00" and not reset.notice.get_visible()
        reset.clock.set_text("1234")
        reset.day.set_text((date.today() - timedelta(days=1)).isoformat())
        reset.picker.response(Gtk.ResponseType.OK)
        yield
        assert reset.notice.get_visible() and reset.picker.get_sensitive()
        assert "today or a later date" in reset.notice.get_text() and app.data["OneTimeReset"] is None
        # A past day fails during parsing. A past time today reaches the save check.
        reset.days[0].clicked()
        reset.clock.set_text("00:00")
        reset.picker.response(Gtk.ResponseType.OK)
        yield
        assert reset.notice.get_visible() and reset.picker.get_sensitive()
        assert app.data["OneTimeReset"] is None and app.data["ResetError"]

        normal = app.data["Texts"]["Reset"]
        for days, time in ((7, "21:17"), (8, "21:17"), (40, "21:17"), (1, "09:15")):
            day = date.today() + timedelta(days=days)
            if days == 7:
                reset.days[7].clicked()
                reset.hour.set_active(8)
                reset.minute.set_active(17)
                reset.period.set_active(1)
                assert selected() == day.isoformat() + " " + time
            elif days > 7:
                reset.day.set_text(day.isoformat())
                blur(reset.day)
                yield
                assert selected() == day.isoformat() + " " + time
                assert not any(b.get_active() for b in reset.days)
            else:
                # Save before the focus-out reply, after typing in both fields.
                reset.day.set_text("tomorrow 4pm")
                blur(reset.day)
                reset.clock.set_text("915am")
            expected = day.isoformat() + " " + time
            reset.picker.response(Gtk.ResponseType.OK)
            yield
            assert reset.picker is None and app.data["OneTimeReset"] == expected
            app.refresh()
            while "refresh" in app.pending or app.data["Checking"]:
                yield
            assert app.data["Remaining"] == 45 and app.data["OneTimeReset"] == expected
            assert app.full.labels["Reset"].get_text() != normal
            action.activate()
            assert selected() == expected
            if days > 7:
                assert reset.picker.get_focus() == reset.day
        reset.day.set_text((date.today() + timedelta(days=60)).isoformat())
        reset.clock.set_text("4pm")
        blur(reset.clock)
        reset.picker.response(Gtk.ResponseType.CANCEL)
        assert reset.picker is None and app.data["OneTimeReset"] == expected and "reset" not in app.pending
        action.activate()
        yield
        assert selected() == expected
        reset.day.set_text("invalid")
        blur(reset.day)
        reset.picker.get_widget_for_response(Gtk.ResponseType.REJECT).clicked()
        yield
        assert reset.picker is None and app.data["OneTimeReset"] is None
        assert app.full.labels["Reset"].get_text() != ""

    def check_allowance():
        from allowance import format_time, parse_time
        for text, minutes in (("0", 0), ("00", 0), ("2", 120), ("02", 120), (" 705 ", 425),
                              ("1430", 870), ("7:05", 425), ("23:59", 1439), ("0000", 0)):
            assert parse_time(text) == minutes, text
        for text in ("", "24", "24:00", "2400", "1260", "1:5", "2:", "0pm", "13am", "12:60pm",
                     "tomorrow 4pm", "today", "-1", "12345", "1 30", "２"):
            assert parse_time(text) is None, text

        button = app.full.settings
        assert app.data["AllowanceTime"] is None and button.get_visible()
        assert button.allowance.get_accessible().get_description() == button.allowance.get_tooltip_text() == "Automatic"
        palette = app.full.theme.palette
        assert button.get_allocated_width() == palette.get_allocated_width()
        assert button.get_allocated_height() == palette.get_allocated_height()
        assert button.translate_coordinates(palette, button.get_allocated_width(), 0) == (-6, 0)
        button.clicked()
        button.allowance.clicked()
        yield
        assert button.picker.get_modal() and button.automatic.get_active()
        assert not button.entry.is_sensitive()
        assert button.entry.get_text() == format_time(app.data["ResetMinute"])
        button.custom.set_active(True)
        assert button.entry.is_sensitive() and button.picker.get_focus() == button.entry
        assert button.entry.get_selection_bounds() == (0, len(button.entry.get_text()))
        assert [row[0] for row in button.hour.get_model()] == [str(n) for n in range(1, 13)]
        assert [row[0] for row in button.minute.get_model()] == [f"{n:02d}" for n in range(60)]
        assert [row[0] for row in button.period.get_model()] == ["AM", "PM"]
        for combo in (button.hour, button.minute, button.period):
            assert combo.get_mapped() and combo.is_sensitive() and combo.get_accessible().get_name()
        for text, expected in (("9am", "9:00 AM"), ("245pm", "2:45 PM"), ("915am", "9:15 AM"),
                               ("4pm", "4:00 PM"), ("09:00", "9:00 AM"), ("14:45", "2:45 PM"),
                               ("1430", "2:30 PM"), ("12 Am", "12:00 AM"), ("12pm", "12:00 PM")):
            button.entry.set_text(text)
            assert button.entry.get_text() == text
            button.entry.emit("focus-out-event", Gdk.Event.new(Gdk.EventType.FOCUS_CHANGE))
            assert button.entry.get_text() == expected
            assert expected == f"{button.hour.get_active_text()}:{button.minute.get_active_text()} {button.period.get_active_text()}"
        button.minute.set_active(17)
        button.period.set_active(0)
        assert button.entry.get_text() == "12:17 AM"
        button.period.set_active(1)
        assert button.entry.get_text() == "12:17 PM"
        button.entry.set_text("2359")
        button.picker.response(Gtk.ResponseType.CANCEL)
        assert button.picker is None and app.full.get_focus() == button
        assert "allowance" not in app.pending and app.data["AllowanceTime"] is None

        # Gtk.Entry emits activate on Enter and invokes the dialog's default response.
        for text, expected in (("2", 120), ("245pm", 885), ("1430", 870)):
            button.allowance.clicked()
            button.custom.set_active(True)
            assert button.entry.get_selection_bounds() == (0, len(button.entry.get_text()))
            button.entry.set_text(text)
            button.entry.emit("activate")
            for _ in range(10):
                yield
                if not button.picker:
                    break
            assert not button.picker and app.data["AllowanceTime"] == expected
            assert format_time(expected) == button.allowance.get_tooltip_text()
        button.allowance.clicked()
        assert button.entry.get_text() == "2:30 PM"
        button.entry.set_text("25:00")
        button.entry.emit("activate")
        for _ in range(4):
            yield
        assert button.picker and button.notice.get_visible() and button.picker.get_focus() == button.entry
        assert "allowance" not in app.pending and app.data["AllowanceTime"] == 870
        button.picker.response(Gtk.ResponseType.CANCEL)

        # Hold the next CLI reading so the UI must update from the saved choice alone.
        before = app.full.labels["Next"].get_text()
        minute = 37 if app.data["ResetMinute"] % 60 != 37 else 38
        hold = Path.home() / "hold"
        hold.touch()
        app.refresh()
        button.allowance.clicked()
        button.custom.set_active(True)
        button.entry.set_text(f"7:{minute}")
        button.automatic.set_active(True)
        assert button.entry.get_text() == format_time(app.data["ResetMinute"])
        button.custom.set_active(True)
        assert button.entry.get_text() == f"7:{minute}"
        button.hour.set_active(11)
        button.minute.set_active(0)
        button.period.set_active(1)
        assert button.entry.get_text() == "12:00 PM"
        button.period.set_active(0)
        assert button.entry.get_text() == "12:00 AM"
        button.hour.set_active(6)
        button.minute.set_active(minute)
        for _ in range(3):
            yield
        snapshot("allowance", button.picker)
        button.picker.response(Gtk.ResponseType.OK)
        while "allowance" in app.pending:
            yield
        value = 7 * 60 + minute
        assert button.picker is None and app.data["AllowanceTime"] == value
        assert app.data["Checking"] and app.full.labels["Next"].get_text() != before
        assert str(minute) in app.full.labels["Next"].get_text()
        hold.unlink()
        while app.data["Checking"]:
            yield
        # A new process with the same configuration but no usage history sees the same time.
        result = subprocess.run(["mono", str(ENGINE), str(legacy.parent), str(Path.home() / "empty-state")],
                                input='["full","tick"]\n', text=True, capture_output=True, check=True, timeout=5)
        restored = json.loads(result.stdout.splitlines()[1])
        assert restored["AllowanceTime"] == value and str(minute) in restored["Texts"]["Next"]
        button.allowance.clicked()
        assert button.custom.get_active() and button.entry.get_text() == f"7:{minute} AM"
        button.automatic.set_active(True)
        button.picker.response(Gtk.ResponseType.OK)
        while "allowance" in app.pending or app.data["Checking"]:
            yield
        assert app.data["AllowanceTime"] is None and button.allowance.get_tooltip_text() == "Automatic"
        assert app.full.labels["Next"].get_text() != restored["Texts"]["Next"]

    def check_license(dismiss):
        from integration import TITLE
        window = app.full
        layout = window.get_child()
        viewport = layout.get_child()
        viewer = window.license_view
        native = viewport.get_bin_window()
        compressed = native.get_event_compression()
        dx, dy = native.get_position()
        x, y = viewport.get_child().translate_coordinates(layout, 0, 0)
        assert x >= 8 or y >= 8
        # Check which mapped GDK window receives input in the blank corner.
        target = viewport.get_window()
        px, py = layout.translate_coordinates(viewport, 0, 0)
        while True:
            for child in target.get_children():
                left, top, width, height = child.get_geometry()
                if (child.is_visible() and not child.get_pass_through()
                        and left <= px < left + width and top <= py < top + height):
                    target = child
                    px, py = px - left, py - top
                    break
            else:
                break
        assert target == native and (px, py) == (-dx, -dy)
        assert viewer.click.get_widget() == layout
        assert not hasattr(app.widget, "license_view")
        size, focus = window.get_size(), window.get_focus()
        shift = Gdk.ModifierType.SHIFT_MASK
        held = shift | Gdk.ModifierType.BUTTON1_MASK
        press, motion, release = Gdk.EventType.BUTTON_PRESS, Gdk.EventType.MOTION_NOTIFY, Gdk.EventType.BUTTON_RELEASE
        seat = window.get_display().get_default_seat()

        def send(kind, x=6, y=6, state=None, button=1):
            event = Gdk.Event.new(kind)
            event.window = native
            event.set_device(seat.get_pointer())
            event.x, event.y = x - dx, y - dy
            event.state = (shift if kind == press else held) if state is None else state
            if kind != motion:
                event.button.button = button
            return viewer.click.handle_event(event)

        def interrupt(signal, kind):
            event = Gdk.Event.new(kind)
            event.window = window.get_window()
            event.set_device(seat.get_keyboard())
            if kind == Gdk.EventType.KEY_RELEASE:
                event.keyval = Gdk.KEY_Shift_L
            window.emit(signal, event)

        if dismiss == "close":
            for options in (dict(state=0), dict(state=shift | Gdk.ModifierType.CONTROL_MASK),
                            dict(state=shift | Gdk.ModifierType.MOD1_MASK), dict(button=3),
                            dict(x=-.01), dict(y=-.01), dict(x=8), dict(y=8)):
                send(press, **options)
                send(release)
                assert viewer.dialog is None
            for cancel in (lambda: send(release, x=8), lambda: send(release, state=0),
                           lambda: send(release, button=3), lambda: send(press, button=2),
                           lambda: send(motion, x=8), lambda: send(motion, state=0),
                           lambda: send(motion, state=held | Gdk.ModifierType.CONTROL_MASK),
                           lambda: viewport.emit("grab-notify", False),
                           lambda: interrupt("focus-out-event", Gdk.EventType.FOCUS_CHANGE),
                           lambda: interrupt("key-release-event", Gdk.EventType.KEY_RELEASE)):
                assert send(press)
                cancel()
                send(motion)
                send(release)
                assert viewer.dialog is None
            with patch.object(Gtk.Widget, "drag_check_threshold", return_value=True):
                assert send(press)
                send(motion, x=7)
            send(release)
            assert viewer.dialog is None and window.get_focus() == focus

        for edge in (0, 7.99):
            assert send(press, edge, edge)
            assert not native.get_event_compression()
            send(motion, edge, edge)
            # GTK can return False after the modal dialog takes the grab.
            assert viewer.start is not None
            send(release, edge, edge)
            assert viewer.start is None and viewer.dialog is not None
            assert native.get_event_compression() == compressed
            yield
            dialog = viewer.dialog
            assert dialog.get_mapped() and dialog.get_transient_for() == window
            assert dialog.get_modal() and dialog.get_resizable() and TITLE in dialog.get_title()
            assert "License" in dialog.get_title() and window.get_size() == size
            send(press)
            send(release)
            assert viewer.dialog is dialog
            box = dialog.get_content_area()
            scroll = next(child for child in box if isinstance(child, Gtk.ScrolledWindow))
            view = scroll.get_child()
            assert not view.get_editable() and view.get_wrap_mode() == Gtk.WrapMode.WORD_CHAR
            buf = view.get_buffer()
            assert buf.get_text(*buf.get_bounds(), True) == (repo / "LICENSE").read_text(encoding="utf-8")
            assert scroll.get_vadjustment().get_value() == 0
            buf.select_range(*buf.get_bounds())
            assert buf.get_has_selection()
            if dismiss == "escape":
                view.grab_focus()
                assert Gtk.bindings_activate(dialog, Gdk.KEY_Escape, 0)
            elif dismiss == "window":
                dialog.close()
            else:
                dialog.get_widget_for_response(Gtk.ResponseType.CLOSE).clicked()
            yield
            assert viewer.dialog is None and window.get_mapped()

    def check_theme_files():
        toolbar = app.full.theme
        saved = installed.read_bytes()
        jam.unlink()
        toolbar.palette.clicked()
        yield
        assert len(toolbar.choices) == 5 and not jam.exists()
        next(card for card in toolbar.choices if card.key == "sample-3").clicked()
        yield
        toolbar.picker.response(Gtk.ResponseType.CLOSE)
        jam.write_text("broken")
        toolbar.palette.clicked()
        yield
        assert app.style.current == "sample-3" and "JAM Themes.json" in toolbar.status.get_text()
        toolbar.picker.response(Gtk.ResponseType.CLOSE)
        # A replacement document can change a selected theme in place.
        new_default = dict(json.loads(saved)["themes"][0], id="new", name="New")
        jam.write_text(json.dumps({"themes": [new_default]}))
        toolbar.palette.clicked()
        yield
        assert app.style.current == "sample-3" and len(toolbar.choices) == 6
        next(card for card in toolbar.choices if card.key == "new").clicked()
        yield
        toolbar.picker.response(Gtk.ResponseType.CLOSE)
        new_default["name"] = "Revised"
        new_default["swatches"][new_default["roles"]["appBackground"]] = "#556677"
        jam.write_text(json.dumps({"themes": [new_default]}))
        toolbar.palette.clicked()
        yield
        assert app.style.current == "new" and app.style.roles["appBackground"] == "#556677"
        assert "Revised" in toolbar.toggle.get_tooltip_text()
        toolbar.manage.clicked()
        def confirm(parent, dialog):
            prompt.append(dialog.get_property("secondary-text"))
            return Gtk.ResponseType.OK

        prompt = []
        with patch.object(app.style, "run_modal", confirm):
            toolbar.manager.removals["new"].clicked()
        assert "JAM Themes.json" in prompt[0]
        yield
        assert app.style.current == "system" and installed.read_bytes() == saved
        assert json.loads(jam.read_bytes()) == {"Source": "https://github.com/JramJAM", "themes": []}
        toolbar.manager.response(Gtk.ResponseType.CLOSE)
        toolbar.picker.response(Gtk.ResponseType.CLOSE)
        jam.unlink()
        installed.unlink()
        toolbar.palette.clicked()
        yield
        assert [card.key for card in toolbar.choices] == ["system"]
        assert not jam.exists() and not installed.exists()
        toolbar.manage.clicked()
        toolbar.manager.submit("import-themes", str(old_themes))
        yield
        assert not jam.exists() and len(json.loads(installed.read_bytes())["themes"]) == 6
        toolbar.manager.response(Gtk.ResponseType.CLOSE)
        toolbar.picker.response(Gtk.ResponseType.CLOSE)
        installed.write_bytes(saved)
        jam.write_bytes(original_jam)
        toolbar.palette.clicked()
        yield
        assert any(not t["Personal"] for t in app.style.themes.values())
        toolbar.picker.response(Gtk.ResponseType.CLOSE)

    def workflow():
        while not app.ready or app.data["Checking"]:
            yield
        assert app.data["Remaining"] == 45, app.data["Texts"]["Notice"]
        assert app.full.get_mapped() and not app.place.compact
        assert 55000 <= app.data["TickDelay"] <= 60000
        assert "before reset" in check_tray_tip(app.tray, app.data["Hint"])
        yield
        snapshot("daily")
        check_meter(app.full.card, "dashboard-ring")
        yield from check_license("close")
        yield from check_reset()
        yield from check_rollover()
        sample = Path.home() / "new-state"
        placement = Placement(sample)
        placement.size = [510, 655]
        placement.positions["dashboard"] = [130, 85]
        placement.save()
        restored = Placement(sample)
        assert restored.size == placement.size and restored.positions == placement.positions
        main = app.full.get_child().get_child().get_child()
        assert [item for item in main if isinstance(item, Gtk.CheckButton)] == [app.full.points]
        yield from check_startup()
        yield from check_tray_settings()
        yield from check_intervals()
        check_topmost(False)
        yield from toggle_topmost(True)
        yield from toggle_topmost(False)
        yield from check_allowance()
        width = app.full.get_size().width

        def check_height():
            scroll = app.full.get_child()
            adjustment = scroll.get_vadjustment()
            area = app.full.get_display().get_monitor_at_window(app.full.get_window()).get_workarea()
            main = scroll.get_child().get_child()
            deadline = time.monotonic() + 3
            while True:
                # Both the viewport and the toplevel resize asynchronously.
                # A matching old request and allocation can predate the mode change.
                required = main.get_preferred_height_for_width(scroll.get_child().get_allocated_width())[0]
                fits = scroll.get_min_content_height() == required == adjustment.get_page_size()
                capped = app.full.get_window().get_frame_extents().height >= area.height
                if (not app.full.fit_pending and (fits or capped)) or time.monotonic() >= deadline:
                    break
                yield
            assert not app.full.get_resizable() and not app.full.is_maximized()
            assert app.full.get_size().width == width
            assert scroll.get_hadjustment().get_upper() <= scroll.get_hadjustment().get_page_size()
            if adjustment.get_upper() > adjustment.get_page_size():
                assert capped
            else:
                assert fits, (scroll.get_min_content_height(), required, adjustment.get_page_size())

        for _ in range(3):
            yield
        yield from check_height()
        daily_size = app.full.get_size()
        app.full.weekly.set_active(True)
        yield
        assert app.full.settings.get_visible()
        assert not app.full.card.rollover.get_visible()
        assert app.data["Weekly"] and "3h 15m" in app.data["Texts"]["Goal"]
        # The old enabled schedule must not change the target for 4,731 minutes left.
        assert abs(app.data["Target"] - 100 * 4731 / 10080) < .01
        assert not {"Enabled", "HoursText", "BedtimeText", "Invalid"}.intersection(app.data)
        yield
        yield from check_height()
        weekly_size = app.full.get_size()
        assert daily_size.width == weekly_size.width == width
        yield from check_license("escape")

        def switch(weekly, expected):
            (app.full.weekly if weekly else app.full.daily).set_active(True)
            for _ in range(3):
                yield
            assert app.data["Weekly"] == weekly
            yield from check_height()
            assert app.full.get_size() == expected, (app.full.get_size(), expected)

        yield from switch(False, daily_size)
        yield from switch(True, weekly_size)
        forecast = app.full.labels["Forecast"]
        assert forecast.get_layout().get_line_count() > 1
        ahead = Path.home() / "ahead"
        ahead.touch()
        app.refresh()
        while "refresh" in app.pending or app.data["Checking"]:
            yield
        yield
        yield from check_height()
        assert forecast.get_text() == "At this week’s average, your allowance should last until reset."
        assert check_tray_tip(app.tray, app.data["Hint"]) == "Should last until reset"
        layout = forecast.get_layout()
        assert layout.get_line_count() == 1
        assert layout.get_pixel_size().width == forecast.get_allocated_width()
        assert forecast.get_allocated_width() + 2 * main.get_border_width() == width
        print("Daily", daily_size, "Weekly", app.full.get_size(), "Forecast", layout.get_pixel_size(), flush=True)
        snapshot("weekly-fit")
        ahead.unlink()
        offline = Path.home() / "offline"
        offline.touch()
        app.refresh()
        while "refresh" in app.pending or app.data["Checking"]:
            yield
        assert app.data["TrayLabel"] == "?" and "private diagnostic" not in app.data["Texts"]["Notice"]
        assert app.data["Hint"].count("No current reading") == 2
        assert app.data["TickDelay"] == 60000
        assert check_tray_tip(app.tray, app.data["Hint"]) == "Forecast unavailable"
        offline.unlink()
        app.refresh()
        while "refresh" in app.pending or app.data["Checking"]:
            yield
        assert app.data["Remaining"] == 45
        assert "before reset" in check_tray_tip(app.tray, app.data["Hint"])
        snapshot("weekly")
        tests = Path(__file__).resolve().parents[1]
        fixture = tests / "themes.json"
        expected = [(theme["id"], theme["name"]) for theme in json.loads(fixture.read_bytes())["themes"]]
        toolbar = app.full.theme
        toolbar.palette.clicked()
        yield
        assert not installed.exists()
        defaults = ["Apple", "Banana", "Blueberry", "Chocolate", "Dragonfruit", "Grape", "Kiwi",
                    "Orange", "Passion Fruit", "Pineapple", "Sky", "Strawberry", "Vanilla"]
        assert len(app.style.themes) == 26 and toolbar.choices[0].key == "system"
        assert toolbar.choices[0].get_active() and app.style.current == "system"
        assert [c.theme["Name"] for c in toolbar.choices[1:]] == defaults
        assert all(c.variant and c.theme["Dark"] == toolbar.current_dark for c in toolbar.choices[1:])
        yield  # Let GTK allocate the responsive grid before the sample capture.
        snapshot("picker-defaults", toolbar.picker)
        apple = toolbar.choices[1]
        apple.grab_focus()
        assert toolbar.picker.child_focus(Gtk.DirectionType.TAB_FORWARD)
        assert toolbar.picker.get_focus() == apple.variant
        assert apple.variant.get_accessible().get_name().startswith("Preview Apple")
        assert apple.variant.translate_coordinates(apple, 0, 0)[1] == apple.name.translate_coordinates(apple, 0, 0)[1]
        original = apple.key
        apple.variant.clicked()
        yield
        preview = apple.key
        assert original != preview and app.style.current == "system" and toolbar.choices[0].get_active()
        check_sample(apple.preview, apple.theme)
        snapshot("picker-preview", toolbar.picker)
        yield from check_fade()
        assert toolbar.picker.child_focus(Gtk.DirectionType.TAB_FORWARD)
        assert toolbar.picker.get_focus() == toolbar.choices[2]
        apple.clicked()
        yield
        preference = legacy.parent / "appearance-v2.txt"
        assert preference.read_text() == "theme:" + preview and app.style.current == preview
        assert all(c.theme["Dark"] == toolbar.current_dark for c in toolbar.choices[1:])
        apple.variant.clicked()
        yield
        assert not apple.get_active() and not apple.check.get_text() and app.style.current == preview
        assert apple.key == original and "Apple (" in toolbar.status.get_text()
        toolbar.manage.clicked()
        manager = toolbar.manager
        yield
        snapshot("manage-defaults", manager)
        assert manager.get_modal() and len(manager.removals) == 26
        for path in (manual, fixture, fixture):
            with patch.object(Gtk.FileChooserNative, "run", return_value=Gtk.ResponseType.ACCEPT), \
                 patch.object(Gtk.FileChooserNative, "get_filename", return_value=str(path)):
                manager.add_file.clicked()
            assert not manager.add_file.get_sensitive()
            while "import-themes" in app.pending:
                yield
            assert manager.notice.get_text() and manager.add_file.get_sensitive()
            if path == manual:
                assert len(app.style.themes) == 26 and len(manager.removals) == 26
                assert not installed.exists()
        assert "Skipped 6" in manager.notice.get_text()
        assert toolbar.choices[1].key == original and app.style.current == preview
        assert {k: t["Name"] for k, t in app.style.themes.items() if t["Personal"]} == dict(expected)
        assert len(manager.removals) == 32 and len(toolbar.choices) == 20
        assert jam.read_bytes() == original_jam
        assert json.loads(installed.read_bytes())["Source"] == "https://github.com/JramJAM"
        assert len(json.loads(installed.read_bytes())["themes"]) == 6

        # Override just one variant externally. Reopening must refresh the
        # active color without changing the ID or breaking the cross-file pair.
        manager.response(Gtk.ResponseType.CLOSE)
        toolbar.picker.response(Gtk.ResponseType.CLOSE)
        saved = installed.read_bytes()
        personal = json.loads(saved)
        active = next(t for t in json.loads(original_jam)["themes"] if t["id"] == preview)
        active["swatches"][active["roles"]["appBackground"]] = "#123456"
        personal["themes"].append(active)
        installed.write_text(json.dumps(personal))
        toolbar.palette.clicked()
        yield
        assert app.style.current == preview and app.style.roles["appBackground"] == "#123456"
        assert app.style.themes[preview]["Personal"] and not app.style.themes[original]["Personal"]
        assert toolbar.next_mode == original and toolbar.choices[1].get_active()
        toolbar.manage.clicked()
        manager = toolbar.manager
        exports = Path.home() / "exports"
        exports.mkdir()
        for key, output, option, count in ((original, "Apple.json", 1, 2), ("sample-1", "Clear Sky.json", 0, 1),
                                           (preview, "Single.json", 0, 1), ("", "All.json", None, 32),
                                           (preview, "", 2, 1)):
            with patch.object(manager, "select_file", return_value=str(exports / output)):
                if not key:
                    manager.export_all.clicked()
                else:
                    row = manager.removals[key].get_parent()
                    menu = row.get_children()[1].get_popup().get_children()
                    assert len(menu) == (1 if key == "sample-1" else 3)
                    menu[option].activate()
            yield
            assert manager.notice.get_text() == "Export complete.", manager.notice.get_text()
            for filename in ([output] if output else ["Apple Light.json", "Apple Dark.json"]):
                payload = (exports / filename).read_bytes()
                doc = json.loads(payload)
                assert payload.count(b'"Source"') == 1 and doc["Source"] == "https://github.com/JramJAM"
                assert len(doc["themes"]) == count
                if output == "Single.json":
                    assert doc["themes"][0]["id"] == preview
                if not output:
                    assert doc["themes"][0]["pairedThemeId"] in (original, preview)
        manager.response(Gtk.ResponseType.CLOSE)
        assert toolbar.picker.get_focus() == toolbar.manage
        toolbar.picker.response(Gtk.ResponseType.CLOSE)
        installed.write_bytes(saved)
        toolbar.palette.clicked()
        yield
        assert app.style.current == preview and app.style.roles["appBackground"] != "#123456"
        assert not app.style.themes[preview]["Personal"]
        toolbar.picker.response(Gtk.ResponseType.CLOSE)
        toolbar.toggle.clicked()
        yield
        assert app.style.current == original and toolbar.next_mode == preview
        toolbar.toggle.clicked()
        yield
        assert app.style.current == preview and toolbar.next_mode == original
        assert toolbar.reset(toolbar.toggle, SimpleNamespace(button=3))
        yield
        assert app.style.current == preference.read_text() == "system"
        desktop = app.style.desktop_mode
        assert desktop in ("light", "dark")
        toolbar.toggle.clicked()
        yield
        first = app.style.current
        assert toolbar.current_dark == (first == "dark")
        assert first in ("dark", "light") and first != desktop
        assert app.style.is_dark() == toolbar.current_dark
        # Manual mode is explicit even when the desktop currently matches.
        app.style.desktop_mode = None
        app.style.apply(first)
        yield
        assert app.style.desktop_mode == desktop and toolbar.next_mode == desktop
        assert "Click to switch to " + desktop + " mode" in toolbar.toggle.get_tooltip_text()
        assert toolbar.toggle.get_accessible().get_name().startswith("App appearance, " + first.title())
        assert toolbar.mode_icon.get_visible()
        toolbar.toggle.clicked()
        yield
        assert app.style.current == desktop
        assert app.style.is_dark() == toolbar.current_dark
        with patch.object(Gtk, "get_current_event_state", return_value=(True, Gdk.ModifierType.SHIFT_MASK)):
            toolbar.toggle.clicked()
        yield
        assert app.style.current == "system"
        toolbar.toggle.clicked()
        yield
        assert app.style.current == first
        toolbar.palette.clicked()
        yield
        assert toolbar.picker.get_modal() and toolbar.picker.get_visible()
        choices = toolbar.choices
        assert app.style.current in ("light", "dark"), "Opening the picker changed the manual preference"
        assert not choices[0].preview.get_visible()
        for key, index in ((Gdk.KEY_End, -1), (Gdk.KEY_Home, 0), (Gdk.KEY_Down, 1), (Gdk.KEY_Up, 0)):
            target = choices[index].key
            assert toolbar.key(toolbar.picker, SimpleNamespace(keyval=key, state=0))
            yield
            while "theme" in app.pending:
                yield
            assert app.style.current == target, (key, target, app.style.current)
        size = toolbar.picker.get_size()
        toolbar.picker.resize(470, size.height)
        deadline = time.monotonic() + 3
        while toolbar.columns != 1 and time.monotonic() < deadline:
            yield
        assert toolbar.columns == 1, (toolbar.columns, toolbar.picker.get_size())
        assert choices[0].get_active() and toolbar.picker.get_focus() == choices[0]
        toolbar.picker.resize(*size)
        # Wait for the original grid width before calculating arrow targets.
        deadline = time.monotonic() + 3
        while toolbar.picker.get_size().width != size.width and time.monotonic() < deadline:
            yield
        yield
        assert 1 <= toolbar.columns <= 3
        assert choices[0].get_allocated_width() >= choices[1].get_allocated_width()
        for key, target in ((Gdk.KEY_Right, 1), (Gdk.KEY_Down, 1 + toolbar.columns),
                            (Gdk.KEY_Up, 1), (Gdk.KEY_Left, 0)):
            assert toolbar.key(toolbar.picker, SimpleNamespace(keyval=key, state=0))
            yield
            while "theme" in app.pending:
                yield
            assert toolbar.picker.get_focus() == choices[target]
            assert choices[target].get_active()
        for key, index in ((Gdk.KEY_Return, 1), (Gdk.KEY_space, 0)):
            choices[index].grab_focus()
            assert toolbar.key(toolbar.picker, SimpleNamespace(keyval=key, state=0))
            yield
            while "theme" in app.pending:
                yield
            assert choices[index].get_active()
        assert [c.theme["Name"] for c in choices[1:]] == sorted(defaults + [n for _, n in expected], key=str.casefold)
        assert [c.key for c in choices[1:] if not c.variant] == [k for k, n in sorted(expected, key=lambda t: t[1])]
        for name in [*(k for k, n in expected), "system"]:
            card = next(c for c in choices if c.key == name)
            card.grab_focus()
            card.clicked()
            yield
            while "theme" in app.pending:
                yield
            assert app.style.current == name, (name, app.style.current)
            check_meter(app.full.card)
            assert [c for c in choices if c.get_active()] == [card]
            assert [c for c in choices if c.check.get_text() == "✓"] == [card]
            assert card.get_accessible().get_name().startswith(card.theme["Name"])
            assert card.preview.get_visible() == (name != "system")
            if name in app.style.themes:
                check_sample(card.preview, app.style.themes[name])
                assert toolbar.current_dark == app.style.themes[name]["Dark"]
                target = "light" if app.style.themes[name]["Dark"] else "dark"
                assert toolbar.next_mode == target
            if name in ("sample-1", "sample-2"):
                yield
                yield  # Allow the desktop theme transition to finish.
                snapshot("picker-" + name, toolbar.picker)
            neighbor = choices[choices.index(card) - 1]
            card.set_state_flags(Gtk.StateFlags.PRELIGHT, False)
            neighbor.set_sensitive(False)
            yield
            assert card.get_active() and not neighbor.get_sensitive()
            card.unset_state_flags(Gtk.StateFlags.PRELIGHT)
            neighbor.set_sensitive(True)
            if name == "sample-1":
                yield
                snapshot("scheme")
                snapshot("picker", toolbar.picker)
                settings = app.style.settings
                original = settings.props.gtk_theme_name
                settings.props.gtk_theme_name = "HighContrast"
                yield
                assert toolbar.toggle.get_sensitive() and "High contrast takes priority." in toolbar.toggle.get_tooltip_text()
                assert not app.style.fade_tick
                assert app.style.roles is None and not card.preview.get_visible()
                check_meter(app.full.card)
                settings.props.gtk_theme_name = original
                yield
                assert app.style.roles
            app.full.refresh.set_sensitive(False)
            app.full.compact.grab_focus()
            app.full.compact.set_state_flags(Gtk.StateFlags.PRELIGHT, False)
            app.full.settings.startup.set_sensitive(False)
            app.full.settings.forecast.set_state_flags(Gtk.StateFlags.PRELIGHT, False)
            app.full.settings.intervals[5].set_sensitive(False)
            app.full.settings.intervals[15].set_state_flags(Gtk.StateFlags.PRELIGHT, False)
            app.full.settings.allowance.set_state_flags(Gtk.StateFlags.PRELIGHT, False)
            app.full.settings.topmost.set_state_flags(Gtk.StateFlags.PRELIGHT, False)
            app.full.settings.lock.set_state_flags(Gtk.StateFlags.PRELIGHT, False)
            yield
            app.full.settings.lock.unset_state_flags(Gtk.StateFlags.PRELIGHT)
            app.full.settings.topmost.unset_state_flags(Gtk.StateFlags.PRELIGHT)
            app.full.settings.allowance.unset_state_flags(Gtk.StateFlags.PRELIGHT)
            app.full.settings.intervals[15].unset_state_flags(Gtk.StateFlags.PRELIGHT)
            app.full.settings.intervals[5].set_sensitive(True)
            app.full.settings.forecast.unset_state_flags(Gtk.StateFlags.PRELIGHT)
            app.full.settings.startup.set_sensitive(True)
            app.full.compact.unset_state_flags(Gtk.StateFlags.PRELIGHT)
            app.full.refresh.set_sensitive(True)
        toolbar.picker.response(Gtk.ResponseType.CLOSE)
        assert toolbar.picker is None and app.full.get_focus() == toolbar.palette
        for dark in (False, True):
            theme_id = "sample-2" if dark else "sample-1"
            toolbar.palette.clicked()
            yield
            row = next(r for r in toolbar.choices if r.key == theme_id)
            row.clicked()
            yield
            while "theme" in app.pending:
                yield
            toolbar.key(toolbar.picker, SimpleNamespace(keyval=Gdk.KEY_Escape, state=0))
            assert toolbar.picker is None and app.full.get_focus() == toolbar.palette
            assert app.style.current == theme_id
            yield from check_mini()
            yield from check_license("window")
            reset = app.full.reset
            reset.menu.get_children()[0].activate()
            save = reset.picker.get_widget_for_response(Gtk.ResponseType.OK)
            save.set_state_flags(Gtk.StateFlags.PRELIGHT, False)
            reset.clock.set_sensitive(False)
            yield
            assert reset.date.get_mapped()
            reset.days[3].grab_focus()
            reset.days[3].clicked()
            reset.days[4].set_state_flags(Gtk.StateFlags.PRELIGHT, False)
            reset.days[5].set_sensitive(False)
            yield
            assert reset.picker.get_focus() == reset.days[3] and reset.days[3].get_active()
            assert all(b.get_allocated_width() >= b.get_child().get_preferred_width()[0] for b in reset.days)
            assert reset.day.get_mapped() and reset.hour.get_mapped() and reset.minute.get_mapped()
            assert reset.period.get_mapped()
            assert save.get_state_flags() & Gtk.StateFlags.PRELIGHT and not reset.clock.is_sensitive()
            snapshot("one-time-reset-" + theme_id, reset.picker)
            reset.picker.response(Gtk.ResponseType.CANCEL)
            settings = app.full.settings
            settings.open()
            settings.custom.set_active(True)
            settings.hour.grab_focus()
            settings.minute.set_state_flags(Gtk.StateFlags.PRELIGHT, False)
            yield
            for widget in (settings.entry, settings.hour, settings.minute, settings.period):
                assert widget.get_mapped() and widget.get_allocated_width() >= widget.get_preferred_width()[0]
            settings.automatic.set_active(True)
            assert not any(widget.is_sensitive() for widget in (settings.hour, settings.minute, settings.period))
            settings.picker.response(Gtk.ResponseType.CANCEL)
            settings.clicked()
            scale = settings.opacity.scale
            scale.grab_focus()
            scale.set_state_flags(Gtk.StateFlags.PRELIGHT, False)
            yield
            yield
            assert scale.get_mapped() and app.full.get_focus() == scale
            snapshot("settings-" + theme_id, settings.get_popover())
            scale.unset_state_flags(Gtk.StateFlags.PRELIGHT)
            weekly = settings.weekly_range
            weekly.entry.grab_focus()
            weekly.entry.select_region(0, -1)
            weekly.scale.set_state_flags(Gtk.StateFlags.PRELIGHT, False)
            yield
            assert app.full.get_focus() == weekly.entry and weekly.scale.get_mapped()
            snapshot("weekly-range-" + theme_id, settings.get_popover())
            weekly.scale.unset_state_flags(Gtk.StateFlags.PRELIGHT)
            weekly.set_sensitive(False)
            scale.set_sensitive(False)
            yield
            weekly.set_sensitive(True)
            scale.set_sensitive(True)
            settings.get_popover().hide()
            for before in (True, False):
                expected = dark if before else not dark
                action = "Click to switch to light mode" if expected else "Click to switch to dark mode"
                assert toolbar.current_dark == expected and toolbar.toggle.get_sensitive()
                assert action in toolbar.toggle.get_tooltip_text()
                assert toolbar.toggle.get_accessible().get_name().startswith("App appearance, ")
                if before:
                    toolbar.toggle.clicked()
                    yield
                    while "theme" in app.pending:
                        yield
            target = "light" if dark else "dark"
            assert app.style.current == target
        app.command("theme", "system")
        yield
        while "theme" in app.pending:
            yield
        toolbar.palette.clicked()
        yield
        next(card for card in toolbar.choices if card.key == "sample-1").clicked()
        while "theme" in app.pending:
            yield
        toolbar.manage.clicked()
        manager = toolbar.manager
        yield
        snapshot("manage", manager)
        assert "sample-1" in manager.removals
        for key, confirm in (("sample-1", False), ("sample-2", True), ("sample-1", True)):
            with patch.object(Gtk.MessageDialog, "run", return_value=(
                    Gtk.ResponseType.OK if confirm else Gtk.ResponseType.CANCEL)):
                manager.removals[key].clicked()
            while "remove-theme" in app.pending:
                yield
            assert (key not in app.style.themes) == confirm
            assert len(toolbar.choices) == len(app.style.themes) - 13 + 1
            assert app.style.current == ("sample-1" if "sample-1" in app.style.themes else "system")
        manager.response(Gtk.ResponseType.CLOSE)
        assert toolbar.choices[0].get_active() and not manager.get_visible()
        # Differently named partners move as one card. Opaque and reserved
        # IDs must stay distinct from manual modes on the engine pipe.
        pair = json.loads(fixture.read_bytes())["themes"][:2]
        pair[0].update(id="system", name="alpha", pairedThemeId="zulu / dark")
        pair[1].update(id="zulu / dark", name="Zulu", pairedThemeId="system")
        extra = Path.home() / "renamed.json"
        extra.write_text(json.dumps({"themes": pair}))
        toolbar.manage.clicked()
        toolbar.manager.submit("import-themes", str(extra))
        yield
        toolbar.manager.response(Gtk.ResponseType.CLOSE)
        yield
        renamed = toolbar.choices[-1 if toolbar.current_dark else 1]
        assert renamed.variant and renamed.theme["Name"] == ("Zulu" if toolbar.current_dark else "alpha")
        renamed.variant.grab_focus()
        renamed.variant.clicked()
        yield
        assert toolbar.picker.get_focus() == renamed.variant and app.style.current == "system"
        assert toolbar.choices[1 if toolbar.current_dark else -1] == renamed
        renamed.clicked()
        yield
        assert renamed.get_active() and app.style.current == renamed.key != "system"
        assert preference.read_text() == "theme:" + renamed.theme["Id"]
        active, other = renamed.key, renamed.theme["Partner"]
        toolbar.manage.clicked()
        for key in (other, active):
            with patch.object(Gtk.MessageDialog, "run", return_value=Gtk.ResponseType.OK):
                toolbar.manager.removals[key].clicked()
            yield
            if key == other:
                assert app.style.current == active
                assert next(c for c in toolbar.choices if c.key == active).variant is None
        toolbar.manager.response(Gtk.ResponseType.CLOSE)
        toolbar.key(toolbar.picker, SimpleNamespace(keyval=Gdk.KEY_Escape, state=0))
        assert toolbar.picker is None and app.style.current == "system"
        yield from check_theme_files()
        yield from toggle_topmost(True)
        yield from check_weekly_range()
        yield from check_opacity()
        opacity = app.full.settings.opacity
        shift_click(app.full.compact)
        yield
        w = app.widget
        yield from settle_card()
        assert w.get_mapped() and not w.get_decorated() and not app.full.get_visible()
        check_topmost(True)
        assert w.switch.get_tooltip_text() == "Switch to Daily Allowance"
        print("Dashboard", app.full.get_size(), "Widget", w.get_size(), flush=True)
        snapshot("widget")
        check_meter(w.card, "compact-ring")
        assert w.back.get_accessible().get_name() == "Return to dashboard"
        assert w.back.get_tooltip_text() == "Return to dashboard (Esc)"
        assert w.get_focus() == w.switch and w.back.get_can_focus()
        assert not w.back.is_ancestor(w.switch)
        assert w.get_size() == (w.switch.get_allocated_width(), w.switch.get_allocated_height())

        def check_return_position():
            status = w.card.status
            x, y = w.back.translate_coordinates(status, 0, 0)
            assert x == status.get_allocated_width() + 6
            assert abs(2 * y + w.back.get_allocated_height() - status.get_allocated_height()) <= 1
            right, top = w.back.translate_coordinates(w, w.back.get_allocated_width(), 0)
            assert right < w.get_size().width and top >= 0

        check_return_position()

        def check_compact_layout():
            # The original compact card wrapped the meter in equal vertical insets.
            meter = w.card.meter
            top = meter.translate_coordinates(w, 0, 0)[1]
            assert abs(w.get_size().height - meter.get_allocated_height() - 2 * top) <= 1
            style = w.switch.get_style_context()
            flags = w.switch.get_state_flags()
            assert top == style.get_padding(flags).top + style.get_border(flags).top
            # Keep the previous meter and text widths even when GTK enlarges the fonts.
            content = w.card.detail.get_parent()
            expected = max(288, meter.get_allocated_width() + content.get_preferred_width()[1])
            border = style.get_border(flags)
            assert w.get_size().width == expected + 10 + border.left + border.right
            assert meter.get_allocated_width() + content.get_allocated_width() == expected
            for item in (w.card.left, w.card.unit, w.card.status, w.card.advice,
                         w.card.goal, w.card.detail, w.notice):
                if item.get_visible():
                    assert item.translate_coordinates(w, 0, item.get_allocated_height())[1] < w.get_size().height
                    assert not item.get_layout().is_ellipsized()
                    assert item.get_layout().get_pixel_size().width <= item.get_allocated_width()
                    assert item.get_layout().get_pixel_size().height <= item.get_allocated_height()

        check_compact_layout()
        w.child_focus(Gtk.DirectionType.TAB_FORWARD)
        assert w.get_focus() == w.back
        w.child_focus(Gtk.DirectionType.TAB_BACKWARD)
        assert w.get_focus() == w.switch
        assert w.get_child().get_children() == [w.switch, w.back]
        expected = .75 if w.is_composited() else 1
        assert abs(Gtk.Widget.get_opacity(w) - expected) < .005
        w.back.clicked()
        yield
        assert app.full.get_mapped() and not app.place.compact and app.data["Weekly"]
        assert not w.get_visible() and not Placement(state).compact
        assert opacity.preference.path.read_text() == "75" and Gtk.Widget.get_opacity(app.full) == 1
        yield from check_height()
        yield from toggle_topmost(False)
        yield from check_lock_workflow()
        yield from check_mini()
        yield from check_snap()
        shift_click(app.full.compact)
        yield
        assert w.get_mapped() and w.get_focus() == w.switch
        check_topmost(False)
        event = SimpleNamespace(button=1, type=Gdk.EventType.BUTTON_PRESS, x_root=20, y_root=30,
                                state=Gdk.ModifierType.BUTTON1_MASK, time=1)
        w.press(w.switch, event)
        w.release(w.switch, event)
        yield
        assert not app.data["Weekly"] and w.switch.get_tooltip_text() == "Switch to Weekly Pace"
        assert "before reset" in check_tray_tip(app.tray, app.data["Hint"])
        w.press(w.switch, event)
        event.x_root += 80
        moves = []
        w.begin_move_drag = lambda *args: moves.append(args)
        w.motion(w.switch, event)
        w.release(w.switch, event)
        yield
        assert moves and not app.data["Weekly"]
        yield from settle_card()
        snapshot("widget-daily")
        check_return_position()
        check_compact_layout()
        w.back.grab_focus()
        app.key(w, SimpleNamespace(keyval=Gdk.KEY_Return))
        yield
        assert app.full.get_mapped() and not app.place.compact and not app.data["Weekly"]
        shift_click(app.full.compact)
        yield
        assert w.get_mapped() and w.get_focus() == w.switch
        app.key(w, SimpleNamespace(keyval=Gdk.KEY_Return))
        yield
        assert app.data["Weekly"]
        app.key(w, SimpleNamespace(keyval=Gdk.KEY_F5))
        yield
        while app.data["Checking"]:
            yield
        assert app.data["Remaining"] == 45
        app.key(w, SimpleNamespace(keyval=Gdk.KEY_Escape))
        yield
        assert app.full.get_mapped() and not app.place.compact
        yield from toggle_topmost(True)
        app.tray.available = True
        app.full.hide_button.clicked()
        assert not app.full.get_visible() and app.engine.poll() is None
        app.tray.menu.get_children()[0].activate()
        yield
        assert app.full.get_mapped()
        check_topmost(True)

        # Panel activations can arrive as separate calls, starting with a normal click.
        def panel_click(method="Activate", x=30):
            app.tray._method(None, "panel", PATH, ITEM, method, GLib.Variant("(ii)", (x, 20)),
                             SimpleNamespace(return_value=lambda _: None))

        shift_click(app.full.compact)
        yield
        app.tray.available = True
        app.dismiss()
        assert not w.get_visible()
        panel_click("SecondaryActivate")
        assert not w.get_visible() and not app.full.get_visible() and not app.tray.click_timer
        panel_click()
        assert app.data["Weekly"] and app.tray.click_timer
        while app.tray.click_timer:
            yield
        assert not app.data["Weekly"] and app.place.compact
        assert not w.get_visible() and not app.full.get_visible()
        panel_click()
        while app.tray.click_timer:
            yield
        assert app.data["Weekly"] and not w.get_visible() and not app.full.get_visible()
        with patch.object(GLib, "get_monotonic_time", return_value=1000000) as clock, \
                patch.object(app, "change_mode") as change:
            panel_click(x=10000)
            panel_click()
            change.assert_called_once_with(False)
            assert app.place.compact and not app.full.get_visible()
            clock.return_value += Gtk.Settings.get_default().props.gtk_double_click_time * 1000 + 1
            panel_click()
            assert change.call_count == 2 and app.place.compact
            clock.return_value += 1000
            panel_click()
            assert change.call_count == 2 and not app.tray.click_timer
        yield
        assert app.full.get_mapped() and not w.get_visible() and app.data["Weekly"]
        assert not app.place.compact and not Placement(state).compact

        if app.tray.icon is not None:
            shift_click(app.full.compact)
            yield
            icon = app.tray.icon
            app.tray.available = True
            app.dismiss()
            assert not w.get_visible()
            icon.emit("activate")
            yield
            assert w.get_mapped() and app.place.compact
            press = Gdk.Event.new(Gdk.EventType.BUTTON_PRESS)
            press.button.button = 1
            assert icon.emit("button-press-event", press)
            while app.tray.click_timer:
                yield
            assert not app.data["Weekly"] and w.get_mapped() and not app.full.get_visible()
            double = Gdk.Event.new(Gdk.EventType.DOUBLE_BUTTON_PRESS)
            double.button.button = 3
            assert not icon.emit("button-press-event", double)
            assert w.get_mapped() and app.place.compact
            assert icon.emit("button-press-event", press)
            assert icon.emit("button-press-event", press)
            double.button.button = 1
            assert icon.emit("button-press-event", double)
            assert not app.tray.click_timer
            yield
            assert app.full.get_mapped() and not w.get_visible() and not app.data["Weekly"]
            assert not app.place.compact and not Placement(state).compact
            app.full.weekly.set_active(True)
            yield

        shift_click(app.full.compact)
        yield
        app.tray.available = True
        app.widget.close()
        yield
        assert not app.window.get_visible()
        app.tray.available = False
        app.tray_changed()
        yield
        assert app.window.get_mapped()
        check_topmost(True)
        app.tray.lock.activate()
        yield
        check_lock(True)
        app.tray.available = True
        app.dismiss()
        app.tray.available = False
        app.tray_changed()
        yield
        assert app.full.get_mapped() and app.data["Locked"]
        shift_click(app.full.compact)
        yield
        check_lock(True)
        app.save()
        assert Placement(state).compact
        panel_click()
        assert app.tray.click_timer
        app.tray.menu.get_children()[-1].activate()

    steps = workflow()
    def advance():
        # Allow the pipe reply to reach GTK before checking the resulting
        # controls. A slow host can take longer than one timer interval.
        if app.pending:
            return True
        try:
            next(steps)
            return True
        except StopIteration:
            return False
        except Exception as exc:
            errors.append(exc)
            app.quit()
            return False

    GLib.timeout_add(120, advance)
    app.run([str(LAUNCHER)])
    if errors:
        raise errors[0]
    assert not app.tray.click_timer
    subprocess.run([sys.executable, "-B", __file__, "compact-restart"], check=True, timeout=12)
    subprocess.run([sys.executable, "-B", __file__, "mini-restart"], check=True, timeout=12)
    saved = state / "windows.json"
    before = (state / "budget.txt").stat().st_mtime_ns
    # Start an independent production process and request the existing window.
    proc = subprocess.Popen([str(LAUNCHER)])
    try:
        for _ in range(100):
            if (state / "budget.txt").stat().st_mtime_ns != before:
                break
            time.sleep(.1)
        assert proc.poll() is None and (state / "budget.txt").stat().st_mtime_ns > before
        # Older checkout sign-in entries still target the repository launcher.
        checkout = Path(__file__).resolve().parents[2] / LAUNCHER.name
        if checkout.is_file():
            subprocess.run([str(checkout), "--tray"], check=True, timeout=5)
        assert json.loads(saved.read_text())["compact"]
        subprocess.run([str(LAUNCHER)], check=True, timeout=5)
    finally:
        proc.terminate()
        assert proc.wait(timeout=6) == 0
    assert legacy.read_text() == "1|on|480|1380"
    assert old_themes.read_bytes() == (repo / "tests/themes.json").read_bytes()
    assert combined.read_bytes() == old_themes.read_bytes()
    assert (ROOT / "app/assets/JAM Themes.json").read_bytes() == original_jam
    assert old_choice.read_text() == "theme:sample-1"
    assert not json.loads(saved.read_text())["compact"]
    assert (legacy.parent / "compact-lock.txt").read_text() == "on"
    saved.write_text("broken")
    restored = Placement(state)
    assert not restored.compact and restored.damaged
    restored.save()
    assert next(state.glob("*.damaged")).read_text() == "broken"
    print("GTK, themes, widget, XDG settings, isolated launcher and restart passed.")


if __name__ == "__main__":
    if len(sys.argv) == 1:
        isolate()
    elif sys.argv[1] == "close":
        check_close()
    elif sys.argv[1] in ("compact-restart", "mini-restart"):
        check_compact_restart(sys.argv[1] == "mini-restart")
    elif sys.argv[1] == "independent":
        check_independent()
    elif sys.argv[1] == "isolated":
        with tempfile.TemporaryDirectory() as temp:
            run(Path(temp) / ROOT.name)
