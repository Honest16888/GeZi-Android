# 鸽子下载 · Android 版（GeZi Mobile）

> **四网盘下载器手机版** —— 夸克网盘 / UC网盘 / 阿里云盘 / 迅雷云盘，
> 分享链接解析、免转存直链、多线程下载、账号管理、深色模式。

本项目是桌面端 **[GeZi-downloader](https://github.com/huaotem-bot/GeZi-downloader)** 的 Android 移植版，
内核（解析 / 协议 / 下载引擎）直接链接复用原项目源码，UI 与宿主为独立实现。

---

## ✨ 功能特性

- **四网盘支持**：夸克 / UC / 阿里云盘 / 迅雷云盘，分享链接一键解析
- **免转存直链**：不占网盘空间，直接获取下载直链
- **多线程下载**：按网盘分别可调线程（夸克/UC 64、阿里 32、迅雷 16），并发任务数可调
- **扫码 / 验证码登录**：应用内 WebView 完成登录，Cookie 仅存本机
- **下载目录可见**：首页常驻保存路径指示，任务列表显示每个文件的落盘路径，一键复制
- **断点续传**：任务可暂停 / 恢复 / 取消，链接过期自动刷新重试
- **深色 UI**：四页签（下载 / 任务 / 账号 / 设置）

## 📲 安装

1. 打开 [Releases 页面](https://github.com/Honest16888/GeZi-Android/releases) 下载最新 APK，
   直链：[com.gezi.downloader-v1.1.0-Signed.apk](https://github.com/Honest16888/GeZi-Android/releases/download/v1.1.0/com.gezi.downloader-v1.1.0-Signed.apk)（约 31 MB）
2. 安装后首次启动按引导授予**所有文件访问**权限（用于写入公共下载目录）
3. 阅读并同意「使用前须知」（隐私说明 / 风险提示 / 开源声明）

> 默认保存目录：`/storage/emulated/0/Download/GeZi`，可在设置页修改。

## 🔧 构建

### 环境要求

- .NET SDK 8.0（含 `android` workload：`dotnet workload install android`）
- JDK 17
- Android SDK（Platform 34）

### 目录结构（重要）

本仓库通过相对路径链接桌面端源码，克隆时需与原项目**并排放置**：

```
workspace/
├── GeZi-downloader/   # 原桌面端仓库（只读依赖，勿改动）
└── GeZiMobile/        # 本仓库（Android 移植）
```

```bash
git clone https://github.com/YOUR_NAME/GeZi-Android.git
git clone https://github.com/huaotem-bot/GeZi-downloader.git   # 必需依赖
```

### 编译

```bash
cd GeZiMobile/src/GeZi.Mobile
dotnet publish -f net8.0-android -c Release
```

产物：`bin/Release/net8.0-android/com.gezi.downloader-Signed.apk`

## 📁 项目结构

```
GeZiMobile/
├── LICENSE                      # AGPL-3.0
├── README.md
├── NOTICE                       # 第三方 / 上游项目署名
├── keystore/                    # 发布签名（测试密钥，可自行更换）
└── src/
    ├── GeZi.Core/               # 链接原项目：模型 / 工具 / 摘要
    ├── GeZi.Providers/          # 链接原项目：四网盘协议实现
    ├── GeZi.DownloadEngine/     # 链接原项目：下载调度 / 分块 / 校验
    ├── GeZi.Mobile/             # Android 宿主（本仓库独有）
    │   ├── Backend/             #   本地 HTTP API / 账号存储 / 下载服务
    │   ├── Assets/ui/           #   WebView 前端（HTML/CSS/JS）
    │   ├── MainActivity.cs      #   入口 Activity
    │   ├── LoginActivity.cs     #   网盘登录 WebView
    │   └── AndroidManifest.xml
    └── shims/                   # 原项目依赖的兼容垫片
```

## 🔒 隐私说明

- 本应用**完全在本机运行**，解析与下载直连各网盘官方服务器，无任何第三方中转、无统计上报
- 账号 Cookie / 令牌仅保存在应用私有目录（`/data/data/com.gezi.downloader/`），卸载即删除
- 所需权限：`INTERNET`（网络）、所有文件访问（写公共下载目录）、通知（下载进度）

## ⚠️ 免责声明

请仅下载你有权保存的内容。因使用本工具产生的一切后果（账号风控、版权争议等）由使用者自行承担。
本应用与夸克 / UC / 阿里 / 迅雷等网盘官方无任何关联。

## 📜 开源声明与署名

- 本项目基于 **[GeZi-downloader](https://github.com/huaotem-bot/GeZi-downloader)**（桌面版，.NET Framework 4.8 + WPF）二次开发，
  解析协议、四网盘客户端与下载引擎代码直接复用自该项目，**版权归原作者所有**。
- 详见 [NOTICE](NOTICE) 文件。
- 本项目整体遵循 **[AGPL-3.0](LICENSE)** 协议开源。

## 📄 许可证

GNU Affero General Public License v3.0，详见 [LICENSE](LICENSE)。
