# File Browser 私有网盘/文件共享服务器 交付与使用维护指南

> 最新预编译包：[Releases](https://github.com/zailushang2010/filebrowser-desktop/releases/latest)

---

## 🖼️ 软件界面全景图

![File Browser 桌面控制台界面](img/gui_preview.png)

---

## 📌 1. 项目简介与架构设计

本项目基于开源轻量级文件管理系统 File Browser 进行深度桌面化封装，专为 Windows 服务器与个人共享场景定制：
- **后端内核**：`filebrowser.exe`（Go 1.20.14 编译，可在 Windows 7 上运行，带图标和 `/dav/` WebDAV）
- **桌面控制台**：`FileBrowser_GUI.exe` (基于 C# .NET WinForm 架构开发，内置高清图标)
- **适配兼容性**：完美兼容 Windows 7 / Windows 10 / Windows 11 及 Windows Server 各版系统，锁定为全中文交互环境 (`zh-cn`)。

---

## 🌟 2. 核心功能特性一览

### 🚀 1. 闪电零残影后台隐藏
- **特性描述**：支持点击窗口关闭按钮时选择“最小化到后台”或“彻底退出程序”。
- **技术亮点**：采用 `Opacity = 0` 瞬时透明度归零技巧，彻底攻克 Windows 7 / DWM 桌面窗口渐变残影滞留问题。

### 🌐 2. WebDAV 共享与本地网络驱动器映射助手
- **特性描述**：内置专用的 **WebDAV 挂载助手**（控制台与网页前端侧边栏菜单均可呼出）。
- **映射本地 Z 盘**：支持一键将共享网盘映射为 Windows 本地 `Z:\` 盘，像操作本地硬盘一样方便；
- **多端连接指引**：内置 Windows 资源管理器、Mac Finder 以及手机端（Infuse / nPlayer / ES文件浏览器）的连接 SOP 指导。

### 🔒 3. 全局单实例 Mutex 锁与双击自动唤醒
- **特性描述**：系统内部强制确保仅运行一个控制台实例。
- **技术亮点**：当开机静默启动或程序已在后台运行时，再次双击 `FileBrowser_GUI.exe` 不会弹错或重复拉起“已停止”实例，而是利用 Win32 原生消息自动激活并前置呼出后台已有窗口。

### 🛡️ 4. 进程崩溃守护 (Guardian Keep-Alive)
- **特性描述**：内置崩溃保活 Timer（每 2 秒检测）。
- **技术亮点**：当 `filebrowser.exe` 内核意外被杀或崩溃时，控制台将静默无感自动重新拉起服务，保障共享不间断。

### 📂 5. 多目录汇总与单目录共享
- **单目录模式**：只共享一个文件夹。
- **多目录汇总**：可同时加入不同硬盘上的整盘或某个文件夹（例如 `D:\相册` + `E:\工作文档`）。控制台会用目录联接汇总到 `VirtualAllDrives`，网页里分别显示为 `D_相册`、`E_工作文档`。选择结果会记在 `share_sources.txt`。

### 📊 6. 磁盘容量看板与低容量预警
- **特性描述**：实时计算共享目录或所选硬盘组合的可用空间与总容量，当可用空间低于 10% 时自动红色警示。

### 📱 7. 局域网访问、手机扫码与防火墙一键放行
- **手机直连**：内置二维码卡片生成器，支持手机微信/相机扫码直连，并可导出分享卡片图片。
- **一键放行防火墙**：集成 Windows `netsh advfirewall` 指令，一键解除 TCP 端口封锁。
- **网络诊断**：内置端口监听与 IP 连通性一键诊断功能。

### 📝 8. 文件变动监控与排扰日志
- **特性描述**：集成 `FileSystemWatcher` 实时记录共享目录下的新建、修改、删除与重命名。
- **排扰设计**：取消 Windows 桌面气泡打扰，所有日志均在控制台黑底绿字框中静默输出，支持一键导出 `.txt` 日志文件。

### 🛠️ 9. 数据库一键可视化管理
- **快捷管理**：下拉菜单支持“一键备份数据库 (`.db.bak`)”、“从备份还原”、“清理系统临时缓存/符号链接”及“重置并初始化管理员为 admin/admin”。

### 🚚 10. 全自适应跨电脑便携运行
- **特性描述**：代码采用 `Application.ExecutablePath` 运行时物理路径反射，支持随拷随用、解压即用。开机自启路径自动在新电脑上修正注册表，无需手动配置。

---

## 🛠️ 3. 项目源码结构与编译构建指南

### 📁 项目核心目录文件清单
```
e:\github\filebrowser-master\
├── filebrowser.exe              # 核心 Go 文件服务内核
├── FileBrowser_GUI.exe          # C# 编译生成的桌面控制台主程序 (内置图标)
├── app.ico                      # 控制台与托盘高清图标
├── PROJECT_GUIDE.md             # 本运维使用交付文档
├── img/gui_preview.png          # 控制台界面预览图
├── gui_launcher\
│   ├── MainForm.cs              # 控制台主界面 C# 源码 (主开发文件)
│   └── FormMain.cs              # 界面源码镜像同步副本
```

### 🔨 重新编译命令行
1. **重新编译 Go 服务端（Windows 7 兼容，带图标）**：
   ```powershell
   # 必须用 Go 1.20.14 + package 模式。不要写 go build main.go（会丢掉图标）。
   # 不要对 Go 编译出的 exe 做 UpdateResource / 图标注入，会破坏 PE 导致 0xc0000005。
   powershell -ExecutionPolicy Bypass -File .\build-win7.ps1
   ```
   Windows 10/11 若要用当前仓库的新内核，必须用系统里的新版 Go，且同样走 package 模式：
   ```powershell
   go build -trimpath -ldflags "-s -w" -o filebrowser.exe .
   ```
   注意：Go 1.22 及以上无法在 Windows 7 上运行（`asmstdcall` / `PC=0x0` / `0xc0000005`）。
2. **重新编译 C# 桌面控制台 (使用 Windows 内置编译器)**：
   ```powershell
   C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /target:winexe /win32icon:e:\github\filebrowser-master\app.ico /out:e:\github\filebrowser-master\FileBrowser_GUI.exe e:\github\filebrowser-master\gui_launcher\MainForm.cs
   ```

---

## 📖 4. 快捷使用与 WebDAV 挂载 SOP

### 1. WebDAV 映射为本地磁盘 (Z: 盘) SOP
1. 先启动网盘服务，再点 **[WebDAV 挂载助手]**；
2. 连接地址应是 `http://局域网IP:端口/dav/`（不要再用 `/api/public/dl/`，那个是分享下载，会 404）；
3. 账号密码与网页登录相同（默认 `admin` / `admin`）；
4. 点击 **[一键映射为本地 Z: 盘]**，或在“此电脑”里手动映射上述地址；
5. Windows 用 HTTP 挂载时需允许 Basic 认证：以管理员运行控制台，或手动把 `WebClient\Parameters\BasicAuthLevel` 设为 `2` 并启动 `WebClient` 服务。

### 2. 账号密码忘记得恢复 SOP
1. 点击控制台界面上的 **[重置密码]** 按钮，确认后即可将管理员 `admin` 密码重新置为 `admin`。
2. 若数据库损坏，点击 **[数据库管理 ▼]** -> **[重置并初始化数据库]** 即可恢复出厂设置。

### 3. 同局域网手机/其他电脑连不上排查 SOP
1. 点击 **[放行防火墙]** 按钮，确认端口规则添加成功；
2. 点击 **[诊断网络]** 按钮查看端口监听状态与局域网实际分配 IP；
3. 检查控制台日志是否有红字报错。

---

## 📌 5. 维护防坑注意 (FAQ)

1. **`filebrowser.exe` 必须与 `FileBrowser_GUI.exe` 同目录**：控制台启动服务时会自动检测同目录下的 `filebrowser.exe`，切勿单独移动 GUI 程序。
2. **多目录汇总**：本地文件夹使用目录联接（`mklink /J`），一般不需要管理员。若挂载失败，再以管理员运行一次控制台。
3. **数据库备份建议**：在进行大版本升级或批量删除文件前，可随时点击 **[数据库管理 ▼]** -> **[备份数据库]** 生成 `.db.bak` 安全副本。
4. **Windows 7 上 `0xc0000005` / `PC=0x0` / `asmstdcall`**：这是 Go 1.21+ 运行时调用了 Win7 不存在的 API，不是图标损坏。请用 `build-win7.ps1`（Go 1.20.14 + v2.26.0 内核）重新编译 `filebrowser.exe`。
5. **filebrowser.exe 没有图标**：必须用 `go build .`（package 模式）并保证同目录有 `resource.syso`。`go build main.go` 不会链接 `.syso`。
