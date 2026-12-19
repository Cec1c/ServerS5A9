#!/usr/bin/env python3
"""Check release notes and, for a PR, require an append-only change."""

import argparse
from datetime import datetime
import os
from pathlib import Path
import re
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[1]
LIMIT = 16 * 1024
NAME = re.compile(r"([0-9]{8})-[a-z0-9]+(?:-[a-z0-9]+)*\.(fix|feature|change|docs)\.md")


def validate(path):
    match = NAME.fullmatch(path.name)
    if not match:
        return ["invalid fragment name"]
    try:
        datetime.strptime(match[1], "%Y%m%d")
    except ValueError:
        return ["invalid calendar date"]
    if path.is_symlink() or not path.is_file():
        return ["expected a regular file"]
    if path.stat().st_size > LIMIT:
        return ["fragment exceeds 16 KiB"]
    try:
        text = path.read_bytes().decode("utf-8")
    except UnicodeDecodeError:
        return ["expected UTF-8"]
    errors = []
    if "\r" in text or not text.endswith("\n"):
        errors.append("use LF with a final newline")
    if re.search(r"(?m)^[ \t]*(?:<{7}|={7}|>{7}|\|{7})", text):
        errors.append("unresolved merge marker")

    # A small front matter subset keeps this check dependency-free.
    header = re.match(r"\A---\n(.*?)\n---(?:\n|\Z)", text, re.S)
    if not header:
        return errors + ["missing YAML front matter"]
    categories = re.findall(r"(?m)^category:[ \t]+([^\n]+)$", header[1])
    category = categories[0].split("#", 1)[0].strip() if len(categories) == 1 else ""
    if not category.strip(" \t'\"") or category.lower() in {"null", "~", "[]", "{}"}:
        errors.append("expected one nonempty category")
    body = text[header.end():]
    if not re.search(r"(?m)^#[ \t]+\S", body):
        errors.append("missing title")
    for title in ("变更", "验证"):
        section = re.search(rf"^##[ \t]+{title}[ \t]*\n(.*?)(?=^#{{1,2}}[ \t]|\Z)", body, re.M | re.S)
        if not section or not section[1].strip():
            errors.append(f"missing or empty section: {title}")
    return errors


def check_changes(root, base, valid):
    # Include staged additions for local checks, and expose renames as D+A.
    ancestor = subprocess.check_output(
        ["git", "merge-base", "--", base, "HEAD"], cwd=root, text=True
    ).strip()
    diff = subprocess.check_output(
        ["git", "diff", "--name-status", "--no-renames", "-z", ancestor, "--", "changelog.d/"],
        cwd=root,
    )
    fields = os.fsdecode(diff).split("\0")
    errors = []
    added = False
    for status, name in zip(fields[::2], fields[1::2]):
        if name == "changelog.d/README.md":
            continue
        if status != "A":
            errors.append(f"{name}: historical fragments cannot change ({status})")
        elif name in valid:
            added = True
    if not added:
        errors.append("add and stage at least one valid changelog.d fragment")
    return errors


def check(root, base=None):
    directory = root / "changelog.d"
    if directory.is_symlink() or not directory.is_dir():
        return ["missing changelog.d directory or unexpected symlink"]
    valid = set()
    errors = []
    for path in sorted(directory.iterdir()):
        if path.name == "README.md":
            continue
        problems = validate(path)
        name = path.relative_to(root).as_posix()
        if not problems:
            valid.add(name)
        errors.extend(f"{name}: {problem}" for problem in problems)
    if base is not None:
        if not base.strip():
            return errors + ["expected a nonempty base revision"]
        errors.extend(check_changes(root, base, valid))
    return errors


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--base", help="also enforce PR additions and historical immutability")
    args = parser.parse_args()
    try:
        errors = check(ROOT, args.base)
    except (OSError, subprocess.CalledProcessError) as error:
        print(f"Cannot verify changelog: {error}", file=sys.stderr)
        return 1
    if errors:
        print(*errors, sep="\n", file=sys.stderr)
        return 1
    print("PASS: changelog fragments")
    return 0


if __name__ == "__main__":
    sys.exit(main())
