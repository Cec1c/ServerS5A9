#!/usr/bin/env python3
"""
ServerS5A9 public repository hygiene & sanitization guard.

Scans every tracked/unignored file in the repository (including this script
itself, with zero self-skip) and blocks accidental commits of:
  1. Forbidden binaries, game archives, databases, captures, secrets, or files
     inside build-output / IDE directories (bin/, obj/, target/, __pycache__/,
     .vs/, .vscode/, .idea/, node_modules/);
  2. Oversized files (> 2 MiB);
  3. PEM private keys, common API tokens, or JWTs;
  4. Non-placeholder plaintext passwords in database connection strings/URIs;
  5. Real non-RFC5737 public IPv4 literals (both dotted strings and Rust
     Ipv4Addr::new tuples);
  6. Hardcoded personal Windows drive paths (both single- and double-backslash
     escaped forms) or Unix personal home paths;
  7. Personal consumer email addresses (allowing GitHub noreply & RFC 2606
     example/invalid addresses).

Optional external blocklists can be supplied out-of-repo via
`--extra-pattern-file` without storing any private identifiers in public code.

Exit code 0 = clean, 1 = violations found.
"""

from __future__ import annotations

import argparse
import ipaddress
import pathlib
import re
import subprocess
import sys

DEFAULT_ROOT = pathlib.Path(__file__).resolve().parents[1]
MAX_FILE_BYTES = 2 * 1024 * 1024  # 2 MiB

FORBIDDEN_DIR_SEGMENTS = {
    "bin", "obj", "target", "__pycache__", ".venv", "venv",
    ".vs", ".vscode", ".idea", "node_modules",
}

FORBIDDEN_EXTS = {
    ".pvf", ".npk", ".db", ".sqlite", ".sqlite3",
    ".pfx", ".p12", ".pem", ".key", ".crt", ".cer",
    ".pcap", ".pcapng", ".exe", ".dll", ".so", ".dylib", ".pdb",
    ".zip", ".7z", ".rar", ".log", ".bak", ".dmp", ".pyc", ".pyo",
}

TEXT_EXTS = {
    ".cs", ".csproj", ".slnx", ".rs", ".toml", ".lock", ".py", ".json",
    ".md", ".txt", ".yml", ".yaml", ".html", ".htm", ".js", ".css",
    ".sql", ".bat", ".sh", ".ps1", ".xml", ".config", "",
}

RFC_SAFE_NETS = [
    ipaddress.ip_network("0.0.0.0/8"),
    ipaddress.ip_network("10.0.0.0/8"),
    ipaddress.ip_network("100.64.0.0/10"),      # RFC 6598 CGNAT
    ipaddress.ip_network("127.0.0.0/8"),        # Loopback
    ipaddress.ip_network("169.254.0.0/16"),     # Link-local
    ipaddress.ip_network("172.16.0.0/12"),      # RFC 1918
    ipaddress.ip_network("192.0.2.0/24"),       # RFC 5737 TEST-NET-1
    ipaddress.ip_network("192.168.0.0/16"),     # RFC 1918
    ipaddress.ip_network("198.18.0.0/15"),      # RFC 2544 benchmark
    ipaddress.ip_network("198.51.100.0/24"),    # RFC 5737 TEST-NET-2
    ipaddress.ip_network("203.0.113.0/24"),     # RFC 5737 TEST-NET-3
    ipaddress.ip_network("224.0.0.0/4"),        # Multicast
    ipaddress.ip_network("240.0.0.0/4"),        # Reserved
]
ALLOWED_LITERAL_IPS = {
    "1.0.0.0", "1.0.0.1", "1.1.1.1", "8.8.8.8", "2.0.0.0", "24.9.12.0",
}

# Build generic detector regexes without embedding literal trigger tokens so
# this script itself passes full content scanning with zero self-exclusions.
PEM_RE = re.compile("-" * 5 + r"BEGIN [A-Z0-9 ]*PRIVATE KEY" + "-" * 5)
TOKEN_RE = re.compile(
    r"\b(?:"
    + "gh" + r"p_[A-Za-z0-9]{20,}|"
    + "gh" + r"o_[A-Za-z0-9]{20,}|"
    + "github_" + r"pat_[A-Za-z0-9_]{20,}|"
    + "AK" + r"IA[0-9A-Z]{16}|"
    + "sk" + r"-[A-Za-z0-9]{20,})\b"
)
JWT_RE = re.compile(
    r"\b" + "ey" + r"J[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]{10,}\b"
)

