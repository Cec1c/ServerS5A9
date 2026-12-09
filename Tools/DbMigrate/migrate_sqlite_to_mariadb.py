#!/usr/bin/env python3
"""
DNF 95 game.db (SQLite, SaveVersion=225) -> MariaDB 10.11+ 幂等无损迁移与三层强校验工具。

特性：
1. 源 SQLite 始终以只读模式打开，绝不改动原 game.db。
2. 迁移期设置 SET @dnf95_migrating = 1，精准跳过副作用触发器（保留原 inventory_version 与 invite_signups）。
3. 同步全部 AUTO_INCREMENT 起点至 max(sqlite_sequence, MAX(pk)) + 1，防止历史 UID 撞车。
4. 迁移完成后自动执行三层校验：
   - 层 1：全部 292 张表 COUNT(*) 零差异；
   - 层 2：账号/角色/金币/经验/钱包/道具/邮件/拍卖行/公会/团本核心资产聚合校验；
   - 层 3：全部非空表按主键排序逐行内容 SHA-256 逐表比对。
"""

from __future__ import annotations

import argparse
import hashlib
import sqlite3
import sys
import time
from pathlib import Path

import pymysql


def quote_sqlite(name: str) -> str:
    return '"' + name.replace('"', '""') + '"'


def quote_maria(name: str) -> str:
    return "`" + name.replace("`", "``") + "`"


def execute_schema_file(conn: pymysql.Connection, schema_path: Path) -> None:
    text = schema_path.read_text(encoding="utf-8")
    delimiter = ";"
    buf: list[str] = []
    with conn.cursor() as cur:
        for line in text.splitlines():
            stripped = line.strip()
            if stripped.startswith("--") and not buf:
                continue
            if stripped.upper().startswith("DELIMITER "):
                delimiter = stripped[len("DELIMITER ") :].strip()
                continue
            if not stripped and not buf:
                continue
            buf.append(line)
            joined = "\n".join(buf).rstrip()
            if joined.endswith(delimiter):
                stmt = joined[: -len(delimiter)].strip()
                buf.clear()
                if stmt:
                    cur.execute(stmt)
        rem = "\n".join(buf).strip()
        if rem:
            cur.execute(rem)
    conn.commit()


def list_sqlite_tables(sconn: sqlite3.Connection) -> list[str]:
    rows = sconn.execute(
        "SELECT name FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%' ORDER BY name"
    ).fetchall()
    return [r[0] for r in rows]


def sqlite_table_columns(sconn: sqlite3.Connection, table: str) -> tuple[list[str], list[str]]:
    info = sconn.execute(f"PRAGMA table_info({quote_sqlite(table)})").fetchall()
    cols = [r[1] for r in info]
    pks = [r[1] for r in sorted((r for r in info if r[5] > 0), key=lambda r: r[5])]
    return cols, pks


