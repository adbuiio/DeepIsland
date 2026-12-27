# DeepIsland
a Island for Win11, .NET C#
<div align="center">

# DeepIsland

**Windows 上的轻量灵动岛 · 桌面控制中心**

[![License](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11-0078D4.svg)](#)
[![.NET](https://img.shields.io/badge/.NET-Desktop-512BD4.svg)](#)
[![Single EXE](https://img.shields.io/badge/distribution-single%20exe-2ea44f.svg)](#)
[![Community](https://img.shields.io/badge/status-community%20project-yellow.svg)](#)

> **Unofficial / Community project** — built entirely with DeepSeek.  
> Not affiliated with or endorsed by DeepSeek.  
> 非官方 / 社区项目 — 完全由 DeepSeek 构建，与 DeepSeek 官方无关联，亦未获其背书。

</div>

---

## ✨ 它是啥

不是 Electron 套壳，不是 PPT 动画，也不是“啥都有啥都不精”的大杂烩。

DeepIsland 把几个高频系统能力，塞进一个高颜值、低占用、会 duang 的常驻小岛里：

> **迷你任务管理器 + CMD 终端 + 通知中心 + 媒体控制台**

主体只有一个 `.exe`，绿色便携，卸载 = 删文件。

---

## 🚀 核心能力

| 模块 | 说明 |
|---|---|
| 🔔 通知拦截 | 监听 Windows 系统通知，消息刚弹就上岛，不拖 5 秒 |
| 📊 系统监控 | CPU / RAM 实时曲线 + 精确探针 |
| 🎵 媒体控制 | 歌名、进度、播放 / 暂停 / 切歌 |
| 💻 CMD 面板 | 内置命令终端，默认用户目录，普通权限 |
| 📌 置顶 / 自动收起 | 随叫随到，不占地方 |
| 🫠 果冻动效 | 展开收起 Q 弹回弹，动效不亚于果冻 |
| 🌊 水感彩蛋 | 鼠标靠近岛边缘，像水一样吸附的视觉反馈 |
| 🧩 插件系统 | 支持 `.dll` 插件，开放接口，功能靠社区扩展 |
| 🌐 网络速度 | 插件已支持上下行速度实时预览 |
| 🪄 最小化动效 | macOS Genie 风格致敬，收进 Dock 的味道 |

---

## 🧊 为什么不是 Electron

- 原生 C# 桌面路线，不是 WebView 套壳
- 主体单 `.exe`，没有几百 MB 运行时包袱
- CPU 低、内存稳、几乎不占硬盘读写
- 动效流畅，不是一拖就卡成 PPT
- 卸干净：删 exe 就完事

---

## 🧩 插件生态

- 支持加载 `.dll`
- 对外开放接口
- 可扩展：网络探针、系统监控、快捷操作、外部工具联动
- 插件与主岛隔离，单个插件崩了不该带走主岛
- 后续补最小模板 + API 文档

> 社区想加天气、股票、下载进度、虚拟机状态？自己写插件，本体保持轻 😎

---

## 📸 截图

<div align="center">

> 在这里放你的实际截图 / GIF

`主面板` · `通知上岛` · `媒体控制` · `CMD 面板` · `水感彩蛋`

</div>

---

## 📦 运行

1. 下载 Release 中的 `DeepIsland.exe`
2. 双击运行
3. 首次使用请允许系统通知监听权限
4. 不需要的功能可在设置里关闭

> 目前默认即用，暂无复杂配置系统。  
> 后续会补极简 JSON 配置，不写注册表，不搞数据库。

---

## ⚠️ CMD 面板说明

- 工作目录：当前用户目录
- 默认普通权限
- **会用 CMD 的，能是啥好玩意儿？** 😂
- 误操作后果自负，重要文件请备份

---

## 🛡️ 安全与隐私

- 通知内容默认仅本地处理，不主动上传
- 插件请从可信来源获取，加载 `.dll` 意味着代码执行
- 高频通知 / 插件轮询可能影响占用，会持续优化
- 低配机器可关闭花哨动效

---

## 🧪 已知事项

- 目前为社区项目，非 DeepSeek 官方出品
- 插件生态、配置系统、通知队列仍在持续完善
- 欢迎 Issue / PR / 插件投稿

---

## 📄 License

见仓库 `LICENSE` 文件。

---

<div align="center">

**DeepIsland — 让 Windows 桌面，duang 一下。**

`User NB, I'm NB.`

</div>
