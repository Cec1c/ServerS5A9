#!/usr/bin/env python3
"""Select CI jobs from the PR diff. Unknown inputs require all builds."""

import argparse
import os
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[1]
BUILDS = {"dotnet", "rust", "docker"}


def select_jobs(paths):
    jobs = set()
    for path in paths:
        if path.endswith(".md") or path.startswith(("docs/", ".github/ISSUE_TEMPLATE/", "changelog.d/")):
            continue
        if path in {"ServerS5A9.slnx", "global.json"} or path.startswith(
            ("Server/", "Tools/ArchitectureCheck/", "Tools/PvfLib/")
        ):
            jobs.update(("dotnet", "docker"))
        elif path.startswith("Tools/PartyRelaySidecar/"):
            jobs.update(("rust", "docker"))
        elif path in {"Dockerfile", "docker-compose.yml", ".dockerignore", ".env.example"} or (
            path.startswith("docker/") or ("/" not in path and path.startswith("start-server."))
        ):
            jobs.add("docker")
        elif path in {".github/workflows/ci.yml", "scripts/ci_scope.py"}:
            return BUILDS.copy()
        elif path not in {
            "scripts/check_public_hygiene.py", "scripts/check_changelog_fragments.py",
            "scripts/test_governance_guards.py",
        } and not (path.startswith("Tools/DbMigrate/") and path.endswith(".py")):
            return BUILDS.copy()
    return jobs


def pr_jobs(base):
    try:
        # Include both sides of moves, even when code moves into docs/.
        names = subprocess.check_output(
            ["git", "diff", "--name-only", "--no-renames", "-z", "--end-of-options",
             f"{base}...HEAD", "--"],
            cwd=ROOT,
        )
    except (OSError, subprocess.CalledProcessError):
        print("Cannot read PR diff. Running all builds.", file=sys.stderr)
        return BUILDS.copy()
    return select_jobs(os.fsdecode(p) for p in names.split(b"\0") if p)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument("--base", help="PR base commit")
    mode.add_argument("--full", action="store_true", help="Build all targets outside a PR")
    args = parser.parse_args()
    jobs = BUILDS.copy() if args.full else pr_jobs(args.base)
    if not args.full:
        jobs.add("changelog")
    output = "".join(f"{key}={str(key in jobs).lower()}\n"
                     for key in ("dotnet", "rust", "docker", "changelog"))
    if os.environ.get("GITHUB_OUTPUT"):
        with open(os.environ["GITHUB_OUTPUT"], "a", encoding="utf-8", newline="\n") as stream:
            stream.write(output)
    print(output, end="")


if __name__ == "__main__":
    main()
