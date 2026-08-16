# File Browser 桌面版

Windows 上一键启动的私有网盘。解压后双击 `FileBrowser_GUI.exe` 即可共享文件夹，手机、电脑用浏览器访问，也支持 WebDAV 映射成本地磁盘。

兼容 **Windows 7 / 10 / 11** 及 Windows Server，界面默认中文。

[![下载 Release](https://img.shields.io/github/v/release/zailushang2010/filebrowser-desktop)](https://github.com/zailushang2010/filebrowser-desktop/releases/latest)
[![License](https://img.shields.io/badge/license-Apache--2.0-blue.svg)](LICENSE)

📦 **[下载最新版](https://github.com/zailushang2010/filebrowser-desktop/releases/latest)**　·　📖 [使用说明](PROJECT_GUIDE.md)

---

## 界面

### 桌面控制台

选目录、开端口、放行防火墙、开机自启、WebDAV 挂盘，都在这一个窗口里完成。

![桌面控制台](img/gui_preview.png)

### 网页端

启动服务后，浏览器打开控制台里的局域网地址（默认 `http://本机IP:8080`），账号密码默认 `admin` / `admin`。

| 登录 | 文件管理 | 用户与权限 |
| :---: | :---: | :---: |
| ![登录页](img/web_login.jpg) | ![文件列表](img/web_files.jpg) | ![用户设置](img/web_users.jpg) |

---

## 能做什么

- 把本机某个文件夹、整块硬盘，或不同硬盘上的多个文件夹一起共享到局域网
- 网页里上传、下载、预览、改名、分享
- WebDAV 挂到 Windows `Z:` 盘，或给 Infuse / ES 文件浏览器当网盘
- 手机扫码直连
- 服务崩了会自动拉起，关闭窗口可缩到托盘

---

## 一分钟上手

1. 从 [Releases](https://github.com/zailushang2010/filebrowser-desktop/releases/latest) 下载，解压到同一目录：
   - `FileBrowser_GUI.exe`（双击这个）
   - `filebrowser.exe`（内核，不要单独挪走）
2. 选择要共享的文件夹，勾选「允许局域网设备访问」
3. 点 **启动服务**，再点 **打开网盘网页**
4. 用 `admin` / `admin` 登录（建议随后改密码）

同一目录拷到别的电脑也能用，不用安装。

---

## WebDAV 怎么用

挂载地址是：

```text
http://<局域网IP>:8080/dav/
```

账号密码和网页登录相同。

| 客户端 | 做法 |
| --- | --- |
| Windows | 控制台点「WebDAV 挂载助手」，或「此电脑 → 映射网络驱动器」填上面的地址 |
| 手机 Infuse / ES | 新增 WebDAV，路径填 `/dav/` |
| 浏览器 | **不要**打开 `/dav/` 来浏览文件，请打开不带 `/dav/` 的网盘网页 |

Windows 用 HTTP 挂盘时，请用管理员运行一次控制台（会放行 Basic 认证并启动 WebClient）。

---

## 自己编译

Windows 7 能跑的内核必须用 **Go 1.20.14** 按 package 模式编译，不要写 `go build main.go`（图标会丢），也不要事后往 exe 里注图标。

```powershell
powershell -ExecutionPolicy Bypass -File .\build-win7.ps1
```

```powershell
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe `
  /target:winexe /win32icon:app.ico `
  /out:FileBrowser_GUI.exe gui_launcher\MainForm.cs
```

更细的说明见 [PROJECT_GUIDE.md](PROJECT_GUIDE.md)。

---

## 说明

本项目在开源 [File Browser](https://github.com/filebrowser/filebrowser) 之上做了 Windows 桌面封装，内核按 Win7 兼容方式打包，并补了可用的 `/dav/` WebDAV。

请只在局域网或可信网络使用，不要直接暴露到公网。命令执行功能默认关闭，请保持关闭。
