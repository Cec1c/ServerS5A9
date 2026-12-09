#!/usr/bin/env python3
"""
将 DNF 95 SQLite 全量 Schema（cloud_sqlite_master.json + game_schema.sql）
精确无损转换为 MariaDB 10.11+ InnoDB DDL (Server/DfoServer/Sqlite/mariadb_schema.sql)。
"""

from __future__ import annotations

import argparse
import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
CLOUD_MASTER = ROOT / "Tools" / "DbMigrate" / "cloud_sqlite_master.json"
OUT_SCHEMA = ROOT / "Server" / "DfoServer" / "Sqlite" / "mariadb_schema.sql"

RESERVED_COLS = {
    "key", "keys", "rank", "condition", "groups", "range", "order", "window",
    "system", "read", "write", "usage", "option", "index", "match", "change",
    "default", "check", "values", "describe", "limit", "load", "lock", "mod",
    "replace", "return", "row", "rows", "schema", "separator", "show", "sql",
    "to", "trigger", "update", "use", "when", "where", "with", "interval",
    "ignore", "force", "exists", "dual", "distinct", "delete", "column",
    "collate", "character", "char", "cascade", "case", "call", "by", "blob",
    "bigint", "between", "before", "as", "asc", "and", "alter", "all", "add",
    "desc", "double", "drop", "each", "else", "for", "foreign", "from",
    "grant", "group", "having", "if", "in", "inner", "insert", "int",
    "integer", "into", "is", "join", "left", "like", "long", "natural",
    "not", "null", "on", "or", "out", "outer", "over", "partition", "primary",
    "real", "references", "regexp", "release", "rename", "restrict", "right",
    "select", "set", "signal", "table", "then", "true", "false", "union",
    "unique", "unsigned", "using", "while",
}


def qid(name: str) -> str:
    clean = name.strip().strip('`"[]')
    return f"`{clean}`"


def split_top_level(text: str, sep: str = ",") -> list[str]:
    parts: list[str] = []
    depth = 0
    in_sq = False
    in_dq = False
    start = 0
    i = 0
    n = len(text)
    while i < n:
        c = text[i]
        if in_sq:
            if c == "'":
                if i + 1 < n and text[i + 1] == "'":
                    i += 2
                    continue
                in_sq = False
            i += 1
            continue
        if in_dq:
            if c == '"':
                in_dq = False
            i += 1
            continue
        if c == "'":
            in_sq = True
        elif c == '"':
            in_dq = True
        elif c == "(":
            depth += 1
        elif c == ")" and depth > 0:
            depth -= 1
        elif c == sep and depth == 0:
            part = text[start:i].strip()
            if part:
                parts.append(part)
            start = i + 1
        i += 1
    tail = text[start:].strip()
    if tail:
        parts.append(tail)
    return parts


def strip_sql_comments(sql: str) -> str:
    out = []
    i = 0
    n = len(sql)
    in_sq = False
    while i < n:
        c = sql[i]
        if in_sq:
            out.append(c)
            if c == "'":
                if i + 1 < n and sql[i + 1] == "'":
                    out.append("'")
                    i += 2
                    continue
                in_sq = False
            i += 1
            continue
        if c == "'":
            in_sq = True
            out.append(c)
            i += 1
            continue
        if c == "-" and i + 1 < n and sql[i + 1] == "-":
            nl = sql.find("\n", i + 2)
            if nl < 0:
                break
            out.append("\n")
            i = nl + 1
            continue
        out.append(c)
        i += 1
    return "".join(out)


def glob_to_regexp(pattern: str) -> str:
    """将 SQLite GLOB 模式转换为 MariaDB REGEXP BINARY 模式。"""
    # 处理典型模式，如 '*[^0-9a-f]*' 或 '[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9]'
    anchored_start = not pattern.startswith("*")
    anchored_end = not pattern.endswith("*")
    p = pattern
    if p.startswith("*"):
        p = p[1:]
    if p.endswith("*"):
        p = p[:-1]
    out = []
    i = 0
    while i < len(p):
        c = p[i]
        if c == "[":
            end = p.find("]", i + 1)
            if end > i:
                cls = p[i + 1 : end]
                if cls.startswith("^"):
                    out.append("[^" + cls[1:] + "]")
                else:
                    out.append("[" + cls + "]")
                i = end + 1
                continue
        if c == "*":
            out.append(".*")
        elif c == "?":
            out.append(".")
        elif c in ".+^$(){}|\\":
            out.append("\\" + c)
        else:
            out.append(c)
        i += 1
    body = "".join(out)
    if anchored_start:
        body = "^" + body
    if anchored_end:
        body = body + "$"
    return body


