# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause
"""Check runner policy locally. On Mondays compare every pin with its upstream release."""

from pathlib import Path
import re
import subprocess
import sys

import yaml


GUARD = ("github.repository_id == '1496782545' && github.repository == 'JramJAM/Codex-Pacer' && "
         "github.event.repository.visibility == 'public' && toJSON(github.event.repository.private) == 'false' && ")
RUNNERS = {"ubuntu-24.04", "windows-2025"}


def check(job):
    condition = " ".join(job.get("if", "").split())
    draft_gate = ("(inputs.draft == '' || (github.event_name == 'push' && "
                  "github.ref_type == 'tag' && github.event.created))")
    if not condition.startswith(GUARD) or ("||" in condition and condition != GUARD + draft_gate):
        raise ValueError("Missing or bypassable public repository guard")
    if job.get("uses") == "./.github/workflows/build.yml":
        return
    runner = job["runs-on"]
    labels = job["strategy"]["matrix"]["os"] if runner == "${{ matrix.os }}" else [runner]
    if not set(labels) <= RUNNERS or "include" in job.get("strategy", {}).get("matrix", {}):
        raise ValueError("Unreviewed runner")
    for step in job["steps"]:
        if "uses" in step:
            action, sha = step["uses"].split("@")
            if action not in {"actions/checkout", "github/codeql-action/init", "github/codeql-action/analyze"}:
                raise ValueError("Unreviewed action")
            if not re.fullmatch("[0-9a-f]{40}", sha):
                raise ValueError("Actions must be pinned to full commit IDs")
            yield "/".join(action.split("/")[:2]), sha


def upstream(repo, path, field):
    return subprocess.check_output(["gh", "api", f"repos/{repo}/{path}", "--jq", field], text=True).strip()


def main():
    pins = {}
    for path in Path(".github/workflows").glob("*.y*ml"):
        for job in yaml.safe_load(path.read_text())["jobs"].values():
            for repo, sha in check(job):
                if pins.setdefault(repo, sha) != sha:
                    raise ValueError(f"Inconsistent pins for {repo}")
    if "--updates" in sys.argv:
        outdated = []
        for repo, sha in pins.items():
            # CodeQL also publishes CLI bundles in the same repository.
            tag = upstream(repo, "releases?per_page=100",
                           '[.[] | select(.draft == false and .prerelease == false and (.tag_name | startswith("v")))][0].tag_name')
            if not re.fullmatch(r"v\d+\.\d+\.\d+", tag):
                raise ValueError(f"No stable version for {repo}")
            latest = upstream(repo, f"commits/{tag}", ".sha")
            if sha != latest:
                outdated.append(f"Review {repo} {tag} ({latest})")
        if outdated:
            raise SystemExit("\n".join(outdated))
    print("Checked public runner guards and action pins:", *sorted(pins))


if __name__ == "__main__":
    main()
