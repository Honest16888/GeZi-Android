<p align="center">
  <img src="https://raw.githubusercontent.com/huaotem-bot/GeZi-downloader/main/src/GeZi/Resources/app-logo.png" alt="GeZi Mobile" width="110">
</p>

<h1 align="center">鸽子下载 · Android 版（GeZi Mobile）</h1>

<p align="center">
  <img alt="最新版本" src="https://img.shields.io/github/v/release/Honest16888/GeZi-Android?label=%E6%9C%80%E6%96%B0%E7%89%88%E6%9C%AC&color=blue&logo=github">
  <img alt="versionCode" src="https://img.shields.io/badge/versionCode-86-7c3aed">
  <img alt="Android" src="https://img.shields.io/badge/Android-8.0%2B-%233DDC84?logo=android&logoColor=white">
  <img alt="iOS" src="https://img.shields.io/badge/iOS-15.0%2B_Beta-007AFF?logo=apple&logoColor=white">
  <img alt="协议" src="https://img.shields.io/badge/%E5%8D%8F%E8%AE%AE-AGPL--3.0-orange">
  <img alt="上游" src="https://img.shields.io/badge/%E5%86%85%E6%A0%B8%E5%A4%96%E9%83%A8-GeZi--downloader_v2.5.0_645%E6%8F%90%E4%BA%A4-lightgrey?style=flat&logo=github&logoColor=white">
</p>

> **六网盘下载器移动版** —— 夸克网盘 / UC网盘 / 阿里云盘 / 迅雷云盘 / 百度网盘 / 115网盘
>
> 分享链接解析 · 免转存直链 · 多线程下载 · 断点续传 · 边下边播 · 账号管理 · 深色模式 · 莫奈取色

<p align="center">
  <b>Android 正式版 <a href="https://github.com/Honest16888/GeZi-Android/releases/latest">v1.4.38</a></b>（versionCode 86）
  · <b>iOS 测试版 <a href="https://github.com/Honest16888/GeZi-Android/releases/tag/v1.4.38-ios-beta2">v1.4.38-ios-beta2</a></b>
  · <a href="https://github.com/Honest16888/GeZi-Android/releases">📦 全部版本</a>
</p>