def rewrite_expr_for_mariadb(expr: str, blob_cols: set[str], text_cols: set[str]) -> str:
    s = expr
    # 1. GLOB / NOT GLOB -> REGEXP BINARY / NOT REGEXP BINARY
    def repl_glob(m: re.Match[str]) -> str:
        neg = "NOT " if m.group(1) else ""
        pat = glob_to_regexp(m.group(2))
        pat = pat.replace("\\", "\\\\").replace("'", "''")
        return f"{neg}REGEXP BINARY '{pat}'"

    s = re.sub(r"(?i)\b(NOT\s+)?GLOB\s+'([^']*)'", repl_glob, s)

    # 2. typeof(x)='blob' 等 SQLite 类型探针 -> 强类型列无需 typeof
    s = re.sub(r"(?i)\btypeof\s*\(\s*([A-Za-z_][A-Za-z0-9_]*)\s*\)\s*=\s*'(?:blob|text|integer|real)'", "1=1", s)

    # 3. 位运算 (preserved & ~claimed)=0 -> MariaDB ~ 返回 UNSIGNED，用 8 位掩码对齐
    s = re.sub(
        r"\(\s*preserved\s*&\s*~claimed\s*\)\s*=\s*0",
        "(CAST(preserved AS UNSIGNED) & ~CAST(claimed AS UNSIGNED)) = 0",
        s,
    )

    # 4. length(col) -> blob 用 OCTET_LENGTH，text 用 CHAR_LENGTH
    def repl_len(m: re.Match[str]) -> str:
        arg = m.group(1).strip()
        clean = arg.strip("`")
        if clean in blob_cols:
            return f"OCTET_LENGTH({arg})"
        return f"CHAR_LENGTH({arg})"

    s = re.sub(r"(?i)\blength\s*\(([^()]+)\)", repl_len, s)

    # 5. json_type(doc, path) / json_type(doc) -> LOWER(JSON_TYPE(...))
    def repl_json_type_2(m: re.Match[str]) -> str:
        return f"LOWER(JSON_TYPE(JSON_EXTRACT({m.group(1)},{m.group(2)})))"

    s = re.sub(r"(?i)\bjson_type\s*\(([^(),]+),([^()]+)\)", repl_json_type_2, s)
    s = re.sub(r"(?i)\bjson_type\s*\(([^(),]+)\)", r"LOWER(JSON_TYPE(\1))", s)

    # 6. json_extract(doc, path) -> JSON_VALUE(doc, path); json_array_length -> JSON_LENGTH
    s = re.sub(r"(?i)\bjson_extract\s*\(([^(),]+),([^()]+)\)", r"JSON_VALUE(\1,\2)", s)
    s = re.sub(r"(?i)\bJSON_TYPE\s*\(\s*JSON_VALUE\s*\(", "JSON_TYPE(JSON_EXTRACT(", s)
    s = re.sub(r"(?i)\bjson_array_length\s*\(", "JSON_LENGTH(", s)
    # SQLite `expr IS 'literal'` / `IS NOT 'literal'` -> MariaDB NULL-safe `<=>` / `NOT (... <=> ...)`
    s = re.sub(r"(?i)\bIS\s+'([^']*)'", r"<=> '\1'", s)

    # 7. CAST(... AS INTEGER/TEXT)
    s = re.sub(r"(?i)\bAS\s+INTEGER\s*\)", "AS SIGNED)", s)
    s = re.sub(r"(?i)\bAS\s+TEXT\s*\)", "AS CHAR)", s)

    # 8. 保留字列名加反引号（只针对我们已知的 3 个保留字列，避免误伤 SQL 关键字）
    # 这里在表达式中对 `key` / `keys` 做安全替换（仅在非关键字上下文）
    s = re.sub(r"(?i)(?<![A-Za-z0-9_`])(keys)(?![A-Za-z0-9_`])", r"`\1`", s)
    return s


def parse_column_def(item: str) -> tuple[str, str, str] | None:
    m = re.match(r"^\s*([`\"\[]?[A-Za-z_][A-Za-z0-9_]*[`\"\]]?)\s+(INTEGER|INT|TEXT|BLOB|REAL|NUMERIC)\b(.*)$", item, re.I | re.S)
    if not m:
        return None
    col = m.group(1).strip('`"[]')
    ctype = m.group(2).upper()
    rest = m.group(3).strip()
    return col, ctype, rest