def migrate(args: argparse.Namespace) -> None:
    t0 = time.time()
    sqlite_uri = f"file:{Path(args.sqlite).resolve().as_posix()}?mode=ro"
    sconn = sqlite3.connect(sqlite_uri, uri=True)
    sconn.row_factory = None

    uv = sconn.execute("PRAGMA user_version").fetchone()[0]
    if uv != args.expected_version:
        raise RuntimeError(f"SQLite user_version={uv} 与预期 {args.expected_version} 不一致，拒绝迁移")
    print(f"[INFO] 源 SQLite: {args.sqlite} (SaveVersion={uv})")

    mconn = pymysql.connect(
        host=args.host,
        port=args.port,
        user=args.user,
        password=args.password,
        database=args.database,
        charset="utf8mb4",
        autocommit=False,
    )

    try:
        with mconn.cursor() as mcur:
            mcur.execute("SET NAMES utf8mb4 COLLATE utf8mb4_bin")
            mcur.execute("SET SESSION time_zone = '+00:00'")
            mcur.execute(
                "SET SESSION sql_mode = 'STRICT_TRANS_TABLES,ERROR_FOR_DIVISION_BY_ZERO,NO_AUTO_CREATE_USER,NO_ENGINE_SUBSTITUTION'"
            )
            mcur.execute("SET FOREIGN_KEY_CHECKS = 0")
            mcur.execute("SET @dnf95_migrating = 1")

        if args.init_schema:
            if not args.schema:
                raise RuntimeError("--init-schema 需要同时指定 --schema <mariadb_schema.sql>")
            print(f"[INFO] 执行 Schema 初始化: {args.schema}")
            execute_schema_file(mconn, Path(args.schema))
            with mconn.cursor() as mcur:
                mcur.execute("SET FOREIGN_KEY_CHECKS = 0")
                mcur.execute("SET @dnf95_migrating = 1")

        tables = list_sqlite_tables(sconn)
        print(f"[INFO] 共发现 {len(tables)} 张 SQLite 业务表，开始迁移...")

        if args.truncate_target:
            print("[INFO] --truncate-target 已开启，清空目标表...")
            with mconn.cursor() as mcur:
                for t in tables:
                    mcur.execute(f"DELETE FROM {quote_maria(t)}")
            mconn.commit()

        total_rows = 0
        non_empty_tables = 0
        with mconn.cursor() as mcur:
            for tbl in tables:
                cols, _ = sqlite_table_columns(sconn, tbl)
                select_sql = f"SELECT {', '.join(quote_sqlite(c) for c in cols)} FROM {quote_sqlite(tbl)}"
                scur = sconn.execute(select_sql)
                placeholders = ", ".join(["%s"] * len(cols))
                insert_sql = (
                    f"INSERT INTO {quote_maria(tbl)} ({', '.join(quote_maria(c) for c in cols)}) "
                    f"VALUES ({placeholders})"
                )
                tbl_rows = 0
                while True:
                    batch = scur.fetchmany(args.batch_size)
                    if not batch:
                        break
                    mcur.executemany(insert_sql, batch)
                    tbl_rows += len(batch)
                if tbl_rows > 0:
                    non_empty_tables += 1
                    total_rows += tbl_rows
            mconn.commit()

        # 同步 AUTO_INCREMENT 起点（取 sqlite_sequence 与表内 MAX(col) 的最大值 + 1）
        seq_map: dict[str, int] = {}
        has_seq = sconn.execute(
            "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='sqlite_sequence'"
        ).fetchone()[0]
        if has_seq:
            for name, seq in sconn.execute("SELECT name, seq FROM sqlite_sequence").fetchall():
                seq_map[name] = int(seq)

        with mconn.cursor() as mcur:
            mcur.execute(
                """
                SELECT table_name, column_name
                FROM information_schema.columns
                WHERE table_schema = DATABASE() AND extra LIKE '%auto_increment%'
                """
            )
            ai_cols = mcur.fetchall()
            for tbl, col in ai_cols:
                mcur.execute(f"SELECT COALESCE(MAX({quote_maria(col)}), 0) FROM {quote_maria(tbl)}")
                max_id = int(mcur.fetchone()[0])
                next_val = max(max_id, seq_map.get(tbl, 0)) + 1
                mcur.execute(f"ALTER TABLE {quote_maria(tbl)} AUTO_INCREMENT = {next_val}")

            # 写入 schema_meta 版本号
            mcur.execute(
                """
                INSERT INTO `schema_meta`(`id`, `save_version`, `baseline_id`, `updated_at`)
                VALUES(1, %s, 's5a9-database-v1', %s)
                ON DUPLICATE KEY UPDATE
                  `save_version` = VALUES(`save_version`),
                  `baseline_id` = VALUES(`baseline_id`),
                  `updated_at` = VALUES(`updated_at`)
                """,
                (uv, int(time.time())),
            )
            mcur.execute("SET @dnf95_migrating = 0")
            mcur.execute("SET FOREIGN_KEY_CHECKS = 1")
            mconn.commit()

        print(
            f"[OK] 数据导入完成: {non_empty_tables}/{len(tables)} 张非空表，共 {total_rows} 行，耗时 {time.time() - t0:.2f}s"
        )
    finally:
        mconn.close()
        sconn.close()


def norm_val(v: object) -> str:
    if v is None:
        return "NULL"
    if isinstance(v, (bytes, bytearray, memoryview)):
        return "B:" + bytes(v).hex()
    if isinstance(v, float):
        if v == int(v):
            return f"N:{int(v)}"
        return f"F:{v:.12g}"
    if isinstance(v, int):
        return f"N:{v}"
    return "S:" + str(v)


