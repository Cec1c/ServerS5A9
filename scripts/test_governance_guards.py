"""Exercise PR guards with synthetic data and an isolated Git history."""

from pathlib import Path
import subprocess
import tempfile
import unittest
from unittest.mock import patch

import check_changelog_fragments as notes
import check_public_hygiene as hygiene
import ci_scope


class ScopeTests(unittest.TestCase):
    def test_docs_only(self):
        self.assertEqual(ci_scope.select_jobs([
            "docs/diagram.svg", "README.md", ".github/ISSUE_TEMPLATE/question.yml",
            ".github/PULL_REQUEST_TEMPLATE.md", "changelog.d/README.md",
        ]), set())

    def test_build_inputs(self):
        for path in ("Server/Main.cs", "Tools/ArchitectureCheck/App.cs", "Tools/PvfLib/Lib.cs",
                     "global.json", "ServerS5A9.slnx"):
            with self.subTest(path=path):
                self.assertEqual(ci_scope.select_jobs([path]), {"dotnet", "docker"})
        rust = "Tools/PartyRelaySidecar/src/main.rs"
        self.assertEqual(ci_scope.select_jobs([rust]), {"rust", "docker"})
        self.assertEqual(ci_scope.select_jobs([rust, "Server/App.cs"]), ci_scope.BUILDS)
        for path in ("Dockerfile", ".dockerignore", ".env.example", "docker-compose.yml",
                     "docker/entrypoint.sh", "start-server.bat", "start-server.sh"):
            with self.subTest(path=path):
                self.assertEqual(ci_scope.select_jobs([path]), {"docker"})

    def test_unknown_and_workflow_changes_require_every_build(self):
        for path in ("new.cs", "new/tool.py", ".github/workflows/ci.yml", "scripts/ci_scope.py"):
            with self.subTest(path=path):
                self.assertEqual(ci_scope.select_jobs(["README.md", path]), ci_scope.BUILDS)

    def test_diff_failure_requires_every_build(self):
        with patch("ci_scope.subprocess.check_output", side_effect=subprocess.CalledProcessError(1, "git")):
            self.assertEqual(ci_scope.pr_jobs("missing"), ci_scope.BUILDS)


NOTE = """---
category: 功能修复
---

# 修复文档链接

## 变更

更新链接。

## 验证

检查链接目标。
""".encode("utf-8")


class Fixture(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)


class FragmentTests(Fixture):
    def setUp(self):
        super().setUp()
        directory = self.root / "changelog.d"
        directory.mkdir()
        (directory / "README.md").write_text("Guide", encoding="utf-8")
        self.old = directory / "20261201-link.fix.md"
        self.old.write_bytes(NOTE)
        self.new = directory / "20261219-new-1.change.md"

    def test_scan(self):
        self.assertEqual(notes.check(self.root), [])
        self.assertTrue(notes.check(self.root, ""))
        self.old.write_bytes(NOTE + b"x" * (notes.LIMIT - len(NOTE) - 1) + b"\n")
        self.assertEqual(notes.check(self.root), [])

    def test_bad_content(self):
        for data in (NOTE.replace(b"category:", b"missing:"), NOTE.replace(b"# ", b""),
                     NOTE.replace("功能修复".encode(), b"null"),
                     NOTE.split("## 验证".encode())[0], NOTE.replace("更新链接。".encode(), b" "),
                     NOTE.replace("检查链接目标。".encode(), b""), NOTE.rstrip(),
                     NOTE.replace(b"\n", b"\r\n"), NOTE + b"\xff\n", NOTE + b"<<<<<<< HEAD\n",
                     NOTE + b"x" * notes.LIMIT + b"\n"):
            with self.subTest(data=data[:60]):
                self.new.write_bytes(data)
                self.assertTrue(notes.check(self.root))

    def test_names(self):
        for name in ("20260229-note.fix.md", "20261219-Typo.docs.md", "20261219-a--b.change.md",
                     "20261219-x.other.md", "note.md"):
            with self.subTest(name=name):
                path = self.old.with_name(name)
                path.write_bytes(NOTE)
                self.assertTrue(notes.validate(path))

    def git(self, *args):
        subprocess.run(["git", "-c", "user.name=Fixture", "-c", "user.email=ci@example.invalid",
                        "-c", "commit.gpgsign=false", "-c", "core.autocrlf=false", *args],
                       cwd=self.root, check=True, stdout=subprocess.DEVNULL)

    def test_append_only_history(self):
        self.git("init", "-q")
        self.git("config", "core.autocrlf", "false")
        self.git("add", ".")
        self.git("commit", "-qm", "base")
        self.assertTrue(notes.check(self.root, "HEAD"))
        self.new.write_bytes(NOTE)
        self.git("add", ".")
        self.assertEqual(notes.check(self.root, "HEAD"), [])
        self.git("commit", "-qm", "add note")
        self.assertEqual(notes.check(self.root, "HEAD~1"), [])
        self.old.write_bytes(NOTE + b"new\n")
        self.assertTrue(notes.check(self.root, "HEAD~1"))
        self.old.unlink()
        self.assertTrue(notes.check(self.root, "HEAD~1"))


class HygieneTests(Fixture):
    def test_documentation_address(self):
        (self.root / "example.md").write_bytes(b"192.0.2.1\n")
        self.assertEqual(hygiene.scan_repository(self.root), (1, []))

    def test_disallowed_file_and_synthetic_token(self):
        (self.root / "sample.pvf").touch()
        (self.root / "example.md").write_bytes(b"gh" + b"p_" + b"x" * 24)
        _, errors = hygiene.scan_repository(self.root)
        self.assertTrue(any("[FORBIDDEN_FILE]" in e for e in errors))
        self.assertTrue(any("[API_TOKEN]" in e for e in errors))


if __name__ == "__main__":
    unittest.main()