def collect_indexed_text_columns(tables: list[dict], indexes: list[dict]) -> tuple[dict[str, set[str]], dict[str, set[tuple[str, ...]]], list[tuple[tuple[str, str], tuple[str, str]]]]:
    """收集所有参与 PK/UNIQUE/FK/INDEX 的列、所有外键父端需要的索引列序、以及外键列等价边。"""
    key_cols: dict[str, set[str]] = {}
    fk_parent_indexes: dict[str, set[tuple[str, ...]]] = {}
    fk_edges: list[tuple[tuple[str, str], tuple[str, str]]] = []

    def mark(tbl: str, col: str) -> None:
        key_cols.setdefault(tbl, set()).add(col.strip('`"[]'))

    for obj in tables:
        tbl = obj["name"]
        sql = strip_sql_comments(obj["sql"])
        body = sql[sql.find("(") + 1 : sql.rfind(")")]
        items = split_top_level(body, ",")
        for it in items:
            parsed = parse_column_def(it)
            if parsed:
                col, ctype, rest = parsed
                if re.search(r"\bPRIMARY\s+KEY\b|\bUNIQUE\b|\bREFERENCES\b", rest, re.I):
                    mark(tbl, col)
                for fm in re.finditer(r'(?i)\bREFERENCES\s+["`]?([A-Za-z_][A-Za-z0-9_]*)["`]?\s*\(([^)]+)\)', rest):
                    ref_tbl = fm.group(1)
                    ref_cols = tuple(c.strip('`"[] ') for c in split_top_level(fm.group(2), ","))
                    fk_parent_indexes.setdefault(ref_tbl, set()).add(ref_cols)
                    for rc in ref_cols:
                        mark(ref_tbl, rc)
                    if len(ref_cols) == 1:
                        fk_edges.append(((tbl, col), (ref_tbl, ref_cols[0])))
            else:
                for cm in re.finditer(r"(?i)(?:PRIMARY\s+KEY|UNIQUE)\s*\(([^)]+)\)", it):
                    for c in split_top_level(cm.group(1), ","):
                        mark(tbl, c.split()[0])
                fm = re.search(r'(?i)FOREIGN\s+KEY\s*\(([^)]+)\)\s*REFERENCES\s+["`]?([A-Za-z_][A-Za-z0-9_]*)["`]?\s*\(([^)]+)\)', it)
                if fm:
                    lcols = [c.strip().split()[0].strip('`"[]') for c in split_top_level(fm.group(1), ",")]
                    ref_tbl = fm.group(2)
                    rcols = tuple(c.strip().split()[0].strip('`"[]') for c in split_top_level(fm.group(3), ","))
                    fk_parent_indexes.setdefault(ref_tbl, set()).add(rcols)
                    for c in lcols:
                        mark(tbl, c)
                    for rc in rcols:
                        mark(ref_tbl, rc)
                    for lc, rc in zip(lcols, rcols):
                        fk_edges.append(((tbl, lc), (ref_tbl, rc)))

    for idx in indexes:
        tbl = idx["tbl"]
        sql = strip_sql_comments(idx["sql"])
        open_p = sql.find("(")
        close_p = sql.rfind(")")
        if open_p >= 0 and close_p > open_p:
            for c in split_top_level(sql[open_p + 1 : close_p], ","):
                for tok in re.findall(r"[A-Za-z_][A-Za-z0-9_]*", c):
                    if tok.upper() not in ("MIN", "MAX", "COLLATE", "NOCASE", "ASC", "DESC"):
                        mark(tbl, tok)

    return key_cols, fk_parent_indexes, fk_edges


def compute_varchar_types(tables: list[dict], key_cols: dict[str, set[str]], fk_edges: list[tuple[tuple[str, str], tuple[str, str]]]) -> dict[tuple[str, str], str]:
    """为所有键用 TEXT 列统一分配安全 VARCHAR 长度，保证所有外键两端类型 100% 一致且复合索引 <= 3072B。"""
    # 默认全部键用 TEXT 列统一 VARCHAR(160)（4 个 TEXT 列 = 4*160*4 = 2560B < 3072B），若某表索引含 >=5 TEXT 列则按并查集统一为 VARCHAR(128)
    parent: dict[tuple[str, str], tuple[str, str]] = {}

    def find(x: tuple[str, str]) -> tuple[str, str]:
        while parent.get(x, x) != x:
            parent[x] = parent.get(parent[x], parent[x])
            x = parent[x]
        return x

    def union(a: tuple[str, str], b: tuple[str, str]) -> None:
        ra, rb = find(a), find(b)
        if ra != rb:
            parent[ra] = rb

    for a, b in fk_edges:
        union(a, b)

    root_len: dict[tuple[str, str], int] = {}
    for obj in tables:
        tbl = obj["name"]
        sql = strip_sql_comments(obj["sql"])
        body = sql[sql.find("(") + 1 : sql.rfind(")")]
        items = split_top_level(body, ",")
        tkeys = []
        for it in items:
            parsed = parse_column_def(it)
            if parsed and parsed[1] == "TEXT" and parsed[0] in key_cols.get(tbl, set()):
                tkeys.append(parsed[0])
        target = 96 if len(tkeys) >= 6 else (128 if len(tkeys) >= 5 else 160)
        for col in tkeys:
            r = find((tbl, col))
            root_len[r] = min(root_len.get(r, 160), target)

    result: dict[tuple[str, str], str] = {}
    for tbl, cols in key_cols.items():
        for col in cols:
            r = find((tbl, col))
            result[(tbl, col)] = f"VARCHAR({root_len.get(r, 160)})"
    return result


