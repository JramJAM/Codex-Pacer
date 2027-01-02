# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause
"""Package only the known portable files. Verify the extracted installation in isolation."""

import hashlib
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile


def inventory(root):
    files = {}
    for path in root.rglob("*"):
        if path.is_symlink():
            raise ValueError("Unexpected link in portable build")
        if path.is_file():
            files[path.relative_to(root).as_posix()] = path.read_bytes()
    return files


def package():
    windows = os.name == "nt"
    platform = "Windows" if windows else "Linux"
    root = Path("dist") / platform.lower() / "JAM Codex Pacer"
    files = inventory(root)
    guide = files["app/README.md"].decode("utf-8")
    source = f"https://github.com/JramJAM/Codex-Pacer/archive/{os.environ['GITHUB_SHA']}.zip"
    if source not in guide or files["app/LICENSE"] != Path("LICENSE").read_bytes():
        raise ValueError("Source link or license does not match the release")
    asset = "assets/JAM Themes.json"
    if files["app/" + asset] != Path(asset).read_bytes():
        raise ValueError("The bundled color themes differ from the reviewed defaults")
    expected = {"app/LICENSE", "app/README.md", "app/" + asset}
    for image in re.findall(r"docs/screenshots/[A-Za-z0-9_-]+\.png", guide):
        expected.add("app/" + image)
        if files["app/" + image] != Path(image).read_bytes():
            raise ValueError("Screenshot differs from reviewed source")
    if windows:
        expected.add("JAM Codex Pacer.exe")
    else:
        expected.update({"jam-codex-pacer", "app/Linux/Pacer.Engine.dll"})
        for module in Path("src/Linux").glob("*.py"):
            expected.add("app/Linux/" + module.name)
            if files["app/Linux/" + module.name] != module.read_bytes():
                raise ValueError("GTK source differs from reviewed source")
    if files.keys() != expected:
        raise ValueError("Omitted files or unexpected personal data in the build")

    version = os.environ["GITHUB_REF_NAME"] if os.environ["GITHUB_REF_TYPE"] == "tag" else "dev"
    if not re.fullmatch("[0-9]{8}", version):
        version = "dev"
    name = f"JAM.Codex.Pacer-{platform}-{version}"
    archive = Path(shutil.make_archive(name, "zip" if windows else "gztar", root.parent, root.name))
    with tempfile.TemporaryDirectory() as tmp:
        extracted = Path(tmp) / root
        shutil.unpack_archive(archive, extracted.parent)
        if inventory(extracted) != files:
            raise ValueError("Archive failed round-trip verification")
        if windows:
            # Let Windows PowerShell discover its own built-in modules when
            # the packaging command inherited PowerShell 7's module path.
            env = {k: v for k, v in os.environ.items() if k.upper() != "PSMODULEPATH"}
            subprocess.run(["powershell.exe", "-NoProfile", "-ExecutionPolicy", "RemoteSigned",
                            "-File", "tests/Portable.ps1",
                            "-Directory", extracted, *(["-Launch"] if os.environ.get("GITHUB_ACTIONS") == "true" else [])],
                           check=True, env=env)
        else:
            if not os.access(extracted / "jam-codex-pacer", os.X_OK):
                raise ValueError("Missing Linux launcher permission")
            for item in ("tests/linux/check.py", "tests/themes.json", "LICENSE", "tools/source-url.txt"):
                dest = Path(tmp) / item
                dest.parent.mkdir(exist_ok=True, parents=True)
                shutil.copyfile(item, dest)
            subprocess.run(["xvfb-run", "-a", "-s", "-screen 0 2560x1600x24",
                            "bash", "-c", "openbox & exec /usr/bin/python3 -B tests/linux/check.py"],
                           cwd=tmp, check=True,
                           env=dict(os.environ, PATH="/usr/bin:" + os.environ["PATH"],
                                    GDK_BACKEND="x11", GDK_DPI_SCALE="1.5"))
    digest = hashlib.sha256(archive.read_bytes()).hexdigest()
    print(f"{archive.name} SHA-256 {digest}")
    with open(os.environ["GITHUB_STEP_SUMMARY"], "a", encoding="utf-8") as summary:
        print(f"Verified {archive.name} SHA-256 `{digest}`", file=summary)


if __name__ == "__main__":
    package()
