# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause
"""Stage a new tag release. Never replace an existing asset, tag or published release."""

from datetime import datetime
import hashlib
from io import BytesIO
import json
import os
from pathlib import Path
import subprocess
import sys
from urllib.parse import urlencode
import zipfile


REPO = "JramJAM/Codex-Pacer"
SHA = os.environ["GITHUB_SHA"]
TAG = os.environ["GITHUB_REF_NAME"]
SOURCE = f"https://github.com/{REPO}/archive/{SHA}.zip"
NOTES = f"[Download source code for this build]({SOURCE})"
if len(TAG) == 8 and TAG.isdecimal():
    notes_path = Path(__file__).parent / "notes" / f"{TAG}.md"
    if notes_path.is_file():
        NOTES = notes_path.read_text(encoding="utf-8").strip() + "\n\n" + NOTES
DRAFT = os.environ.get("DRAFT_ID")
FILES = {f"JAM.Codex.Pacer-Windows-{TAG}.zip", f"JAM.Codex.Pacer-Linux-{TAG}.tar.gz"}


def gh(*args):
    return subprocess.check_output(["gh", "api", *args])


def api(path, *args):
    return json.loads(gh(f"repos/{REPO}/{path}", *args))


def verify_ref():
    datetime.strptime(TAG, "%Y%m%d")
    repo = json.loads(gh(f"repos/{REPO}"))
    if (repo.get("id") != 1496782545 or repo.get("full_name") != REPO
            or repo.get("visibility") != "public" or repo.get("private") is not False
            or repo.get("default_branch") != "main"):
        raise ValueError("Release requires the public Pacer repository")
    if (os.environ["GITHUB_EVENT_NAME"] != "push" or os.environ["GITHUB_REF_TYPE"] != "tag"
            or len(TAG) != 8 or not TAG.isdigit() or os.environ["GITHUB_REPOSITORY"] != REPO
            or api("commits/main")["sha"] != SHA or api(f"commits/refs/tags/{TAG}")["sha"] != SHA):
        raise ValueError("Release requires a date tag on current main")


def check_source():
    data = subprocess.check_output(["curl", "-fsSL", "--retry", "3", SOURCE])
    local = subprocess.check_output(["git", "-c", "core.autocrlf=false", "archive", "--format=zip", "HEAD"])
    with zipfile.ZipFile(BytesIO(local)) as snapshot, zipfile.ZipFile(BytesIO(data)) as public:
        for item in snapshot.namelist():
            if not item.endswith("/") and snapshot.read(item) != public.read(f"Codex-Pacer-{SHA}/{item}"):
                raise ValueError("Published source differs from the tagged snapshot")


def draft():
    check_source()
    pages = api("releases?per_page=100", "--paginate", "--slurp")
    if any(r["tag_name"] == TAG or r["name"] == TAG for page in pages for r in page):
        raise ValueError("A matching draft or release already exists. Review it before updating.")
    result = api("releases", "-f", f"name={TAG}", "-f", f"tag_name={TAG}",
                 "-f", f"target_commitish={SHA}", "-f", f"body={NOTES}", "-F", "draft=true")
    with open(os.environ["GITHUB_OUTPUT"], "a", encoding="utf-8") as output:
        print(f"id={result['id']}", file=output)


def current_draft():
    release = api(f"releases/{DRAFT}")
    if (not release["draft"] or release["tag_name"] != TAG or release["name"] != TAG
            or release["target_commitish"] != SHA or release["body"] != NOTES):
        raise ValueError("Draft changed during release preparation")
    return release


def upload():
    current_draft()
    path, = [Path(name) for name in FILES if Path(name).is_file()]
    label = path.name.replace("JAM.Codex.Pacer", "JAM Codex Pacer")
    # Address the verified draft by ID even if another release now has the same tag.
    query = urlencode({"name": path.name, "label": label})
    gh(f"https://uploads.github.com/repos/{REPO}/releases/{DRAFT}/assets?{query}",
       "-H", "Content-Type: application/octet-stream", "--input", str(path))
    asset, = [a for a in current_draft()["assets"] if a["name"] == path.name]
    if asset["digest"] != "sha256:" + hashlib.sha256(path.read_bytes()).hexdigest():
        raise ValueError("Uploaded digest mismatch")


def publish():
    assets = current_draft()["assets"]
    if len(assets) != 2 or {a["name"] for a in assets} != FILES:
        raise ValueError("The draft must contain both platform packages only")
    checksums = []
    for asset in assets:
        data = gh(f"repos/{REPO}/releases/assets/{asset['id']}", "-H", "Accept: application/octet-stream")
        digest = hashlib.sha256(data).hexdigest()
        if asset["digest"] != "sha256:" + digest or asset["state"] != "uploaded":
            raise ValueError("Draft download verification failed")
        checksums.append(f"- {asset['label']} — `{digest}`")
    notes = NOTES + "\n\n### SHA-256\n\n" + "\n".join(checksums)
    verify_ref()
    # Exclude volatile fields like the download count.
    def identity(items):
        return {(a["id"], a["name"], a["label"], a["digest"]) for a in items}

    if identity(current_draft()["assets"]) != identity(assets):
        raise ValueError("Draft assets changed during verification")
    api(f"releases/{DRAFT}", "-X", "PATCH", "-F", "draft=false", "-f", f"body={notes}")
    for asset in assets:
        url = f"https://github.com/{REPO}/releases/download/{TAG}/{asset['name']}"
        public = subprocess.check_output(["curl", "-fsSL", "--retry", "4", "--retry-all-errors", url])
        if "sha256:" + hashlib.sha256(public).hexdigest() != asset["digest"]:
            raise ValueError("Published download verification failed")


if __name__ == "__main__":
    verify_ref()
    {"draft": draft, "upload": upload, "publish": publish}[sys.argv[1]]()
