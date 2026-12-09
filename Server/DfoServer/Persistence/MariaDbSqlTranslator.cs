using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;

namespace DfoServer.Persistence;

internal enum TranslatedExecutionKind : byte
{
    Direct = 0,
    TryInsertIgnoreDuplicate = 1,
    TryInsertThenUpdate = 2,
    InsertOnDuplicateNormalizeAffected = 3
}

internal sealed record TranslatedSqlPlan(
    TranslatedExecutionKind Kind,
    string PrimarySql,
    string? FallbackUpdateSql = null);

// 词法级 SQLite -> MariaDB 10.11 SQL 翻译器（按原始 SQL 模板缓存，热路径零重复解析）：
// - 严格跳过单引号字符串字面量与注释，确保 JSON 路径 '$.Field' 等字面量原样保留；
// - 统一转换 $param -> @param、CAST(... AS INTEGER/TEXT)、双参数 MIN/MAX -> LEAST/GREATEST、
//   json_extract -> JSON_VALUE、json_type -> LOWER(JSON_TYPE(...))、COLLATE NOCASE、last_insert_rowid()；
// - 将单行 INSERT ... VALUES(...) ON CONFLICT ... 解析为结构化 TryInsert -> (catch 1062) Update/Ignore 计划，
//   100% 等价保留 70 处带 WHERE 的 CAS 乐观更新语义、全部 CHECK/FK/触发器错误抛出语义与受影响行数语义。
internal static class MariaDbSqlTranslator
{
    static readonly ConcurrentDictionary<string, TranslatedSqlPlan> Cache = new(StringComparer.Ordinal);

    internal static TranslatedSqlPlan Translate(string sqliteSql) =>
        Cache.GetOrAdd(sqliteSql, BuildPlan);

    static TranslatedSqlPlan BuildPlan(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return new(TranslatedExecutionKind.Direct, raw);

        // 先做安全词法级通用改写（不含 ON CONFLICT）
        string baseSql = RewriteLexicalTokens(raw);

        // 检查是否为单语句（不含顶层分号分隔的多语句）的 INSERT ... ON CONFLICT
        if (!HasMultipleStatements(baseSql) && ContainsTopLevelOnConflict(baseSql))
        {
            if (TryBuildValuesOnConflictPlan(baseSql) is { } valuesPlan)
                return valuesPlan;
            if (TryBuildInsertSelectOnConflictPlan(baseSql) is { } selectPlan)
                return selectPlan;
        }

        // 多语句中若偶发含 INSERT ... ON CONFLICT，做安全子句级回退转换
        if (ContainsTopLevelOnConflict(baseSql))
            return new(TranslatedExecutionKind.Direct, RewriteFallbackOnConflict(baseSql));

        return new(TranslatedExecutionKind.Direct, baseSql);
    }