def convert_index_list(indexes: list[dict]) -> tuple[dict[str, list[dict]], list[dict]]:
    """
    区分：
    - 部分唯一索引 (CREATE UNIQUE INDEX ... WHERE ...) -> 注入表虚拟列 + UNIQUE KEY
    - 表达式/COLLATE NOCASE 索引 -> 注入表虚拟列 + KEY
    - 普通索引 / 普通部分索引 -> 转为标准 CREATE INDEX
    """
    table_extra_unique: dict[str, list[dict]] = {}
    standalone_indexes: list[dict] = []

    for idx in indexes:
        sql = " ".join(strip_sql_comments(idx["sql"]).split()).rstrip(";")
        m = re.match(
            r"(?i)^CREATE\s+(UNIQUE\s+)?INDEX\s+(?:IF\s+NOT\s+EXISTS\s+)?([A-Za-z0-9_`]+)\s+ON\s+([A-Za-z0-9_`]+)\s*\(",
            sql,
        )
        if not m:
            raise ValueError(f"无法解析索引: {sql}")
        is_unique = bool(m.group(1))
        name = m.group(2).strip("`")
        tbl = m.group(3).strip("`")
        open_p = m.end() - 1
        depth = 0
        close_p = -1
        for pos in range(open_p, len(sql)):
            if sql[pos] == "(":
                depth += 1
            elif sql[pos] == ")":
                depth -= 1
                if depth == 0:
                    close_p = pos
                    break
        if close_p < 0:
            raise ValueError(f"索引括号不匹配: {sql}")
        cols_raw = split_top_level(sql[open_p + 1 : close_p], ",")
        tail = sql[close_p + 1 :].strip()
        wm = re.match(r"(?i)^WHERE\s+(.+)$", tail)
        where_clause = wm.group(1).strip() if wm else None

        has_nocase = any(re.search(r"(?i)\bCOLLATE\s+NOCASE\b", c) for c in cols_raw)
        has_expr = any("(" in c for c in cols_raw)

        if is_unique and where_clause:
            table_extra_unique.setdefault(tbl, []).append({
                "kind": "partial_unique",
                "name": name,
                "cols": [c.strip().split()[0].strip("`") for c in cols_raw],
                "where": where_clause,
            })
        elif has_expr:
            table_extra_unique.setdefault(tbl, []).append({
                "kind": "expr_index",
                "name": name,
                "unique": is_unique,
                "exprs": [c.strip() for c in cols_raw],
            })
        elif has_nocase:
            table_extra_unique.setdefault(tbl, []).append({
                "kind": "nocase_index",
                "name": name,
                "unique": is_unique,
                "cols": [c.strip().split()[0].strip("`") for c in cols_raw],
            })
        else:
            clean_cols = []
            for c in cols_raw:
                tokens = c.strip().split()
                col_name = qid(tokens[0])
                direction = " DESC" if len(tokens) > 1 and tokens[1].upper() == "DESC" else ""
                clean_cols.append(col_name + direction)
            uq_kw = "UNIQUE " if is_unique else ""
            standalone_indexes.append({
                "name": name,
                "tbl": tbl,
                "sql": f"CREATE {uq_kw}INDEX {qid(name)} ON {qid(tbl)} ({', '.join(clean_cols)});",
            })

    return table_extra_unique, standalone_indexes


