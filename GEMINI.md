---
description: Steam 创意工坊与模组简介底部联系方式规则（B站：Laffey144）
---

# 模组简介底部联系方式规则

在编写或更新任何模组的 **Steam 创意工坊简介**（`workshop.vdf` / `publish_to_workshop.ps1` 中的 `description` 字段）以及 **`README.md`** 时，必须在简介底部附上作者的 B 站账号作为备用反馈与联系入口，方便因 Steam 讨论区不可用而无法留言的玩家反馈问题。

## 联系方式
- **B站（Bilibili）**：`Laffey144`

## 推荐底部文案格式

### 中文简介底部（放在中文部分末尾或整篇简介最底部）
```text
【反馈与联系】
如无法在 Steam 评论区留言，可在 B站 搜索并私信/留言联系作者：Laffey144
```

### 双语简介底部（英文部分末尾对应补充）
```text
[Contact / Feedback]
If Steam comments are unavailable in your region, you can reach the author on Bilibili: Laffey144
```

## 注意事项
1. 写入 `workshop.vdf` 时使用**真实换行**（不要写字面 `\n`），且不要包含未转义的英文双引号 `"`。
2. `manifest.xml` 内的简短描述无需强行塞入联系方式（若空间充裕可酌情简写 `反馈/联系 B站：Laffey144`）。