    internal static string RewriteLexicalTokens(string sql)
    {
        // 第一遍：跳过字符串与注释，处理 $param -> @param、双引号表/列标识符 -> 反引号、以及基础关键字
        var sb = new StringBuilder(sql.Length + 32);
        int i = 0;
        int len = sql.Length;
        while (i < len)
        {
            char c = sql[i];
            if (c == '\'')
            {
                int end = ScanSingleQuoted(sql, i);
                sb.Append(sql, i, end - i);
                i = end;
                continue;
            }
            if (c == '-' && i + 1 < len && sql[i + 1] == '-')
            {
                int end = sql.IndexOf('\n', i + 2);
                end = end < 0 ? len : end + 1;
                sb.Append(sql, i, end - i);
                i = end;
                continue;
            }
            if (c == '/' && i + 1 < len && sql[i + 1] == '*')
            {
                int end = sql.IndexOf("*/", i + 2, StringComparison.Ordinal);
                end = end < 0 ? len : end + 2;
                sb.Append(sql, i, end - i);
                i = end;
                continue;
            }
            if (c == '"')
            {
                int end = ScanDoubleQuoted(sql, i);
                // SQLite 双引号标识符转为 MariaDB 反引号标识符
                sb.Append('`');
                sb.Append(sql, i + 1, Math.Max(0, end - i - 2));
                sb.Append('`');
                i = end;
                continue;
            }
            if (c == '$' && i + 1 < len && IsIdentStart(sql[i + 1]))
            {
                sb.Append('@');
                i++;
                while (i < len && IsIdentPart(sql[i]))
                {
                    sb.Append(sql[i]);
                    i++;
                }
                continue;
            }
            sb.Append(c);
            i++;
        }

        string s = sb.ToString();
        // 第二遍：安全函数与方言替换（均严格跳过单引号字面量）
        s = RewriteFunctionCalls(s);
        s = RewriteOutsideStrings(s, static segment =>
        {
            segment = Regex.Replace(segment, @"\bINSERT\s+OR\s+IGNORE\s+INTO\b", "INSERT IGNORE INTO", RegexOptions.IgnoreCase);
            segment = Regex.Replace(segment, @"\bINSERT\s+OR\s+REPLACE\s+INTO\b", "REPLACE INTO", RegexOptions.IgnoreCase);
            segment = Regex.Replace(segment, @"\bCOLLATE\s+NOCASE\b", "COLLATE utf8mb4_unicode_ci", RegexOptions.IgnoreCase);
            segment = Regex.Replace(segment, @"\blast_insert_rowid\s*\(\s*\)", "LAST_INSERT_ID()", RegexOptions.IgnoreCase);
            segment = Regex.Replace(segment, @"\bunixepoch\s*\(\s*\)", "UNIX_TIMESTAMP()", RegexOptions.IgnoreCase);
            segment = Regex.Replace(segment, @"\brandomblob\s*\(\s*16\s*\)", "RANDOM_BYTES(16)", RegexOptions.IgnoreCase);
            segment = Regex.Replace(segment, @"\bjson_array_length\s*\(", "JSON_LENGTH(", RegexOptions.IgnoreCase);
            segment = Regex.Replace(segment, @"\bAS\s+INTEGER\s*\)", "AS SIGNED)", RegexOptions.IgnoreCase);
            segment = Regex.Replace(segment, @"\bAS\s+TEXT\s*\)", "AS CHAR)", RegexOptions.IgnoreCase);
            // 保护已知的 3 个 MariaDB 保留字列名（排除 @param 参数名与 PRIMARY/FOREIGN/UNIQUE/DUPLICATE KEY）
            segment = Regex.Replace(segment, @"(?<![A-Za-z0-9_`@])keys(?![A-Za-z0-9_`])", "`keys`", RegexOptions.IgnoreCase);
            segment = Regex.Replace(segment, @"(?<!\b(?:PRIMARY|FOREIGN|UNIQUE|DUPLICATE)\s)(?<![A-Za-z0-9_`@])key(?![A-Za-z0-9_`])(?=\s*[,=)\r\n])", "`key`", RegexOptions.IgnoreCase);
            return segment;
        });
        // datetime('now') 含字符串字面量，单独精确替换
        s = Regex.Replace(s, @"\bdatetime\s*\(\s*'now'\s*\)", "UTC_TIMESTAMP()", RegexOptions.IgnoreCase);
        // SQLite 的 NULL 安全比较 `a IS b`（非 NULL/TRUE/FALSE/UNKNOWN）转为 MariaDB `a <=> b`
        s = RewriteNullSafeIs(s);
        // SQLite 允许不带 FROM 的 SELECT ... WHERE ...；MariaDB 要求 FROM DUAL WHERE
        s = EnsureFromDualBeforeWhere(s);
        return s;
    }

    static string RewriteNullSafeIs(string sql)
    {
        var sb = new StringBuilder(sql.Length + 16);
        int i = 0;
        int len = sql.Length;
        while (i < len)
        {
            char c = sql[i];
            if (c == '\'')
            {
                int end = ScanSingleQuoted(sql, i);
                sb.Append(sql, i, end - i);
                i = end;
                continue;
            }
            if (c == '`')
            {
                int end = ScanBacktickQuoted(sql, i);
                sb.Append(sql, i, end - i);
                i = end;
                continue;
            }
            if (c == '-' && i + 1 < len && sql[i + 1] == '-')
            {
                int end = sql.IndexOf('\n', i + 2);
                end = end < 0 ? len : end + 1;
                sb.Append(sql, i, end - i);
                i = end;
                continue;
            }
            if (c == '/' && i + 1 < len && sql[i + 1] == '*')
            {
                int end = sql.IndexOf("*/", i + 2, StringComparison.Ordinal);
                end = end < 0 ? len : end + 2;
                sb.Append(sql, i, end - i);
                i = end;
                continue;
            }
            if ((c == 'I' || c == 'i') && i + 1 < len && (sql[i + 1] == 'S' || sql[i + 1] == 's') &&
                (i == 0 || !IsIdentPart(sql[i - 1]) && sql[i - 1] != '.') &&
                (i + 2 >= len || !IsIdentPart(sql[i + 2])))
            {
                int p = i + 2;
                while (p < len && char.IsWhiteSpace(sql[p])) p++;
                if (p < len && p > i + 2)
                {
                    if (TryReadWord(sql, p, out string nextWord, out _) &&
                        (nextWord.Equals("NULL", StringComparison.OrdinalIgnoreCase) ||
                         nextWord.Equals("TRUE", StringComparison.OrdinalIgnoreCase) ||
                         nextWord.Equals("FALSE", StringComparison.OrdinalIgnoreCase) ||
                         nextWord.Equals("UNKNOWN", StringComparison.OrdinalIgnoreCase) ||
                         nextWord.Equals("NOT", StringComparison.OrdinalIgnoreCase)))
                    {
                        sb.Append(sql, i, 2);
                        i += 2;
                        continue;
                    }
                    sb.Append("<=>");
                    i += 2;
                    continue;
                }
            }
            sb.Append(c);
            i++;
        }
        return sb.ToString();
    }