本项目是桌面端 **[GeZi-downloader](https://github.com/huaotem-bot/GeZi-downloader)** 的移动端移植版（支持 **Android**、**iOS 测试版** 与 **Docker/NAS 无头版**），
内核（解析 / 协议 / 下载引擎）直接链接复用原项目源码，UI 与各端宿主为独立实现；已同步至上游 **v2.5.0**（645 个提交）。

---

## ✨ 功能特性

### 下载核心
- **六网盘支持**：夸克 / UC / 阿里云盘 / 迅雷云盘 / **百度网盘（⚠️ 测试中：登录已修复，取链仍在持续收敛，见 #5）** / **115网盘**，分享链接一键解析
- **免转存直链**：不占网盘空间，直接获取下载直链（引擎原生能力）
- **多线程下载**：按网盘分别可调线程（夸克/UC 64、阿里 32、迅雷 16、百度 16），并发任务数可调（引擎原生能力）
- **断点续传（v1.2.0）**：
  - 任务与进度持久化到 tasks.json，**杀进程 / 重启后自动恢复**为「已暂停」
  - 点「继续」→ 重取分享直链（失败自动兜底存档直链）→ 按**原路径**命中引擎 .geziresume 分片表，从断点接续
  - 免转存 / 过期直链等无法续传的场景，明确提示「请重新解析」
- **边下边播（v1.2.0）**：
  - 视频任务卡片新增 **「▶ 播放」** 按钮，应用内播放器直接播放下载中的文件
  - 本地流服务 /api/stream 支持 **HTTP Range 拖动进度**，未下到的位置自动等待文件生长
  - 播放位置自动上报**播放优先窗**（引擎 SetPlaybackPriority），拖到哪优先下到哪
  - 内置播放器不支持的格式一键「外部播放」（系统播放器打开流地址）
- **链接体验（v1.2.1）**：
  - 链接框一键 **「粘贴」** 按钮（后端 /api/clip 读系统剪贴板），不依赖长按
  - 输入非空时 **✕ 一键清除**
  - 长按粘贴加固（WebView LongClickable + 原生 text 选择），修复部分机型长按不弹菜单

### 账号与工具
- **扫码 / 验证码登录**：应用内 WebView 完成登录，Cookie 仅存本机
- **网速测速**：账号页各网盘「测速」显示连接延时与吞吐
- **网络自检**：`/api/netcheck` 对五个网盘域名做 DNS → TCP443 → HTTPS 三段探测，Docker/软路由连不通时一发定位（issue#1 实战验证）
- **运行日志**：设置页查看 + **一键复制**；百度取链全流程落日志（目录组 / 页参数 / 环节 errno / 耗时），排障不求人
- **应用内更新**：设置页「检查更新」→ 下载（内置 ghfast.top / gh-proxy.com / mirror.ghproxy.com 反代自动切换 + GitHub 直连，可自定义镜像前缀，专治 GitHub 打不开）→ 拉起系统安装；**启动4秒静默检查，发现新版弹窗提醒**（同版本只提醒一次，「立即更新」一键直达下载）；下载有**实时进度条**（百分比 + 已下/总量 + 镜像名），卡住有180秒/290秒双重超时兜底，不会无限转圈
  - ⚠️ **检查更新时请先关闭科学上网/代理**：代理出口 IP 常被 GitHub 限流，会看到「检查失败：GitHub API 返回403（网络不通或频率限制）」——关闭代理后即可正常显示；下载阶段的反代链不受影响
- **登录方式**：Android / iOS 应用内 WebView 登录（夸克/UC/115 自动桌面 UA，百度为页面内校验并抓运行时凭证），无头/Docker 版账号页「导Cookie」粘贴导入
- **登录态复核**：启动3秒后后台验证各网盘会话——过期 Cookie 如实显示「未登录」，网络异常不误判、重新登录即复活
- **下载目录可见**：首页常驻保存路径指示，任务列表显示每个文件的落盘路径，一键复制

### 界面
- **深浅双主题**：默认跟随系统深浅色自动切换；设置页「外观」可手动选 跟随系统 / 浅色 / 深色（记住选择）；深色 = 原黑色主题，浅色 = 白底黑字主题；系统状态栏 / 导航栏颜色同步
- **莫奈取色（Material You）**：设置页「外观」→ 主题色可选 默认蓝 / 壁纸取色 / 图片取色；壁纸取色在 Android 12+ 从壁纸主色生成整套强调色（换壁纸后随应用恢复自动更新），其他版本及 iOS 可从相册/文件选图取色；基于 Google material-color-utilities（Apache-2.0，见 Assets/ui/monet.LICENSE.txt）
- **深色 UI**：四页签（下载 / 任务 / 账号 / 设置），液态玻璃悬浮底栏（背景模糊 + 高饱和 + 镜面高光 + 滑动指示胶囊）、Geist / Geist Mono 本地字体、Phosphor 线性图标、统一字号 / 间距 / 圆角体系与页面过渡
- **首启引导**：所有文件访问权限申请 + 使用前须知（隐私说明 / 风险提示 / 开源声明）
- **设置页**：下载线程与并发配置、运行日志、使用教程、历史版本更新日志

## 📲 安装

### Android（Android 8.0+）

1. 打开 [Releases 页面](https://github.com/Honest16888/GeZi-Android/releases) 下载最新 APK，
   当前直链：[GeZiMobile-v1.4.38.apk](https://github.com/Honest16888/GeZi-Android/releases/download/v1.4.38/GeZiMobile-v1.4.38.apk)（约 39 MB，历史版本见 Releases）
2. 安装后首次启动按引导授予**所有文件访问**权限（用于写入公共下载目录）
3. 阅读并同意「使用前须知」（隐私说明 / 风险提示 / 开源声明）

> 默认保存目录：`/storage/emulated/0/Download/GeZi`，可在设置页修改。

### iOS（测试版 · iOS 15.0+）

1. 下载未签名 IPA：[GeZiMobile-v1.4.38-ios-beta2-unsigned.ipa](https://github.com/Honest16888/GeZi-Android/releases/download/v1.4.38-ios-beta2/GeZiMobile-v1.4.38-ios-beta2-unsigned.ipa)（约 3.7 MB，详见 [v1.4.38-ios-beta2](https://github.com/Honest16888/GeZi-Android/releases/tag/v1.4.38-ios-beta2)）
2. 通过 **巨魔（TrollStore，永久免签）** 直接安装，或使用 **AltStore / SideStore / Sideloadly / 爱思助手** 等工具以个人 Apple ID / 证书自签安装
3. 打开后进入「账号」页直接点 **「登录」** 即可使用应用内网页登录（支持全六网盘，自动提取 Cookie/Token 并同步至夸克/百度隐藏通道）

> 默认保存目录：系统 **「文件」App → 我的 iPhone → 鸽子下载**（沙盒 `Documents/GeZi`）。下载大文件时建议保持前台亮屏（已内置防息屏，切后台约 30 秒系统挂起前会保留 `.geziresume` 断点，回前台可续传）。

## 🕹️ 快速上手

1. **下载页**：粘贴分享链接（点「粘贴」按钮一键填入，有提取码就填）→ 点「解析」
2. **选文件**：勾选文件（文件夹点进再选），可用「全选 / 清空」
3. **开始下载**：点「下载选中」，到「任务」页查看进度
4. **断点续传**：中途杀掉 App 也没关系，重新打开 → 任务页 → 点「继续」，从断点接续
5. **边下边播**：视频任务点「▶ 播放」，可拖进度条；格式不支持点「外部播放」
6. **账号页**：登录网盘账号（扫码 / 验证码），可对各网盘「测速」查看延时与速度

## 🏗️ 架构

```
WebView / WKWebView UI (Assets/ui: HTML/CSS/JS)
  四页签 · 播放器浮层 · 首启引导
        |  HTTP 127.0.0.1:49527
Backend (C# / .NET 8 Android · .NET 10 iOS · Headless)
  ApiServer        本地 HTTP API（解析 / 任务 / 流）
  DownloadService  任务调度 + tasks.json 持久化
  AccountStore / SettingsStore / TaskStore
        |  链接复用（只读）
GeZi.Core / GeZi.Providers / DownloadEngine
  六网盘协议 · 分块调度 · .geziresume 续传
```

- **固定端口 49527**：WebView origin 稳定，localStorage 与同源流服务不因重启失效（被占用时回退随机端口）
- **本地 API 亮点接口**：
  - `/api/parse` 分享解析 · `/api/download` 入队下载
  - `/api/tasks` / `/api/task` 任务查询与暂停 / 继续 / 取消 / 移除
  - `/api/stream/{id}` 边下边播 Range 流（206/416，未下到位置自动等待）
  - `/api/priority` 播放优先窗 · `/api/open` 外部播放器
  - `/api/clip` 读剪贴板（粘贴按钮） · `/api/speedtest` 网盘测速

## 🔧 构建

### 环境要求

- **Android**：.NET SDK 8.0（含 `android` workload：`dotnet workload install android`）、JDK 17、Android SDK（Platform 34）
- **iOS**：macOS + Xcode 26.0 + .NET SDK 10.0（含 `ios` workload：`dotnet workload install ios`），或直接运行 GitHub Actions 工作流 `.github/workflows/build-ios.yml` 产出未签名 `.ipa`

### 目录结构（重要）

本仓库通过相对路径链接桌面端源码，克隆时需与原项目**并排放置**（请检出与当前垫片同步的 `v2.5.0` 标签）：

```
workspace/
├── GeZi-downloader/   # 原桌面端仓库（v2.5.0，只读依赖，勿改动）
└── GeZi-Android/      # 本仓库（Android / iOS / Headless）
```

```bash
git clone https://github.com/Honest16888/GeZi-Android.git
git clone --branch v2.5.0 https://github.com/huaotem-bot/GeZi-downloader.git   # 必需依赖
```

### 编译

```bash
# Android Release APK
cd GeZi-Android/src/GeZi.Mobile
dotnet publish -f net8.0-android -c Release
# 产物：bin/Release/net8.0-android/com.gezi.downloader-Signed.apk

# iOS 未签名 App（macOS）
cd ../GeZi.iOS
dotnet publish -f net10.0-ios26.0 -c Release -r ios-arm64 -p:EnableCodeSigning=false -p:BuildIpa=false
```

> ⚠️ 仓库路径不要含中文（如 `D:\项目文件\...`）：aapt2 会报 `APT2000: 系统找不到指定的文件 (2): ...\assets`。把仓库与 `GeZi-downloader` 放到纯 ASCII 路径（如 `C:\gezi-build\`）再编译即可。

## 📁 项目结构

```
GeZi-Android/
├── LICENSE                      # AGPL-3.0
├── README.md
├── NOTICE                       # 第三方 / 上游项目署名
├── .github/workflows/           # build-ios.yml（macOS 未签名 IPA 构建）
├── keystore/                    # 发布签名（测试密钥，可自行更换）
├── docker/                      # Dockerfile + docker-compose（NAS 无头部署）
├── shims/                       # 兼容垫片（DPAPI / WinHttp / JS 序列化等）
├── tools/                       # ws_eval.py · testserver.py · e2e_baidu.sh(百度E2E)
└── src/
    ├── GeZi.Core/               # 链接原项目：模型 / 工具 / 摘要
    ├── GeZi.Providers/          # 链接原项目：夸克/UC/阿里/迅雷/115协议（百度为本仓库新增）
    ├── GeZi.DownloadEngine/     # 链接原项目：下载调度 / 分块 / 校验 / .geziresume
    ├── GeZi.Headless/           # 无头宿主（Docker/NAS 版，复用 Backend + 网页 UI）
    ├── GeZi.iOS/                # iOS 宿主（测试版，复用 Backend + UI）
    │   ├── MainViewController.cs #  主 WKWebView / 剪贴板 / 分享 / 防息屏
    │   ├── LoginViewController.cs#  全六网盘内置 WKWebView 登录与 Cookie/Token 提取
    │   ├── QuarkWv.cs / PanWv.cs #  iOS 隐藏浏览器通道（夸克大文件 UA / 百度运行时抓参）
    │   └── Info.plist            #  「文件」App 共享与本机回环网络配置
    └── GeZi.Mobile/             # Android 宿主
        ├── Backend/             #   ApiServer / DownloadService / BaiduProvider / AccountStore
        ├── Assets/ui/           #   WebView 前端（HTML/CSS/JS，Android/iOS/Headless 共用）
        ├── MainActivity.cs      #   入口 Activity（含隐藏 WebView 运行时取参）
        ├── LoginActivity.cs     #   网盘登录 WebView
        └── AndroidManifest.xml
```

## 📜 更新日志

> 完整版内置于应用「设置页 → 更新日志」。

| 版本 | 日期 | 说明 |
|------|------|------|
| v1.4.38-ios-beta2 | 2027-01 | 新增 iOS 测试版（#22 / #23）：`GeZi.iOS` 宿主 + 全六网盘内置 `WKWebView` 登录 + 夸克/百度隐藏通道 + 「文件」App 导出与未签名 IPA |
| v1.4.38 | 2027-01 | 夸克大文件取直链 23018 修复（#20 ZiTanIOI）：file/download 切换夸克客户端 UA + 修正错误呈现 |
| v1.4.37 | 2027-01 | 夸克登录校验/解析/测速改走浏览器通道（#18 ZiTanIOI）：修校验卡住/Unknown/测速失败 |
| v1.4.36 | 2027-01 | 检查更新兼容代理/限流（#16 ZiTanIOI）：API403 自动回退非API通道 |
| v1.4.35 | 2027-01 | 旧版 WebView 兼容（#15 ZiTanIOI）：Chrome74 flex-gap 兜底 + 须知弹窗可点 |
| v1.4.34 | 2027-01 | 迅雷登录两修（#10）：深链 intent://xunleiapp:// 交系统处理 + 校验页面证据兜底 |
| v1.4.33 | 2027-01 | 关于卡片头图美化：logo+五徽章行（版本/versionCode 动态注入）+主题令牌自适应 |
| v1.4.32 | 2026-12 | 百度取链官方协议修复（#14 ZiTanIOI）：wap/init?surl + sharedownload 官方参数（#9） |
| v1.4.31 | 2026-12 | 夸克直链三组参数依次尝试 + 完整诊断日志（share_fid_token 命中数/tokens空数/响应原文） |
| v1.4.30 | 2026-12 | 修复夸克直链 quark23018：浏览器通道列表补取 share_fid_token |
| v1.4.29 | 2026-12 | 修复 Android 夸克解析/下载失败（#13 ZiTanIOI）：浏览器通道列表/直链兜底与 token 刷新，真机实测全链路 |
| v1.4.28 | 2026-12 | 莫奈取色 Material You（#12 ZiTanIOI）：默认蓝/壁纸取色(Android12+)/图片取色 |
| v1.4.27 | 2026-12 | 竞速根修：采样流被窗口取消毒 → 胜出后全新连接正式下载（修「胜出即 ObjectDisposed」） |
| v1.4.17 | 2026-12 | 根治旧界面+新后端：no-store + 版本化 UI 地址 + GitHub 请求防缓存 |
| v1.4.16 | 2026-12 | 深浅双主题（默认跟随系统，设置页「外观」可手动切换）；登录态复核显示真实原因，夸克改走隐藏 WebView 浏览器通道复核 |
| v1.4.15 | 2026-12 | 夸克解析根本修复：TLS 指纹风控 → 隐藏 WebView 浏览器通道三步兜底 |
| v1.4.14 | 2026-12 | 更新源换血：揪出70KB错误页真凶 ghproxy.cfd，换入三源 PK 实测通过 |
| v1.4.13 | 2026-12 | 网络韧性：连接池轮换+校验/解析单次重试（修「网页通但接口挂」） |
| v1.4.12 | 2026-12 | 更新下载错误页陷阱：选源验 APK 魔数，吐得快的错误页不再赢过真包 |
| v1.4.11 | 2026-12 | 日志可读性：网盘名替代枚举名（C139→百度网盘）、空原因兜底 |
| v1.4.10 | 2026-12 | 更新源大换血：实测新反代 gh.monlor.com/ghproxy.cfd 入列（修「检查能过、下载全挂」） |
| v1.4.9 | 2026-12 | 修复夸克/UC登录校验失败（#10）：校验前刷 provider、页面证据兜底、失败文案可操作 |
| v1.4.8 | 2026-12 | 更新体验：弹窗去 markdown、镜像列表换血、竞速零可用自动重试+分源报错 |
| v1.4.7 | 2026-12 | 百度 sign 补抓（#9）：locals.get 异步适配器二阶段取回 sign/ts |
| v1.4.6 | 2026-12 | 更新下载竞速 v2：2.5秒吞吐窗口选最快源（修「第一次快后面慢」） |
| v1.4.5 | 2026-12 | 修复115登录无网页入口（并入桌面 UA+宽视口分支，同夸克/UC 方案） |
| v1.4.4 | 2026-12 | 百度取链最终解法（#9）：sharedownload 被拦后自动转存+自有盘 api/download 出 PCS 直链 |
| v1.4.3 | 2026-12 | 修复115登录页打不开（web.115.com 已停用，改走115.com） |
| v1.4.2 | 2026-12 | 修复115在账号页不可见：State/复核两处硬编码数组补 Pan115 |
| v1.4.1 | 2026-12 | 新增115网盘（六网盘）：复用上游 Pan115Client，解析/登录/线程/测速打通 |
| v1.4.0 | 2026-12 | 同步上游 v2.5.0（202 提交）：卡99%/暂停建连/续传卡顿/无限重试/夸克线程硬顶/账号污染等引擎修复 |
| v1.3.37 | 2026-12 | 修复取链失败任务表无痕（#6）：失败落 Failed 任务卡并显示错误原因 |
| v1.3.36 | 2026-12 | 应用图标换回原项目 app-logo（#8，ZiTanIOI 建议），AGPL 复用上游资源 |
| v1.3.35 | 2026-12 | 合入 PR#7（ZiTanIOI）：液态玻璃 UI 全面重设计 + Geist 字体 + Phosphor 图标；修复任务暂停无反应；按钮按压反馈 |
| v1.3.34 | 2026-12 | 合入 issue#3（aidawangzero 第二批）：CookieProvider 实时 Cookie、续期即落盘、Cancelling 保护、移除清残留、__pus 提醒 |
| v1.3.33 | 2026-12 | 按报告人实测：tplconfig fields 逗号形+app_id、sign/ts 成对同源、列表翻页上限3 |
| v1.3.32 | 2026-12 | 官方 ajaxSend 钩子实锤：download/sharedownload 需 jsToken+logid（非 sign），抓取并注入 |
| v1.3.31 | 2026-12 | 取链接口参数补齐（filemetas bdstoken/app_id、空 sign 不拼、sharedownload sekey） |
| v1.3.30 | 2026-12 | filemetas 预取前置（命中即跳过慢速列表），Referer 改分享地址 |
| v1.3.29 | 2026-12 | 接入官方 /api/filemetas 换 dlink（无需 sign），取链五级链 |
| v1.3.28 | 2026-12 | dbg 决定性升级：file_list 首项文件名/isdir/dlink 长度/命中数 |
| v1.3.27 | 2026-12 | 抓 yunData.file_list[].dlink（官方页面同款来源，无需 sign），取链优先直用 |
| v1.3.26 | 2026-12 | 运行时抓取水合重试（1.5s×3）+ yunData/locals 键名诊断日志 |
| v1.3.25 | 2026-12 | 分享页改桌面 UA（移动 UA 是空壳 SPA，桌面 UA 才有 yunData 内联 sign/timestamp） |
| v1.3.24 | 2026-12 | 修复数字字段解析（fs_id/uk/sign JStr 取空 → dlink 匹配不上、8001 缺 uk）：全改 DeepGet + 首项字段日志 |
| v1.3.23 | 2026-12 | 修复列直链 dir errno2（分享根在路径中段）：后缀逐级截断重试，命中取 dlink（自带签名） |
| v1.3.22 | 2026-12 | tplconfig DeepGet 递归解析 + raw 响应日志；VerifyAsync 超时友好文案 |
| v1.3.21 | 2026-12 | tplconfig 参数形态修正（shareid 传码报 -12 → shorturl / 数字id+uk 两形态重试，带 pwd） |
| v1.3.20 | 2026-12 | 取链新增 tplconfig 接口拿 sign/timestamp（新版分享页不再放页面运行时） |
| v1.3.19 | 2026-12 | 修复取链运行时抓取类型错（ScrapeJs 返回对象而非字符串）；取链超时友好文案 |
| v1.3.18 | 2026-12 | 修复 errno 解析正则前导空格（登录校验永 -999 的最后一环）；真机 quota/list 已回 errno0 |
| v1.3.17 | 2026-12 | 修复两阶段探针哨兵错判（raw=P 过早取结果）：进行中 P→继续轮询×8，超时 -998 raw=PENDING |
| v1.3.16 | 2026-12 | 修复百度探针 raw={} 根因（部分 WebView 不等待 Promise）：两阶段探针同步取结果；登录态复核补英文关键词 |
| v1.3.15 | 2026-12 | 新版本弹窗提醒；百度探针 api/quota 优先 + window 键名指纹（修 raw={} 空对象形态）；启动复核登录态；设置页全卡片折叠；须知补免责声明 |
| v1.3.14 | 2026-12 | 应用更新下载进度条（百分比 + 已下/总量 + 镜像名，0.8s 轮询） |
| v1.3.13 | 2026-12 | 修复更新下载卡死「下载中」（可取消读取+单飞+客户端看门狗）；同步上游 GeZi-downloader v2.4.5 |
| v1.3.12 | 2026-12 | 修复百度登录探针 errno=-999（#5）：三种返回形态识别 + 失败重试 + raw 日志；bdstoken 脚本文本/window 全局兜底抓取 |
| v1.3.11 | 2026-12 | 应用内更新（#4）：检查更新 → 多反代候选下载（可自定义镜像前缀）→ 拉起系统安装 |
| v1.3.10 | 2026-12 | 修复夸克/UC 下载 HTTP412：取链前刷新会话凭证 __puus（轮换后旧凭证签的直链被 CDN 拒），412 重取链自愈 |
| v1.3.9 | 2026-12 | 合入 issue#1(aidawangzero) 四项修复：设置保存失效 / 任务队列卡死与取消无响应 / Cancelling 轮询 / 上游 AccountId 适配；Docker host 网络方案；百度标记测试中 |
| v1.3.8 | 2026-12 | 运行日志一键复制；隐藏 WebView 运行时抓 sign/bdstoken；页面片段日志 |
| v1.3.7 | 2026-12 | 登录进网盘首页页面内校验抓运行时 bdstoken；取链列表 bdstoken 回退已存 token；校验写日志 |
| v1.3.6 | 2026-12 | 下载按钮「取链中」反馈 +75s 客户端超时兜底；百度接口15s 超时；取链全流程日志 |
| v1.3.5 | 2026-12 | 取直链 root-first 根治 dir=基目录 errno2；登录页内 fetch 校验 + 抓运行时 bdstoken；外部校验 disk/main 会话复核 |
| v1.3.4 | 2026-12 | 百度补 bdstoken（自愈获取并保存）；新增 api/sharedownload 兜底取链；X-Requested-With；诊断带 bdstoken 长度 |
| v1.3.3 | 2026-12 | 百度 API 用登录 WebView 真实 UA；校验失败 quota 复核 + BDUSS 长度/Cookie 名单诊断 |
| v1.3.2 | 2026-12 | 百度取直链带分享页 sign/timestamp/bdstoken；错误信息带 errno+环节；解析成功文案修复 undefined |
| v1.3.1 | 2026-12 | 退出登录清除 WebView Cookie；百度 BDUSS 有效性校验 + 校验失败自动刷新登录页；账号卡片自动刷新 |
| v1.3.0 | 2026-12 | 新增百度网盘：解析 / 子目录 / 免转存直链 / 断点续传 / 边下边播 |
| v1.2.2 | 2026-12 | Docker/NAS 无头版（GeZi.Headless + docker-compose）；账号页平台化「登录 / 导Cookie」 |
| v1.2.1 | 2026-12-05 | 链接框「粘贴」按钮 + ✕ 一键清除；长按粘贴加固（LongClickable + 原生选择） |
| v1.2.0 | 2026-12-05 | **断点续传**（tasks.json 持久化 / 杀进程恢复 / .geziresume 断点接续）；**边下边播**（应用内播放器 / Range 流 / 播放优先窗 / 外部播放） |
| v1.1.4 | 2026-12 | 设置页使用教程与更新日志；账号页各网盘测速与连接延时；须知同意标记持久化；固定本地端口 49527 |
| v1.1.3 | 2026-12 | 全选 / 清空按钮增加点击反馈，空选择与纯文件夹目录不再无响应 |
| v1.1.2 | 2026-12 | 修复分享解析后文件列表无法上下滑动、底部文件夹无法查看 |
| v1.1.1 | 2026-12 | 整体外观升级：底部导航动效、页面过渡、进度流光；新增完整隐私政策 |
| v1.1.0 | 2026-12 | 首个 APK 发布：四网盘解析下载 / 账号登录 / 深色 UI |

## 🔒 隐私说明

- 本应用**完全在本机运行**，解析与下载直连各网盘官方服务器，无任何第三方中转、无统计上报
- 账号 Cookie / 令牌仅保存在应用私有目录（Android：`/data/data/com.gezi.downloader/`；iOS：`Library/Application Support/GeZi`），卸载即删除
- 任务记录（`tasks.json`）、设置（`settings.json`）同样仅存本机私有目录
- 所需权限：`INTERNET`（网络）、所有文件访问（写公共下载目录）、通知（下载进度）
- 剪贴板读取仅发生在用户主动点「粘贴」按钮时，不后台采集

## ⚠️ 免责声明

请仅下载你有权保存的内容。因使用本工具产生的一切后果（账号风控、版权争议等）由使用者自行承担。
本应用与夸克 / UC / 阿里 / 迅雷 / 百度等网盘官方无任何关联。

## 📜 开源声明与署名

- 本项目基于 **[GeZi-downloader](https://github.com/huaotem-bot/GeZi-downloader)**（桌面版，.NET Framework 4.8 + WPF）二次开发，
  解析协议、夸克/UC/阿里/迅雷客户端与下载引擎代码直接复用自该项目（百度网盘为本仓库新增），**版权归原作者所有**。
- 详见 [NOTICE](NOTICE) 文件。
- 本项目整体遵循 **[AGPL-3.0](LICENSE)** 协议开源。

## 🙏 贡献者

- **[aidawangzero](https://github.com/aidawangzero)** — 提出 [#1](https://github.com/Honest16888/GeZi-Android/issues/1)（Docker/NAS 需求），在 iStoreOS + OpenClash 软路由环境完成实测部署，并贡献四项修复：上游 .NET8/Linux 编译适配、Web 设置保存失效、任务批次卡「排队中」与取消无响应、以及容器 host 网络方案。致谢！
- **[kotiyaNH](https://github.com/kotiyaNH)** — 提出并长期跟测 [#5](https://github.com/Honest16888/GeZi-Android/issues/5)（百度登录/取链），提供二十多轮真机日志，把 errno -999 → WebView 不等待 Promise → jsToken+logid → tplconfig fields 的坑逐个钉死；并在其 iOS 侧跑通最终解法后公开分享（fields 逗号形 + 转存 PCS 分段），直接塑造了 v1.3.15~v1.3.33 的百度修复线。致谢！
- **[ZiTanIOI](https://github.com/ZiTanIOI)** — 提交 [#7](https://github.com/Honest16888/GeZi-Android/pull/7)：液态玻璃底栏/顶栏 + Geist 字体 + Phosphor 图标的全套 UI 重设计（保留全部元素 ID 与行为），并修复「任务暂停无反应」（快照同步 + 忽略在途帧 + 前端乐观更新）与按钮按压反馈；附12项反射单测与全设备宽度实测。致谢！

## 🐳 Docker / NAS 部署（无头版）

不想装 APK、想在 NAS/服务器上 7×24 后台下载？用 **GeZi.Headless** 无头宿主：
同一套 Backend + 同一套网页 UI，浏览器访问 `http://<NAS-IP>:49527` 即用。

### 前提

- 服务器上同时克隆**两个仓库**（构建上下文需要链接的原项目源码）：
  ```bash
  git clone https://github.com/YOUR_NAME/GeZi-Android.git
  git clone https://github.com/huaotem-bot/GeZi-downloader.git   # 必需依赖
  ```
- 已安装 Docker（含 compose 插件）

### 启动

```bash
cd GeZiMobile/docker
docker compose up -d --build
```

浏览器打开 `http://<NAS-IP>:49527` → 账号页点 **「导Cookie」** 粘贴网盘 Cookie 完成登录
（无头环境没有内置 WebView，登录方式与手机版不同）。

### 配置

| 项 | 说明 |
|----|------|
| 下载目录 | `docker-compose.yml` 中 `./downloads:/downloads`，改成 NAS 实际共享目录（如 `/volume1/downloads`） |
| 数据目录 | `./data:/data` — 账号 / 设置 / 任务持久化（tasks.json 等） |
| 端口 | 默认 `49527`，改 compose 的 `ports` 与 `GEZI_PORT` |
| 时区 | 默认 `Asia/Shanghai` |

### 连通性排查

- **全部 Connection refused / 解析失败**：在 NAS 上执行
  `curl http://127.0.0.1:49527/api/netcheck` —— 对五个网盘域名做
  DNS → TCP443 → HTTPS 三段探测，直接指出断在哪一层
- **软路由 / OpenClash 环境**（bridge 网段443被拦截）：compose 改
  `network_mode: host`（同时注释掉 `ports`）
- **宿主机代理环境**：docker 同目录建 `.env` 写
  `GEZI_PROXY=http://IP:PORT`，容器内请求走该代理；默认空值 = 直连

### 说明

- 无头版与手机版**功能一致**：解析 / 多线程 / 断点续传 / 边下边播（Range 流）全支持；
  差异仅在登录方式（导Cookie）与「粘贴」按钮（浏览器手动粘贴兜底）。
- 局域网直接访问，**无鉴权**——只建议在受信内网使用，勿直接暴露公网。
- 镜像按**构建机架构自动选择** runtime（x86_64 → linux-x64，arm64 → linux-arm64），
  x86 与 ARM NAS 均可直接 `docker compose up -d --build`。

## 📄 许可证

本项目整体采用 **GNU Affero General Public License v3.0（AGPL-3.0）** 开源，全文见 [LICENSE](LICENSE)，
第三方资产与上游署名见 [NOTICE](NOTICE)。

### 对复刻 / 二次开发者的要求（AGPL-3.0 核心义务）

无论个人还是组织，只要**复刻、魔改、再分发**本项目（含套壳、换皮、发布衍生 APK、搭建对外服务），都必须：

1. **署名（必须保留）**——不得抹除原作者与上游的版权信息，建议在你的项目 README / 关于页 / 开源声明中至少包含：
   > 基于 **[Honest16888/GeZi-Android](https://github.com/Honest16888/GeZi-Android)**（AGPL-3.0）二次开发；原项目为
   > **[huaotem-bot/GeZi-downloader](https://github.com/huaotem-bot/GeZi-downloader)**，版权归原作者所有。
   - 同时保留本仓库的 `LICENSE`、`NOTICE` 文件；NOTICE 中的第三方资产（Geist 字体 OFL-1.1、Phosphor Icons MIT、应用图标等）署名也需随附
2. **相同方式共享（传染性）**——基于本项目的衍生作品**必须同样以 AGPL-3.0 开源**，不得闭源、不得私有化分发
3. **网络服务也须开源**——若把复刻版部署为对外提供的网络服务，必须向该服务的用户提供其对应的完整源码（AGPL 的网络条款）
4. **保留许可证与声明**——分发时完整附带 `LICENSE` + `NOTICE`，不得删除、篡改版权头与免责声明
5. **无官方关联**——复刻版同样不得暗示与夸克 / UC / 阿里 / 迅雷 / 百度等网盘官方存在任何关联

> ⚠️ 未署名的复刻、闭源分发均违反 AGPL-3.0，原作者保留追究版权责任的权利。
> 以上为许可条款的通俗说明（非法律意见），具体以 [LICENSE](LICENSE) 全文为准。

## ⭐ Star History

[![Star History Chart](https://api.star-history.com/svg?repos=Honest16888/GeZi-Android&type=Date)](https://star-history.com/#Honest16888/GeZi-Android&Date)

> 图表由 [star-history.com](https://star-history.com/#Honest16888/GeZi-Android&Date) 生成，点击可查看交互版（支持按周/按月切换）。喜欢本项目的话，欢迎点个 ⭐ Star 支持一下！

📊 **README 访问人数**：![访客统计](https://visitor-badge.laobi.icu/badge?page_id=Honest16888.GeZi-Android)

> 计数由 [visitor-badge.laobi.icu](https://visitor-badge.laobi.icu) 提供，每次加载本页 +1（GitHub 图片代理有缓存，数字会有少量延迟）。