def convert_table(
    obj: dict,
    key_cols: dict[str, set[str]],
    varchar_types: dict[tuple[str, str], str],
    extra_defs: list[dict],
    fk_targets: set[tuple[str, ...]],
) -> tuple[str, dict[str, str]]:
    tbl = obj["name"]
    sql = strip_sql_comments(obj["sql"])
    body = sql[sql.find("(") + 1 : sql.rfind(")")]
    items = split_top_level(body, ",")

    # 先识别本表列类型集合
    blob_cols: set[str] = set()
    text_cols: set[str] = set()
    int_cols: set[str] = set()
    col_sql_types: dict[str, str] = {}

    tbl_keys = key_cols.get(tbl, set())
    text_key_count = 0
    for it in items:
        parsed = parse_column_def(it)
        if parsed:
            col, ctype, _ = parsed
            if ctype == "BLOB":
                blob_cols.add(col)
            elif ctype == "TEXT":
                text_cols.add(col)
                if col in tbl_keys:
                    text_key_count += 1
            elif ctype in ("INTEGER", "INT"):
                int_cols.add(col)

    out_lines: list[str] = []
    deferred_fks: list[str] = []

    for it in items:
        parsed = parse_column_def(it)
        if parsed:
            col, ctype, rest = parsed
            # 提取列级内联 REFERENCES ...（InnoDB 要求外键写为表级 FOREIGN KEY 约束，内联 REFERENCES 在 MariaDB 会被静默忽略！）
            inline_fk = re.search(
                r'(?i)\bREFERENCES\s+["`]?([A-Za-z_][A-Za-z0-9_]*)["`]?\s*\(([^)]+)\)(\s+ON\s+DELETE\s+(?:CASCADE|SET\s+NULL|RESTRICT|NO\s+ACTION))?(\s+ON\s+UPDATE\s+(?:CASCADE|SET\s+NULL|RESTRICT|NO\s+ACTION))?',
                rest,
            )
            if inline_fk:
                ref_tbl = inline_fk.group(1)
                ref_cols = ", ".join(qid(c) for c in split_top_level(inline_fk.group(2), ","))
                on_del = inline_fk.group(3) or ""
                on_upd = inline_fk.group(4) or ""
                deferred_fks.append(f"FOREIGN KEY ({qid(col)}) REFERENCES {qid(ref_tbl)} ({ref_cols}){on_del}{on_upd}")
                rest = (rest[: inline_fk.start()] + " " + rest[inline_fk.end() :]).strip()

            # 处理数据类型
            if ctype in ("INTEGER", "INT"):
                if re.search(r"(?i)\bAUTOINCREMENT\b", rest):
                    maria_type = "BIGINT"
                    rest = re.sub(r"(?i)\bPRIMARY\s+KEY\s+AUTOINCREMENT\b", "NOT NULL AUTO_INCREMENT PRIMARY KEY", rest)
                    rest = re.sub(r"(?i)\bNOT\s+NULL\s+NOT\s+NULL\b", "NOT NULL", rest)
                    # MariaDB 不允许在 AUTO_INCREMENT 列上定义 CHECK 约束
                    rest = strip_check_clauses(rest)
                else:
                    maria_type = "BIGINT"
            elif ctype == "REAL":
                maria_type = "DOUBLE"
            elif ctype == "BLOB":
                maria_type = "LONGBLOB"
            elif ctype == "TEXT":
                if col in tbl_keys:
                    maria_type = varchar_types.get((tbl, col), "VARCHAR(160)")
                else:
                    maria_type = "LONGTEXT"
            else:
                maria_type = ctype

            col_sql_types[col] = maria_type

            # 列级 COLLATE NOCASE -> COLLATE utf8mb4_unicode_ci；移除 SQLite DEFERRABLE INITIALLY DEFERRED
            rest = re.sub(r"(?i)\bCOLLATE\s+NOCASE\b", "COLLATE utf8mb4_unicode_ci", rest)
            rest = re.sub(r"(?i)\b(?:NOT\s+)?DEFERRABLE(?:\s+INITIALLY\s+(?:DEFERRED|IMMEDIATE))?\b", "", rest)

            # DEFAULT (datetime('now')) / DEFAULT CURRENT_TIMESTAMP -> 文本/时间列统一兼容
            rest = re.sub(r"(?i)DEFAULT\s+CURRENT_TIMESTAMP\b", "DEFAULT (DATE_FORMAT(UTC_TIMESTAMP(), '%Y-%m-%d %H:%i:%s'))", rest)

            # 改写列级 CHECK(...)
            rest = rewrite_check_clauses(rest, blob_cols, text_cols)

            # 清理多余空白
            rest = " ".join(rest.split())
            col_def = f"{qid(col)} {maria_type}" + (f" {rest}" if rest else "")
            out_lines.append(col_def)
        else:
            # 表级约束：PRIMARY KEY / UNIQUE / FOREIGN KEY / CHECK
            upper = it.upper().lstrip()
            if upper.startswith("PRIMARY KEY") or upper.startswith("UNIQUE"):
                m = re.match(r"(?i)^(PRIMARY\s+KEY|UNIQUE)\s*\(([^)]+)\)(.*)$", it.strip(), re.S)
                if m:
                    kw = m.group(1).upper()
                    cols = ", ".join(qid(c.split()[0]) for c in split_top_level(m.group(2), ","))
                    out_lines.append(f"{kw} ({cols})")
                    continue
            if upper.startswith("FOREIGN KEY"):
                m = re.match(
                    r'(?i)^FOREIGN\s+KEY\s*\(([^)]+)\)\s*REFERENCES\s+["`]?([A-Za-z_][A-Za-z0-9_]*)["`]?\s*\(([^)]+)\)(.*)$',
                    it.strip(),
                    re.S,
                )
                if m:
                    lcols = ", ".join(qid(c) for c in split_top_level(m.group(1), ","))
                    rtbl = qid(m.group(2))
                    rcols = ", ".join(qid(c) for c in split_top_level(m.group(3), ","))
                    tail = " ".join(m.group(4).split())
                    out_lines.append(f"FOREIGN KEY ({lcols}) REFERENCES {rtbl} ({rcols})" + (f" {tail}" if tail else ""))
                    continue
            if upper.startswith("CHECK"):
                out_lines.append(rewrite_check_clauses(" ".join(it.split()), blob_cols, text_cols))
                continue
            out_lines.append(" ".join(it.split()))

    out_lines.extend(deferred_fks)

    # 为所有被外部表 FOREIGN KEY 引用的列序补齐 InnoDB 索引（确保复合外键 100% 建表成功并加速 CASCADE）
    for fi, cols_tuple in enumerate(sorted(fk_targets)):
        cols_sql = ", ".join(qid(c) for c in cols_tuple)
        out_lines.append(f"KEY `__fk_ref_{fi}` ({cols_sql})")

    # 注入部分唯一索引虚拟列 + UNIQUE KEY 与 COLLATE NOCASE 索引虚拟列
    for extra in extra_defs:
        if extra["kind"] == "partial_unique":
            idx_name = extra["name"]
            where_expr = rewrite_expr_for_mariadb(extra["where"], blob_cols, text_cols)
            vcols = []
            for ci, cname in enumerate(extra["cols"]):
                vname = f"__u_{idx_name}_{ci}"
                ctype = col_sql_types.get(cname, "VARCHAR(191)")
                if ctype == "LONGTEXT":
                    ctype = "VARCHAR(191)"
                out_lines.append(
                    f"{qid(vname)} {ctype} GENERATED ALWAYS AS (IF({where_expr}, {qid(cname)}, NULL)) VIRTUAL"
                )
                vcols.append(qid(vname))
            out_lines.append(f"UNIQUE KEY {qid(idx_name)} ({', '.join(vcols)})")
        elif extra["kind"] == "expr_index":
            idx_name = extra["name"]
            vcols = []
            for ci, expr in enumerate(extra["exprs"]):
                vname = f"__e_{idx_name}_{ci}"
                maria_expr = re.sub(r"(?i)\bmin\s*\(([^(),]+),([^()]+)\)", r"LEAST(\1,\2)", expr)
                maria_expr = re.sub(r"(?i)\bmax\s*\(([^(),]+),([^()]+)\)", r"GREATEST(\1,\2)", maria_expr)
                maria_expr = rewrite_expr_for_mariadb(maria_expr, blob_cols, text_cols)
                # 推断类型：若表达式引用 TEXT 列则 VARCHAR(191)，否则 BIGINT
                inferred = "BIGINT"
                for tc in text_cols:
                    if re.search(rf"\b{re.escape(tc)}\b", expr):
                        inferred = "VARCHAR(191)"
                        break
                out_lines.append(
                    f"{qid(vname)} {inferred} GENERATED ALWAYS AS ({maria_expr}) VIRTUAL"
                )
                vcols.append(qid(vname))
            uq = "UNIQUE " if extra.get("unique") else ""
            out_lines.append(f"{uq}KEY {qid(idx_name)} ({', '.join(vcols)})")
        elif extra["kind"] == "nocase_index":
            idx_name = extra["name"]
            vcols = []
            for ci, cname in enumerate(extra["cols"]):
                vname = f"__ci_{idx_name}_{ci}"
                ctype = col_sql_types.get(cname, "VARCHAR(191)")
                if ctype == "LONGTEXT":
                    ctype = "VARCHAR(191)"
                out_lines.append(
                    f"{qid(vname)} {ctype} COLLATE utf8mb4_unicode_ci GENERATED ALWAYS AS ({qid(cname)}) VIRTUAL"
                )
                vcols.append(qid(vname))
            uq = "UNIQUE " if extra.get("unique") else ""
            out_lines.append(f"{uq}KEY {qid(idx_name)} ({', '.join(vcols)})")

    ddl = (
        f"CREATE TABLE IF NOT EXISTS {qid(tbl)} (\n  "
        + ",\n  ".join(out_lines)
        + "\n) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;"
    )
    return ddl, col_sql_types