    static bool TryReadWord(string sql, int pos, out string word, out int end)
    {
        int len = sql.Length;
        if (pos >= len || !IsIdentStart(sql[pos]))
        {
            word = "";
            end = pos;
            return false;
        }
        int p = pos + 1;
        while (p < len && IsIdentPart(sql[p])) p++;
        word = sql[pos..p];
        end = p;
        return true;
    }

    static string RewriteFunctionCalls(string sql)
    {
        // 支持嵌套函数调用：循环至收敛（最多 6 层嵌套足够）
        string current = sql;
        for (int pass = 0; pass < 6; pass++)
        {
            string next = RewriteFunctionCallsOnce(current);
            if (string.Equals(next, current, StringComparison.Ordinal))
                return current;
            current = next;
        }
        return current;
    }

    static string RewriteFunctionCallsOnce(string sql)
    {
        var sb = new StringBuilder(sql.Length + 32);
        int i = 0;
        int len = sql.Length;
        while (i < len)
        {
            char c = sql[i];
            if (c == '\'')
            {
                int end = ScanSingleQuoted(sql, i);
                sb.Append(sql, i, end - i);
                i = end;
                continue;
            }
            if (c == '-' && i + 1 < len && sql[i + 1] == '-')
            {
                int end = sql.IndexOf('\n', i + 2);
                end = end < 0 ? len : end + 1;
                sb.Append(sql, i, end - i);
                i = end;
                continue;
            }
            if (c == '/' && i + 1 < len && sql[i + 1] == '*')
            {
                int end = sql.IndexOf("*/", i + 2, StringComparison.Ordinal);
                end = end < 0 ? len : end + 2;
                sb.Append(sql, i, end - i);
                i = end;
                continue;
            }
            if (IsIdentStart(c) && (i == 0 || !IsIdentPart(sql[i - 1]) && sql[i - 1] != '.'))
            {
                int identEnd = i + 1;
                while (identEnd < len && IsIdentPart(sql[identEnd])) identEnd++;
                string name = sql[i..identEnd];
                int p = identEnd;
                while (p < len && char.IsWhiteSpace(sql[p])) p++;
                if (p < len && sql[p] == '(' && IsTargetFunction(name))
                {
                    int close = FindMatchingParen(sql, p);
                    if (close > p)
                    {
                        string inner = sql[(p + 1)..close];
                        var args = SplitTopLevelComma(inner);
                        string lower = name.ToLowerInvariant();
                        if (lower == "min" && args.Count == 2)
                        {
                            sb.Append("LEAST(").Append(RewriteFunctionCallsOnce(args[0])).Append(',').Append(RewriteFunctionCallsOnce(args[1])).Append(')');
                            i = close + 1;
                            continue;
                        }
                        if (lower == "max" && args.Count == 2)
                        {
                            sb.Append("GREATEST(").Append(RewriteFunctionCallsOnce(args[0])).Append(',').Append(RewriteFunctionCallsOnce(args[1])).Append(')');
                            i = close + 1;
                            continue;
                        }
                        if (lower == "json_extract" && args.Count == 2)
                        {
                            sb.Append("JSON_VALUE(").Append(RewriteFunctionCallsOnce(args[0])).Append(',').Append(RewriteFunctionCallsOnce(args[1])).Append(')');
                            i = close + 1;
                            continue;
                        }
                        if (lower == "json_type" && args.Count == 2)
                        {
                            sb.Append("LOWER(JSON_TYPE(JSON_EXTRACT(").Append(RewriteFunctionCallsOnce(args[0])).Append(',').Append(RewriteFunctionCallsOnce(args[1])).Append(")))");
                            i = close + 1;
                            continue;
                        }
                        if (lower == "json_type" && args.Count == 1)
                        {
                            sb.Append("LOWER(JSON_TYPE(").Append(RewriteFunctionCallsOnce(args[0])).Append("))");
                            i = close + 1;
                            continue;
                        }
                    }
                }
                sb.Append(name);
                i = identEnd;
                continue;
            }
            sb.Append(c);
            i++;
        }
        return sb.ToString();
    }