# Database connection string / URI credential detectors.
DB_CONN_CONTEXT_RE = re.compile(
    r"(?i)(?:Server|Host|Data Source|Uid|User Id|Database)\s*="
)
DB_CONN_PWD_RE = re.compile(
    r"(?i)(?:^|[;\s\"'&])(?:pwd|password)\s*=\s*([^\s;\"',`]+)"
)
DB_URI_PWD_RE = re.compile(
    r"(?i)\b(?:mysql|mariadb|postgres|postgresql|mongodb|redis)(?:\+[a-z0-9]+)?://"
    r"[^:@/\s]+:([^@/\s]+)@"
)
DB_PLACEHOLDER_EXACT = {
    "change_me", "changeme", "your_password", "your-password", "db_password",
    "password", "passwd", "example", "placeholder", "dev_pass", "dummy",
    "redacted", "***", "xxx",
}
DB_PLACEHOLDER_WRAPPED_RE = re.compile(
    r"^(?:<[^<>]+>|\$\{[A-Za-z0-9_.-]+\}|\{\{[A-Za-z0-9_.-]+\}\}|%[A-Za-z0-9_.-]+%)$"
)

IPV4_STR_RE = re.compile(r"\b(\d{1,3})\.(\d{1,3})\.(\d{1,3})\.(\d{1,3})\b")
IPV4_RUST_RE = re.compile(
    r"Ipv4Addr::new\(\s*(\d{1,3})\s*,\s*(\d{1,3})\s*,\s*(\d{1,3})\s*,\s*(\d{1,3})\s*\)"
)

# Matches both single-backslash and double-backslash escaped Windows drive-letter
# paths in source files, JSON, and C# string literals.
WIN_DRIVE_RE = re.compile(
    r"(?<![A-Za-z0-9_])[C-Zc-z]:\\{1,2}[^\s\"'<>|;,)\\][^\s\"'<>|;,)]*"
)
UNIX_PERSONAL_RE = re.compile(
    r"(?<![A-Za-z0-9_])/(?:root|home/[A-Za-z0-9_.-]+)/[^\s\"'<>|;,)]*"
)

CONSUMER_EMAIL_RE = re.compile(
    r"\b[A-Za-z0-9._%+-]+@(?:qq|163|126|sina|sohu|foxmail|gmail|outlook|hotmail|icloud|protonmail)\.com\b",
    re.I,
)


def is_allowed_ipv4(a: int, b: int, c: int, d: int) -> bool:
    if any(x < 0 or x > 255 for x in (a, b, c, d)):
        return True
    s = f"{a}.{b}.{c}.{d}"
    if s in ALLOWED_LITERAL_IPS:
        return True
    addr = ipaddress.IPv4Address(s)
    return any(addr in net for net in RFC_SAFE_NETS)


def is_allowed_db_password(value: str, rel_path: str) -> bool:
    val = value.strip()
    if not val:
        return True
    if DB_PLACEHOLDER_WRAPPED_RE.match(val):
        return True
    lower = val.lower()
    if lower in DB_PLACEHOLDER_EXACT:
        return True
    if lower == "test" and "/selftests/" in f"/{rel_path.lower()}/":
        return True
    return False


def mask_ip(a: int, d: int) -> str:
    return f"{a}.***.***.{d}"


def collect_candidate_files(root: pathlib.Path) -> list[pathlib.Path]:
    """Enumerate files to scan.

    In a Git repository, scan all tracked files plus unignored untracked files:
    this respects local ignored build caches while immediately catching any
    accidentally staged/tracked file inside bin/, obj/, target/, or __pycache__/.
    In a non-Git directory (e.g., standalone synthetic fixture checks), walk all
    files without skipping build directories so forbidden directories are caught.
    """
    if (root / ".git").exists():
        try:
            tracked = subprocess.check_output(
                ["git", "-C", str(root), "ls-files", "-z"],
                stderr=subprocess.DEVNULL,
            ).split(b"\0")
            others = subprocess.check_output(
                ["git", "-C", str(root), "ls-files", "--others", "--exclude-standard", "-z"],
                stderr=subprocess.DEVNULL,
            ).split(b"\0")
            rel_set = {
                raw.decode("utf-8", errors="surrogateescape")
                for raw in tracked + others
                if raw
            }
            files = []
            for rel in sorted(rel_set):
                p = root / rel
                if p.is_file():
                    files.append(p)
            return files
        except (OSError, subprocess.CalledProcessError):
            pass

    return [
        p
        for p in sorted(root.rglob("*"))
        if p.is_file() and ".git" not in p.relative_to(root).parts
    ]


def load_extra_patterns(pattern_file: pathlib.Path | None) -> list[re.Pattern[str]]:
    if pattern_file is None:
        return []
    compiled: list[re.Pattern[str]] = []
    for raw in pattern_file.read_text(encoding="utf-8").splitlines():
        line = raw.strip()
        if not line or line.startswith("#"):
            continue
        compiled.append(re.compile(line, re.I))
    return compiled


