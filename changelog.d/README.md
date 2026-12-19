# 为 PR 添加变更记录

每个 PR 至少新增一个 `changelog.d/YYYYMMDD-<slug>.<type>.md`，例如
`20261219-s5a9-governance-and-ci.change.md`。请保留已合并片段的内容与文件名。如需纠错，另加片段说明。

- 日期使用有效的年月日。`slug` 由小写英文字母和数字组成，词间用单个连字符分隔。
- 类型可选 `fix`、`feature`、`change`、`docs`，分别对应功能修复、新增功能、工程调整、文档更新。
- 使用 UTF-8 和 LF，保留文件末尾换行。每份片段最多 16 KiB，不能含有合并冲突标记。
- YAML 头中填写一行非空的 `category`，正文包含一级标题、变更说明和验证记录。验证结果应标明执行范围及跳过项。

```markdown
---
category: 文档更新
---

# 修复安装说明中的链接

## 变更

安装说明改为链接到当前部署指南。

## 验证

已检查仓库内相对路径，目标文件存在。
```

`python scripts/check_changelog_fragments.py` 检查全部片段的格式。
暂存新增文件后运行 `python scripts/check_changelog_fragments.py --base origin/main`，
同时检查相对共同祖先是否新增了有效片段，以及历史片段是否保持原样。
使用 Fork 时，请将 `origin/main` 换成最新的上游目标分支。