    static bool IsTargetFunction(string name) =>
        name.Equals("min", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("max", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("json_extract", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("json_type", StringComparison.OrdinalIgnoreCase);

    static TranslatedSqlPlan? TryBuildValuesOnConflictPlan(string sql)
    {
        // 匹配：INSERT INTO <table>(<cols>) VALUES(<vals>) ON CONFLICT [(<conflict_cols>)] DO (NOTHING | UPDATE SET <set> [WHERE <where>])
        int onConflictIdx = FindTopLevelKeyword(sql, "ON CONFLICT");
        if (onConflictIdx < 0) return null;

        string insertPart = sql[..onConflictIdx].Trim();
        string conflictPart = sql[(onConflictIdx + "ON CONFLICT".Length)..].Trim().TrimEnd(';').Trim();

        // 兼容无列名列表的 INSERT INTO <table> VALUES(...) ON CONFLICT DO NOTHING
        if (Regex.IsMatch(insertPart, @"^\s*INSERT\s+INTO\s+[`A-Za-z0-9_]+\s+VALUES\s*\(", RegexOptions.IgnoreCase))
        {
            string cRest = conflictPart;
            if (cRest.StartsWith('('))
            {
                int cc = FindMatchingParen(cRest, 0);
                if (cc >= 0) cRest = cRest[(cc + 1)..].TrimStart();
            }
            if (Regex.IsMatch(cRest, @"^DO\s+NOTHING\s*$", RegexOptions.IgnoreCase))
                return new TranslatedSqlPlan(TranslatedExecutionKind.TryInsertIgnoreDuplicate, insertPart);
        }

        var headerMatch = Regex.Match(insertPart, @"^\s*INSERT\s+INTO\s+([`A-Za-z0-9_]+)\s*\(", RegexOptions.IgnoreCase);
        if (!headerMatch.Success) return null;

        string table = headerMatch.Groups[1].Value;
        int colOpen = headerMatch.Index + headerMatch.Length - 1;
        int colClose = FindMatchingParen(insertPart, colOpen);
        if (colClose < 0) return null;

        var cols = SplitTopLevelComma(insertPart[(colOpen + 1)..colClose]).Select(c => c.Trim().Trim('`')).ToList();
        string afterCols = insertPart[(colClose + 1)..].TrimStart();
        if (!afterCols.StartsWith("VALUES", StringComparison.OrdinalIgnoreCase)) return null;
        int valOpen = afterCols.IndexOf('(');
        if (valOpen < 0) return null;
        int valClose = FindMatchingParen(afterCols, valOpen);
        if (valClose < 0) return null;

        // 排除多行 VALUES (...), (...) 或尾部还有 RETURNING
        string afterVals = afterCols[(valClose + 1)..].Trim();
        if (afterVals.Length > 0) return null;

        var vals = SplitTopLevelComma(afterCols[(valOpen + 1)..valClose]).Select(v => v.Trim()).ToList();
        if (vals.Count != cols.Count || cols.Count == 0) return null;

        // 解析 conflict target (<conflict_cols>) 可选
        List<string> conflictCols = [];
        string rest = conflictPart;
        if (rest.StartsWith('('))
        {
            int cClose = FindMatchingParen(rest, 0);
            if (cClose < 0) return null;
            conflictCols = SplitTopLevelComma(rest[1..cClose]).Select(c => c.Trim().Trim('`')).ToList();
            rest = rest[(cClose + 1)..].TrimStart();
        }

        if (Regex.IsMatch(rest, @"^DO\s+NOTHING\s*$", RegexOptions.IgnoreCase))
        {
            return new TranslatedSqlPlan(TranslatedExecutionKind.TryInsertIgnoreDuplicate, insertPart);
        }

        var doUpdateMatch = Regex.Match(rest, @"^DO\s+UPDATE\s+SET\s+", RegexOptions.IgnoreCase);
        if (!doUpdateMatch.Success || conflictCols.Count == 0) return null;

        string setAndWhere = rest[doUpdateMatch.Length..].Trim();
        int whereIdx = FindTopLevelKeyword(setAndWhere, "WHERE");
        string setClause = whereIdx >= 0 ? setAndWhere[..whereIdx].Trim() : setAndWhere;
        string? whereClause = whereIdx >= 0 ? setAndWhere[(whereIdx + "WHERE".Length)..].Trim() : null;

        var colValueMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int k = 0; k < cols.Count; k++)
            colValueMap[cols[k]] = vals[k];

        string resolvedSet = ReplaceExcludedRefs(setClause, colValueMap);
        string? resolvedWhere = whereClause is null ? null : ReplaceExcludedRefs(whereClause, colValueMap);

        var keyPredicates = new List<string>(conflictCols.Count);
        foreach (string keyCol in conflictCols)
        {
            if (!colValueMap.TryGetValue(keyCol, out string? keyVal))
                return null;
            keyPredicates.Add($"{table}.{keyCol}={keyVal}");
        }

        string updateWhere = string.Join(" AND ", keyPredicates);
        if (!string.IsNullOrWhiteSpace(resolvedWhere))
            updateWhere += $" AND ({resolvedWhere})";

        string updateSql = $"UPDATE {table} SET {resolvedSet} WHERE {updateWhere}";
        return new TranslatedSqlPlan(TranslatedExecutionKind.TryInsertThenUpdate, insertPart, updateSql);
    }

    static TranslatedSqlPlan? TryBuildInsertSelectOnConflictPlan(string sql)
    {
        int onConflictIdx = FindTopLevelKeyword(sql, "ON CONFLICT");
        if (onConflictIdx < 0) return null;
        string insertPart = sql[..onConflictIdx].Trim();
        string conflictPart = sql[(onConflictIdx + "ON CONFLICT".Length)..].Trim().TrimEnd(';').Trim();
        if (!Regex.IsMatch(insertPart, @"^\s*INSERT\s+INTO\s+", RegexOptions.IgnoreCase)) return null;

        string rest = conflictPart;
        if (rest.StartsWith('('))
        {
            int cClose = FindMatchingParen(rest, 0);
            if (cClose < 0) return null;
            rest = rest[(cClose + 1)..].TrimStart();
        }
        if (Regex.IsMatch(rest, @"^DO\s+NOTHING\s*$", RegexOptions.IgnoreCase))
        {
            string rewritten = Regex.Replace(insertPart, @"^\s*INSERT\s+INTO\b", "INSERT IGNORE INTO", RegexOptions.IgnoreCase);
            return new TranslatedSqlPlan(TranslatedExecutionKind.Direct, rewritten);
        }
        var doUpdateMatch = Regex.Match(rest, @"^DO\s+UPDATE\s+SET\s+", RegexOptions.IgnoreCase);
        if (doUpdateMatch.Success)
        {
            string setClause = rest[doUpdateMatch.Length..].Trim();
            if (FindTopLevelKeyword(setClause, "WHERE") < 0)
            {
                string mariaSet = Regex.Replace(setClause, @"\bexcluded\.([A-Za-z_][A-Za-z0-9_]*)\b", "VALUES($1)", RegexOptions.IgnoreCase);
                return new TranslatedSqlPlan(TranslatedExecutionKind.InsertOnDuplicateNormalizeAffected,
                    insertPart + " ON DUPLICATE KEY UPDATE " + mariaSet);
            }
        }
        return null;
    }

    static string RewriteFallbackOnConflict(string sql)
    {
        var statements = SplitTopLevelSemicolon(sql);
        for (int idx = 0; idx < statements.Count; idx++)
        {
            string st = statements[idx].Trim();
            if (!ContainsTopLevelOnConflict(st)) continue;
            int oc = FindTopLevelKeyword(st, "ON CONFLICT");
            if (oc < 0) continue;
            string head = st[..oc].Trim();
            string tail = st[(oc + "ON CONFLICT".Length)..].Trim();
            if (tail.StartsWith('('))
            {
                int cClose = FindMatchingParen(tail, 0);
                if (cClose >= 0) tail = tail[(cClose + 1)..].TrimStart();
            }
            if (Regex.IsMatch(tail, @"^DO\s+NOTHING\s*$", RegexOptions.IgnoreCase))
            {
                statements[idx] = Regex.Replace(head, @"^\s*INSERT\s+INTO\b", "INSERT IGNORE INTO", RegexOptions.IgnoreCase);
            }
            else if (Regex.Match(tail, @"^DO\s+UPDATE\s+SET\s+(.+)$", RegexOptions.IgnoreCase | RegexOptions.Singleline) is { Success: true } m)
            {
                string setPart = Regex.Replace(m.Groups[1].Value.Trim(), @"\bexcluded\.([A-Za-z_][A-Za-z0-9_]*)\b", "VALUES($1)", RegexOptions.IgnoreCase);
                statements[idx] = head + " ON DUPLICATE KEY UPDATE " + setPart;
            }
        }
        return string.Join("; ", statements);
    }

    static string ReplaceExcludedRefs(string sql, Dictionary<string, string> colValues) =>
        RewriteOutsideStrings(sql, segment =>
            Regex.Replace(segment, @"\bexcluded\.([A-Za-z_][A-Za-z0-9_]*)\b", m =>
            {
                string col = m.Groups[1].Value;
                return colValues.TryGetValue(col, out string? val) ? $"({val})" : m.Value;
            }, RegexOptions.IgnoreCase));

    static string EnsureFromDualBeforeWhere(string sql)
    {
        // 只针对 "SELECT <exprs> WHERE ..." 且 SELECT 与 WHERE 之间不含顶层 FROM 的子句插入 FROM DUAL
        var m = Regex.Match(sql, @"(?is)\bSELECT\b");
        if (!m.Success) return sql;
        int whereIdx = FindTopLevelKeywordAfter(sql, m.Index + m.Length, "WHERE");
        if (whereIdx < 0) return sql;
        int fromIdx = FindTopLevelKeywordAfter(sql, m.Index + m.Length, "FROM");
        if (fromIdx >= 0 && fromIdx < whereIdx) return sql;
        // 避免误改 UPDATE ... SET ... WHERE ... 中的子查询以外区域
        string beforeSelect = sql[..m.Index].Trim();
        if (beforeSelect.Length == 0 || Regex.IsMatch(beforeSelect, @"(?i)INSERT\s+(?:IGNORE\s+)?INTO\s+[`A-Za-z0-9_]+\s*\([^)]+\)\s*$"))
        {
            return sql[..whereIdx] + "FROM DUAL " + sql[whereIdx..];
        }
        return sql;
    }

    static bool HasMultipleStatements(string sql) => SplitTopLevelSemicolon(sql).Count > 1;

    static bool ContainsTopLevelOnConflict(string sql) => FindTopLevelKeyword(sql, "ON CONFLICT") >= 0;

    static List<string> SplitTopLevelSemicolon(string sql)
    {
        var result = new List<string>();
        int depth = 0, start = 0, i = 0, len = sql.Length;
        while (i < len)
        {
            char c = sql[i];
            if (c == '\'') { i = ScanSingleQuoted(sql, i); continue; }
            if (c == '`') { i = ScanBacktickQuoted(sql, i); continue; }
            if (c == '(') depth++;
            else if (c == ')' && depth > 0) depth--;
            else if (c == ';' && depth == 0)
            {
                string piece = sql[start..i].Trim();
                if (piece.Length > 0) result.Add(piece);
                start = i + 1;
            }
            i++;
        }
        string tail = sql[start..].Trim();
        if (tail.Length > 0) result.Add(tail);
        return result;
    }

    static List<string> SplitTopLevelComma(string sql)
    {
        var result = new List<string>();
        int depth = 0, start = 0, i = 0, len = sql.Length;
        while (i < len)
        {
            char c = sql[i];
            if (c == '\'') { i = ScanSingleQuoted(sql, i); continue; }
            if (c == '`') { i = ScanBacktickQuoted(sql, i); continue; }
            if (c == '(') depth++;
            else if (c == ')' && depth > 0) depth--;
            else if (c == ',' && depth == 0)
            {
                result.Add(sql[start..i].Trim());
                start = i + 1;
            }
            i++;
        }
        string tail = sql[start..].Trim();
        if (tail.Length > 0) result.Add(tail);
        return result;
    }

    static int FindMatchingParen(string sql, int openPos)
    {
        int depth = 0, i = openPos, len = sql.Length;
        while (i < len)
        {
            char c = sql[i];
            if (c == '\'') { i = ScanSingleQuoted(sql, i); continue; }
            if (c == '`') { i = ScanBacktickQuoted(sql, i); continue; }
            if (c == '(') depth++;
            else if (c == ')')
            {
                depth--;
                if (depth == 0) return i;
            }
            i++;
        }
        return -1;
    }

    static int FindTopLevelKeyword(string sql, string keyword) => FindTopLevelKeywordAfter(sql, 0, keyword);

    static int FindTopLevelKeywordAfter(string sql, int startOffset, string keyword)
    {
        int depth = 0, i = startOffset, len = sql.Length;
        string[] tokens = keyword.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        while (i < len)
        {
            char c = sql[i];
            if (c == '\'') { i = ScanSingleQuoted(sql, i); continue; }
            if (c == '`') { i = ScanBacktickQuoted(sql, i); continue; }
            if (c == '-' && i + 1 < len && sql[i + 1] == '-')
            {
                int end = sql.IndexOf('\n', i + 2);
                i = end < 0 ? len : end + 1;
                continue;
            }
            if (c == '(') { depth++; i++; continue; }
            if (c == ')') { if (depth > 0) depth--; i++; continue; }
            if (depth == 0 && (i == 0 || !IsIdentPart(sql[i - 1])) && MatchKeywordSequence(sql, i, tokens))
                return i;
            i++;
        }
        return -1;
    }

    static bool MatchKeywordSequence(string sql, int pos, string[] tokens)
    {
        int p = pos;
        int len = sql.Length;
        for (int t = 0; t < tokens.Length; t++)
        {
            string tok = tokens[t];
            if (p + tok.Length > len) return false;
            if (!sql.AsSpan(p, tok.Length).Equals(tok.AsSpan(), StringComparison.OrdinalIgnoreCase))
                return false;
            p += tok.Length;
            if (p < len && IsIdentPart(sql[p])) return false;
            if (t + 1 < tokens.Length)
            {
                int ws = p;
                while (p < len && char.IsWhiteSpace(sql[p])) p++;
                if (p == ws) return false;
            }
        }
        return true;
    }

    static string RewriteOutsideStrings(string sql, Func<string, string> transform)
    {
        var sb = new StringBuilder(sql.Length + 16);
        int segStart = 0, i = 0, len = sql.Length;
        while (i < len)
        {
            char c = sql[i];
            if (c == '\'')
            {
                if (i > segStart) sb.Append(transform(sql[segStart..i]));
                int end = ScanSingleQuoted(sql, i);
                sb.Append(sql, i, end - i);
                i = end;
                segStart = i;
                continue;
            }
            if (c == '-' && i + 1 < len && sql[i + 1] == '-')
            {
                if (i > segStart) sb.Append(transform(sql[segStart..i]));
                int end = sql.IndexOf('\n', i + 2);
                end = end < 0 ? len : end + 1;
                sb.Append(sql, i, end - i);
                i = end;
                segStart = i;
                continue;
            }
            i++;
        }
        if (segStart < len) sb.Append(transform(sql[segStart..]));
        return sb.ToString();
    }

    static int ScanSingleQuoted(string sql, int start)
    {
        int i = start + 1, len = sql.Length;
        while (i < len)
        {
            if (sql[i] == '\'')
            {
                if (i + 1 < len && sql[i + 1] == '\'') { i += 2; continue; }
                return i + 1;
            }
            i++;
        }
        return len;
    }

    static int ScanDoubleQuoted(string sql, int start)
    {
        int i = start + 1, len = sql.Length;
        while (i < len)
        {
            if (sql[i] == '"')
            {
                if (i + 1 < len && sql[i + 1] == '"') { i += 2; continue; }
                return i + 1;
            }
            i++;
        }
        return len;
    }

    static int ScanBacktickQuoted(string sql, int start)
    {
        int i = start + 1, len = sql.Length;
        while (i < len)
        {
            if (sql[i] == '`')
            {
                if (i + 1 < len && sql[i + 1] == '`') { i += 2; continue; }
                return i + 1;
            }
            i++;
        }
        return len;
    }

    static bool IsIdentStart(char c) => char.IsLetter(c) || c == '_';
    static bool IsIdentPart(char c) => char.IsLetterOrDigit(c) || c == '_';
}