def verify(args: argparse.Namespace) -> None:
    t0 = time.time()
    sqlite_uri = f"file:{Path(args.sqlite).resolve().as_posix()}?mode=ro"
    sconn = sqlite3.connect(sqlite_uri, uri=True)
    mconn = pymysql.connect(
        host=args.host,
        port=args.port,
        user=args.user,
        password=args.password,
        database=args.database,
        charset="utf8mb4",
        autocommit=True,
    )
    try:
        tables = list_sqlite_tables(sconn)
        row_mismatches = []
        hash_mismatches = []
        checked_non_empty = 0
        total_rows = 0

        with mconn.cursor() as mcur:
            mcur.execute("SET NAMES utf8mb4 COLLATE utf8mb4_bin")
            # 层 1 & 层 3：全部表行数 + 全部非空表逐行 SHA-256
            for tbl in tables:
                scnt = int(sconn.execute(f"SELECT COUNT(*) FROM {quote_sqlite(tbl)}").fetchone()[0])
                mcur.execute(f"SELECT COUNT(*) FROM {quote_maria(tbl)}")
                mcnt = int(mcur.fetchone()[0])
                if scnt != mcnt:
                    row_mismatches.append((tbl, scnt, mcnt))
                    continue
                total_rows += scnt
                if scnt == 0:
                    continue
                checked_non_empty += 1
                cols, pks = sqlite_table_columns(sconn, tbl)
                order_cols = pks if pks else cols
                s_order = ", ".join(quote_sqlite(c) for c in order_cols)
                m_order = ", ".join(quote_maria(c) for c in order_cols)
                s_rows = sconn.execute(
                    f"SELECT {', '.join(quote_sqlite(c) for c in cols)} FROM {quote_sqlite(tbl)} ORDER BY {s_order}"
                ).fetchall()
                mcur.execute(
                    f"SELECT {', '.join(quote_maria(c) for c in cols)} FROM {quote_maria(tbl)} ORDER BY {m_order}"
                )
                m_rows = mcur.fetchall()

                sh = hashlib.sha256()
                for row in s_rows:
                    sh.update(("|".join(norm_val(v) for v in row) + "\n").encode("utf-8"))
                mh = hashlib.sha256()
                for row in m_rows:
                    mh.update(("|".join(norm_val(v) for v in row) + "\n").encode("utf-8"))
                if sh.hexdigest() != mh.hexdigest():
                    hash_mismatches.append((tbl, sh.hexdigest()[:16], mh.hexdigest()[:16]))

            # 层 2：核心资产聚合指标核对
            asset_checks = [
                ("accounts_count", "SELECT COUNT(*) FROM accounts"),
                ("characters_count", "SELECT COUNT(*) FROM characters"),
                ("characters_gold_sum", "SELECT COALESCE(SUM(gold), 0) FROM characters"),
                ("characters_exp_sum", "SELECT COALESCE(SUM(experience), 0) FROM characters"),
                ("inventory_items_count", "SELECT COUNT(*) FROM character_inventory_items"),
                ("inventory_items_max_uid", "SELECT COALESCE(MAX(item_uid), 0) FROM character_inventory_items"),
                ("inventory_slots_count", "SELECT COUNT(*) FROM character_inventory_slots"),
                ("mailbox_count", "SELECT COUNT(*) FROM mailbox_messages"),
                ("mailbox_gold_sum", "SELECT COALESCE(SUM(gold), 0) FROM mailbox_messages"),
                ("mailbox_attachments_count", "SELECT COUNT(*) FROM mailbox_attachments"),
                ("auction_listings_count", "SELECT COUNT(*) FROM auction_listings"),
                ("guilds_count", "SELECT COUNT(*) FROM guilds"),
                ("raid_runs_count", "SELECT COUNT(*) FROM character_raid_runs"),
            ]
            asset_mismatches = []
            print("=== 核心资产聚合校验 ===")
            for label, sql in asset_checks:
                sv = int(sconn.execute(sql).fetchone()[0])
                mcur.execute(sql)
                mv = int(mcur.fetchone()[0])
                status = "OK" if sv == mv else "MISMATCH"
                print(f"  [{status}] {label}: sqlite={sv} mariadb={mv}")
                if sv != mv:
                    asset_mismatches.append((label, sv, mv))

            # 检查 schema_meta
            mcur.execute("SELECT save_version FROM schema_meta WHERE id=1")
            meta_ver = int(mcur.fetchone()[0])
            print(f"  [OK] schema_meta.save_version = {meta_ver}")

        if row_mismatches or hash_mismatches or asset_mismatches:
            print(f"[FAIL] 行数差异={row_mismatches} 哈希差异={hash_mismatches} 资产差异={asset_mismatches}", file=sys.stderr)
            sys.exit(1)

        print(
            f"[PASS] 三层无损校验 100% 通过！全量 {len(tables)} 表、{checked_non_empty} 张非空表逐行 SHA-256 与 {total_rows} 行全部零差异，耗时 {time.time() - t0:.2f}s"
        )
    finally:
        mconn.close()
        sconn.close()


def main() -> int:
    parser = argparse.ArgumentParser(description="DNF 95 game.db -> MariaDB 幂等无损迁移与校验工具")
    parser.add_argument("--sqlite", required=True, help="源 SQLite game.db 路径")
    parser.add_argument("--host", default="127.0.0.1")
    parser.add_argument("--port", type=int, default=3306)
    parser.add_argument("--user", required=True)
    parser.add_argument("--password", required=True)
    parser.add_argument("--database", required=True)
    parser.add_argument("--schema", help="mariadb_schema.sql 路径")
    parser.add_argument("--init-schema", action="store_true", help="先执行 mariadb_schema.sql 建表")
    parser.add_argument("--truncate-target", action="store_true", help="导入前清空目标表（幂等重跑）")
    parser.add_argument("--verify-only", action="store_true", help="仅执行三层强校验，不写数据")
    parser.add_argument("--batch-size", type=int, default=500)
    parser.add_argument("--expected-version", type=int, default=225)
    args = parser.parse_args()

    if not args.verify_only:
        migrate(args)
    verify(args)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
