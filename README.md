# Probably Stolen Mods / 《深空当铺：可能是偷的》模组源码仓库

作者：`[♡凉宫千奈♡]花咲川三年生弦巻こころ`

本仓库用于存放《深空当铺：可能是偷的》（Probably Stolen, Steam AppID `4348910`）自制模组的源码、本地化文件与工作区规则（[`GEMINI.md`](./GEMINI.md)）。

## 模组列表

- **[`GuaranteedJunkerSign/`](./GuaranteedJunkerSign/)** — **废旧机器灯牌必出 / Guaranteed Junker Sign**（`v1.1.2`，适配 `1.*` / `1.0.2.2`，Steam 创意工坊 ID：`3854786876`）
  - 支持在官方「模组配置」界面自由调整废料客霓虹灯牌的强度与保底曲线（默认 `45% +20%/day (Pity)`，也支持 `100%` 必出、自定义及游戏原版）。
  - 支持「废料灯牌优先占位」，避免武器许可证、拾荒代币、黑灯或其他灯牌抢光随机顾客名额。
- **[`SmartShowcasePriority/`](./SmartShowcasePriority/)** — **展示柜招揽优化 / Smart Showcase Priority**（`v1.1.1`，适配 `1.*` / `1.0.2.2`）
  - 支持在官方「模组配置」中为全部 12 类原版灯牌/许可证/证书 + 第三方模组证书独立设定 1~5 档优先度（如把 25% 重型枪械灯牌调至 1 档最高），同档内支持 `100% 优先` / 概率降序 / 每日确定性随机轮换 / 原版顺序，顾客群体面板 UI 实时同步。
  - 默认修复重复顾客或被拦截顾客“人没来却白扣名额”的原版漏洞，并提供可选的「100% 必出项突破名额上限」开关。

## 本地编译

通过 `-p:GameDir=...` 或 `-p:ManagedDir=...` 指定游戏目录即可编译：

```bash
dotnet build GuaranteedJunkerSign/GuaranteedJunkerSign.csproj -c Release -p:GameDir="C:\Path\To\Probably Stolen"
dotnet build SmartShowcasePriority/SmartShowcasePriority.csproj -c Release -p:GameDir="C:\Path\To\Probably Stolen"
```

---

【反馈与联系】
如无法在 Steam 评论区留言，可在 B站 搜索并私信/留言联系作者：Laffey144

[Contact / Feedback]
If Steam comments are unavailable in your region, you can reach the author on Bilibili: Laffey144