def scan_repository(
    root: pathlib.Path,
    extra_patterns: list[re.Pattern[str]] | None = None,
) -> tuple[int, list[str]]:
    violations: list[str] = []
    files = collect_candidate_files(root)
    extras = extra_patterns or []

    for path in files:
        rel_parts = path.relative_to(root).parts
        rel = path.relative_to(root).as_posix()

        if any(part.lower() in FORBIDDEN_DIR_SEGMENTS for part in rel_parts[:-1]):
            violations.append(f"[FORBIDDEN_DIR] {rel}")

        ext = path.suffix.lower()
        name_lower = path.name.lower()
        if ext in FORBIDDEN_EXTS or name_lower.endswith(".private.json") or (
            (name_lower == ".env" or name_lower.startswith(".env."))
            and name_lower != ".env.example"
        ):
            violations.append(f"[FORBIDDEN_FILE] {rel}")

        size = path.stat().st_size
        if size > MAX_FILE_BYTES:
            violations.append(
                f"[OVERSIZED_FILE] {rel} ({size:,} bytes > {MAX_FILE_BYTES:,} bytes)"
            )

        if ext not in TEXT_EXTS:
            continue

        try:
            text = path.read_text(encoding="utf-8", errors="ignore")
        except OSError as exc:
            violations.append(f"[READ_ERROR] {rel}: {exc}")
            continue

        for lineno, line in enumerate(text.splitlines(), 1):
            if PEM_RE.search(line):
                violations.append(f"[PEM_KEY] {rel}:{lineno}")
            if TOKEN_RE.search(line):
                violations.append(f"[API_TOKEN] {rel}:{lineno}")
            if JWT_RE.search(line):
                violations.append(f"[JWT] {rel}:{lineno}")
            if DB_CONN_CONTEXT_RE.search(line):
                for m in DB_CONN_PWD_RE.finditer(line):
                    if not is_allowed_db_password(m.group(1), rel):
                        violations.append(f"[DB_CONN_PASSWORD] {rel}:{lineno}")
            for m in DB_URI_PWD_RE.finditer(line):
                if not is_allowed_db_password(m.group(1), rel):
                    violations.append(f"[DB_URI_PASSWORD] {rel}:{lineno}")
            for m in IPV4_STR_RE.finditer(line):
                a, b, c, d = (int(m.group(i)) for i in range(1, 5))
                if not is_allowed_ipv4(a, b, c, d):
                    violations.append(
                        f"[PUBLIC_IPV4] {rel}:{lineno} ({mask_ip(a, d)})"
                    )
            for m in IPV4_RUST_RE.finditer(line):
                a, b, c, d = (int(m.group(i)) for i in range(1, 5))
                if not is_allowed_ipv4(a, b, c, d):
                    violations.append(
                        f"[PUBLIC_IPV4_RUST] {rel}:{lineno} ({mask_ip(a, d)})"
                    )
            for m in WIN_DRIVE_RE.finditer(line):
                violations.append(
                    f"[WIN_DRIVE_PATH] {rel}:{lineno} ({m.group(0)[:60]})"
                )
            for m in UNIX_PERSONAL_RE.finditer(line):
                violations.append(
                    f"[UNIX_PERSONAL_PATH] {rel}:{lineno} ({m.group(0)[:60]})"
                )
            if CONSUMER_EMAIL_RE.search(line):
                violations.append(f"[PERSONAL_EMAIL] {rel}:{lineno}")
            for pat in extras:
                if pat.search(line):
                    violations.append(f"[EXTRA_PATTERN] {rel}:{lineno}")

    return len(files), violations


def main() -> int:
    parser = argparse.ArgumentParser(
        description="Public repository hygiene & sanitization guard for ServerS5A9"
    )
    parser.add_argument(
        "--root",
        type=pathlib.Path,
        default=DEFAULT_ROOT,
        help="Repository or directory root to scan (defaults to repo root)",
    )
    parser.add_argument(
        "--extra-pattern-file",
        type=pathlib.Path,
        default=None,
        help="Optional out-of-repo file with one case-insensitive regex per line",
    )
    args = parser.parse_args()

    root = args.root.resolve()
    extras = load_extra_patterns(args.extra_pattern_file)
    scanned_files, violations = scan_repository(root, extras)

    if violations:
        print(
            f"FAIL: {len(violations)} public hygiene violation(s) across {scanned_files} files:",
            file=sys.stderr,
        )
        for v in violations[:100]:
            print(f"  - {v}", file=sys.stderr)
        if len(violations) > 100:
            print(f"  ... (+{len(violations) - 100} more)", file=sys.stderr)
        return 1

    print(
        f"PASS: public hygiene check clean ({scanned_files} files scanned, 0 violations)"
    )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
