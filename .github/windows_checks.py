# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause
"""Run the Windows UI suite on a new desktop without moving the real pointer."""

import ctypes as c
from ctypes import wintypes as w
import os
from pathlib import Path
import tempfile
import uuid


class Startup(c.Structure):
    _fields_ = [("size", w.DWORD), ("reserved", w.LPWSTR), ("desktop", w.LPWSTR),
                ("title", w.LPWSTR), ("geometry_and_flags", w.DWORD * 8),
                ("show", w.WORD), ("reserved_size", w.WORD), ("data", w.LPVOID),
                ("handles", w.HANDLE * 3)]


class Process(c.Structure):
    _fields_ = [("process", w.HANDLE), ("thread", w.HANDLE), ("pid", w.DWORD), ("tid", w.DWORD)]


def main():
    user = c.WinDLL("user32", use_last_error=True)
    kernel = c.WinDLL("kernel32", use_last_error=True)
    user.CreateDesktopW.restype = w.HANDLE
    startup = Startup()
    startup.size = c.sizeof(startup)
    startup.desktop = "Pacer-" + uuid.uuid4().hex
    desktop = user.CreateDesktopW(startup.desktop, None, None, 0, 0x1ff, None)
    if not desktop:
        raise c.WinError(c.get_last_error())
    os.environ["PACER_TEST_PRIVATE_DESKTOP"] = "1"
    os.environ.pop("PSModulePath", None)
    process = Process()
    try:
        with tempfile.TemporaryDirectory() as folder:
            log = Path(folder) / "results.log"
            os.environ["PACER_CHECK_LOG"] = str(log)
            command = (r'powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -Command '
                       r'"& { .\tools\build.ps1 -Test } *> $env:PACER_CHECK_LOG; if (!$?) { exit 1 }"')
            if not kernel.CreateProcessW(None, c.create_unicode_buffer(command), None, None, False,
                                         0x08000000, None, None, c.byref(startup), c.byref(process)):
                raise c.WinError(c.get_last_error())
            handle = w.HANDLE(process.process)
            code = w.DWORD()
            if kernel.WaitForSingleObject(handle, -1) or not kernel.GetExitCodeProcess(handle, c.byref(code)):
                raise c.WinError(c.get_last_error())
            print(log.read_text(encoding="utf-16"))
            return code.value
    finally:
        for handle in (process.thread, process.process):
            if handle:
                kernel.CloseHandle(w.HANDLE(handle))
        user.CloseDesktop(w.HANDLE(desktop))


if __name__ == "__main__":
    raise SystemExit(main())