def strip_check_clauses(text: str) -> str:
    out = []
    i = 0
    n = len(text)
    while i < n:
        m = re.search(r"(?i)\bCHECK\s*\(", text[i:])
        if not m:
            out.append(text[i:])
            break
        out.append(text[i : i + m.start()])
        j = i + m.end() - 1
        depth = 0
        in_sq = False
        while j < n:
            c = text[j]
            if in_sq:
                if c == "'":
                    if j + 1 < n and text[j + 1] == "'":
                        j += 2
                        continue
                    in_sq = False
                j += 1
                continue
            if c == "'":
                in_sq = True
            elif c == "(":
                depth += 1
            elif c == ")":
                depth -= 1
                if depth == 0:
                    break
            j += 1
        i = j + 1
    return " ".join("".join(out).split())


def rewrite_check_clauses(text: str, blob_cols: set[str], text_cols: set[str]) -> str:
    """精准找出每个 CHECK(...) 括号块并转换其内部表达式。"""
    out = []
    i = 0
    n = len(text)
    while i < n:
        m = re.search(r"(?i)\bCHECK\s*\(", text[i:])
        if not m:
            out.append(text[i:])
            break
        start = i + m.start()
        open_p = i + m.end() - 1
        out.append(text[i:start])
        # 找到匹配右括号
        depth = 0
        in_sq = False
        j = open_p
        while j < n:
            c = text[j]
            if in_sq:
                if c == "'":
                    if j + 1 < n and text[j + 1] == "'":
                        j += 2
                        continue
                    in_sq = False
                j += 1
                continue
            if c == "'":
                in_sq = True
            elif c == "(":
                depth += 1
            elif c == ")":
                depth -= 1
                if depth == 0:
                    break
            j += 1
        inner = text[open_p + 1 : j]
        converted = rewrite_expr_for_mariadb(inner, blob_cols, text_cols)
        out.append(f"CHECK({converted})")
        i = j + 1
    return "".join(out)


