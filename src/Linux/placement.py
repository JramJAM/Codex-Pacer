# SPDX-FileCopyrightText: 2026 JramJAM
# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

"""Keep dashboard geometry and widget position independent in GTK logical pixels."""
import json
import os
from pathlib import Path
import tempfile


def directory(variable, fallback):
    path = Path(os.environ.get(variable, ""))
    if not path.is_absolute():
        path = Path.home() / fallback
    return path / "jam-codex-pacer"


def clamp(x, y, width, height, area):
    return (max(area.x, min(x, area.x + area.width - width)),
            max(area.y, min(y, area.y + area.height - height)))


def corner_position(area, width, height, corner):
    # Work areas and window sizes are both in GDK logical pixels.
    x = area.x + (area.width - width if corner.endswith("Right") else 0)
    y = area.y + (area.height - height if corner.startswith("Bottom") else 0)
    return clamp(x, y, width, height, area)


class OpacityPreference:
    def __init__(self, config):
        self.path = config / "opacity.txt"
        self.percent = 100
        self.warning = ""
        self.damaged = False
        try:
            with self.path.open("rb") as stream:
                raw = stream.read(9)
            if len(raw) > 8 or not raw.strip().isdigit() or not 50 <= int(raw) <= 100:
                raise ValueError
            self.percent = int(raw)
        except FileNotFoundError:
            pass
        except ValueError:
            self.damaged = True
            self.warning = "Invalid opacity. Adjust the slider to repair it."
        except OSError:
            self.warning = "Cannot read opacity. Check folder permissions."
            self.path = None

    def save(self, percent):
        if self.path is None or type(percent) is not int or not 50 <= percent <= 100:
            return
        try:
            self.path.parent.mkdir(parents=True, exist_ok=True)
            with tempfile.NamedTemporaryFile(dir=self.path.parent, mode="w", delete=False) as stream:
                try:
                    stream.write(str(percent))
                    stream.flush()
                    if self.damaged:
                        os.link(self.path, stream.name + ".damaged")
                        self.damaged = False
                    os.replace(stream.name, self.path)
                    self.percent = percent
                    self.warning = ""
                finally:
                    Path(stream.name).unlink(missing_ok=True)
        except OSError:
            self.warning = "Could not save opacity. Check folder permissions."


class Placement:
    def __init__(self, state):
        self.path = state / "windows.json"
        self.warning = ""
        self.damaged = False
        self.compact = False
        self.mini = False
        # Retain size for older v1 readers. The dashboard now measures its content.
        self.size = [510, 623]
        self.positions = {}
        try:
            with self.path.open("rb") as stream:
                data = json.loads(stream.read(2049))
            if not isinstance(data, dict) or data.get("version") != 1:
                raise ValueError
            for key in ("size", "widget", "dashboard"):
                pair = data.get(key)
                if pair is None and key != "size":
                    continue
                if not isinstance(pair, list) or len(pair) != 2 or not all(
                        type(i) is int and abs(i) < 100000 for i in pair):
                    raise ValueError
                if key == "size":
                    if min(pair) < 100:
                        raise ValueError
                    self.size = pair
                else:
                    self.positions[key] = pair
            self.compact = data.get("compact") is True
            self.mini = self.compact and data.get("mini") is True
        except FileNotFoundError:
            pass
        except (ValueError, RecursionError):
            self.positions.clear()
            self.size = [510, 623]
            self.damaged = True
            self.warning = "Invalid window settings. Keeping a recovery copy."
        except OSError:
            self.warning = "Cannot read window settings."
            self.path = None

    def remember(self, window, compact):
        if not window.get_mapped():
            return
        if not compact and not window.is_maximized():
            self.size = list(window.get_size())
        if "X11" in type(window.get_display()).__name__:
            x, y = window.get_position()
            if compact:
                area = window.get_display().get_monitor_at_window(window.get_window()).get_workarea()
                x, y = clamp(x, y, *window.get_size(), area)
                if (x, y) != tuple(window.get_position()):
                    window.move(x, y)
            self.positions["widget" if compact else "dashboard"] = [x, y]

    def restore(self, window, compact, beside=None):
        display = window.get_display()
        position = self.positions.get("widget" if compact else "dashboard")
        x, y = position or self.positions.get("dashboard", (0, 0))
        monitor = display.get_monitor_at_point(x, y) if position else display.get_primary_monitor()
        area = (monitor or display.get_monitor(0)).get_workarea()
        if not compact:
            window.fit_content(area)
        request = window.get_preferred_size()[1]
        width, height = request.width, request.height
        if "X11" in type(display).__name__:
            if not position:
                x, y = area.x + (area.width-width)//2, area.y + (area.height-height)//2
            x, y = clamp(x, y, width, height, area)
            # Only choose an adjacent spot for the first independent card.
            # A saved position is intentional, even over the dashboard.
            if not position and beside is not None:
                frame = beside.get_window().get_frame_extents()
                right, bottom = frame.x + frame.width, frame.y + frame.height
                area = display.get_monitor_at_window(beside.get_window()).get_workarea()
                for px, py in ((right + 8, frame.y), (frame.x - width - 8, frame.y),
                               (frame.x, bottom + 8), (frame.x, frame.y - height - 8)):
                    px, py = clamp(px, py, width, height, area)
                    if px >= right or py >= bottom or px + width <= frame.x or py + height <= frame.y:
                        x, y = px, py
                        break
            window.move(*clamp(x, y, width, height, area))

    def save(self):
        if self.path is None:
            return
        try:
            self.path.parent.mkdir(parents=True, exist_ok=True)
            with tempfile.NamedTemporaryFile(dir=self.path.parent, mode="w", delete=False) as stream:
                try:
                    json.dump(dict(self.positions, version=1, compact=self.compact, mini=self.mini,
                                   maximized=False, size=self.size), stream)
                    stream.flush()
                    if self.damaged:
                        os.link(self.path, stream.name + ".damaged")
                        self.damaged = False
                    os.replace(stream.name, self.path)
                    self.warning = ""
                finally:
                    Path(stream.name).unlink(missing_ok=True)
        except OSError:
            self.warning = "Could not save window settings. Check folder permissions."