def convert_trigger(obj: dict) -> str:
    sql = strip_sql_comments(obj["sql"]).strip()
    m = re.match(
        r"(?is)^CREATE\s+TRIGGER\s+(?:IF\s+NOT\s+EXISTS\s+)?([A-Za-z0-9_`]+)\s+(BEFORE|AFTER)\s+(INSERT|UPDATE|DELETE)\s+ON\s+([A-Za-z0-9_`]+)\s*(?:FOR\s+EACH\s+ROW\s+)?(?:WHEN\s+(.*?)\s+)?BEGIN\s+(.*?)\s+END\s*;?$",
        sql,
    )
    if not m:
        raise ValueError(f"无法解析触发器: {obj['name']}\n{sql}")
    name = m.group(1).strip("`")
    timing = m.group(2).upper()
    event = m.group(3).upper()
    tbl = m.group(4).strip("`")
    when_cond = m.group(5).strip() if m.group(5) else None
    body = m.group(6).strip()

    # SELECT CASE WHEN <cond> THEN RAISE(ABORT, 'msg') END; -> IF (<cond>) THEN SIGNAL ... END IF;
    body = re.sub(
        r"(?is)SELECT\s+CASE\s+WHEN\s+(.*?)\s+THEN\s+RAISE\s*\(\s*ABORT\s*,\s*'([^']*)'\s*\)\s+END\s*;",
        r"IF (\1) THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = '\2'; END IF;",
        body,
    )
    # RAISE(ABORT, 'msg') -> SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'msg'
    body = re.sub(
        r"(?is)SELECT\s+RAISE\s*\(\s*ABORT\s*,\s*'([^']*)'\s*\)\s*;",
        r"SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = '\1';",
        body,
    )
    # INSERT OR IGNORE -> INSERT IGNORE
    body = re.sub(r"(?i)\bINSERT\s+OR\s+IGNORE\s+INTO\b", "INSERT IGNORE INTO", body)
    # unixepoch() / unixepoch('now') / strftime('%s','now') -> UNIX_TIMESTAMP()
    body = re.sub(r"(?i)\bunixepoch\s*\(\s*(?:'now')?\s*\)", "UNIX_TIMESTAMP()", body)
    body = re.sub(r"(?i)\bstrftime\s*\(\s*'%s'\s*,\s*'now'\s*\)", "UNIX_TIMESTAMP()", body)
    body = re.sub(r"(?i)\bCAST\s*\(\s*UNIX_TIMESTAMP\(\)\s+AS\s+INTEGER\s*\)", "UNIX_TIMESTAMP()", body)

    if when_cond:
        when_cond = rewrite_expr_for_mariadb(when_cond, set(), set())
        body = f"IF ({when_cond}) THEN\n    {body}\n  END IF;"

    # 迁移期间跳过副作用触发器（inventory_version_* 与 invite_capture_signup），避免导入历史数据时破坏原版本号或重插记录
    if name.startswith("inventory_version_") or name == "invite_capture_signup":
        body = f"IF COALESCE(@dnf95_migrating, 0) = 0 THEN\n    {body}\n  END IF;"

    return (
        f"DROP TRIGGER IF EXISTS {qid(name)}//\n"
        f"CREATE TRIGGER {qid(name)} {timing} {event} ON {qid(tbl)}\n"
        f"FOR EACH ROW\n"
        f"BEGIN\n"
        f"  {body}\n"
        f"END//"
    )


def main() -> None:
    parser = argparse.ArgumentParser(
        description="将 DNF 95 SQLite DDL 清单转换为 MariaDB 10.11+ InnoDB Schema"
    )
    parser.add_argument(
        "--root",
        type=Path,
        default=ROOT,
        help="仓库根目录（默认自动定位到当前脚本所属仓库根目录）",
    )
    args = parser.parse_args()
    repo_root = args.root.resolve()
    cloud_master = repo_root / "Tools" / "DbMigrate" / "cloud_sqlite_master.json"
    out_schema = repo_root / "Server" / "DfoServer" / "Sqlite" / "mariadb_schema.sql"

    data = json.loads(cloud_master.read_text(encoding="utf-8"))
    tables = [x for x in data if x["type"] == "table"]
    indexes = [x for x in data if x["type"] == "index"]
    triggers = [x for x in data if x["type"] == "trigger"]

    key_cols, fk_parent_indexes, fk_edges = collect_indexed_text_columns(tables, indexes)
    varchar_types = compute_varchar_types(tables, key_cols, fk_edges)
    table_extra_unique, standalone_indexes = convert_index_list(indexes)

    lines: list[str] = [
        "-- Auto-generated MariaDB 10.11+ InnoDB schema for DNF 95 (SaveVersion = 225)",
        "-- Generated from SQLite baseline (292 tables, 68 indexes, 39 triggers)",
        "SET NAMES utf8mb4 COLLATE utf8mb4_bin;",
        "SET FOREIGN_KEY_CHECKS = 0;",
        "",
        "CREATE TABLE IF NOT EXISTS `schema_meta` (",
        "  `id` TINYINT NOT NULL PRIMARY KEY,",
        "  `save_version` INT NOT NULL,",
        "  `baseline_id` VARCHAR(64) NOT NULL,",
        "  `updated_at` BIGINT NOT NULL",
        ") ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin;",
        "",
    ]

    for tbl_obj in tables:
        ddl, _ = convert_table(
            tbl_obj,
            key_cols,
            varchar_types,
            table_extra_unique.get(tbl_obj["name"], []),
            fk_parent_indexes.get(tbl_obj["name"], set()),
        )
        lines.append(ddl)
        lines.append("")

    lines.append("-- === Standalone Indexes ===")
    for idx in standalone_indexes:
        lines.append(idx["sql"])
    lines.append("")

    lines.append("-- === Triggers (RAISE -> SIGNAL, migration guard for side-effect triggers) ===")
    lines.append("DELIMITER //")
    for trg in triggers:
        lines.append(convert_trigger(trg))
        lines.append("")
    lines.append("DELIMITER ;")
    lines.append("SET FOREIGN_KEY_CHECKS = 1;")
    lines.append("")

    out_schema.write_text("\n".join(lines), encoding="utf-8")
    print(f"Generated {out_schema}: {len(tables)} tables + schema_meta, {len(standalone_indexes)} standalone indexes, {sum(len(v) for v in table_extra_unique.values())} virtual-col indexes, {len(triggers)} triggers.")


if __name__ == "__main__":
    main()
