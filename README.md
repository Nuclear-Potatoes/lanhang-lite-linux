# 蓝航 Lite · Linux 桌面端

南昌航空大学「蓝航」的第三方 Linux 客户端：**Avalonia 11（C# / .NET 8）** 实现，MVVM + 依赖注入，
协议与课表规则直接复用 [lanhang-lite-desktop](https://github.com/Michele-Reber/lanhang-lite-desktop) 的 `Lanhang.Core`。

课表 / 成绩 / 校园网认证 / 工作圈 / 办事大厅 / 赣青二课，界面与 Windows 端同构。

> 非官方客户端，与南昌航空大学无隶属关系。只使用学校公开的 App 接口协议。

## 单指令安装

```bash
curl -fsSL https://raw.githubusercontent.com/Nuclear-Potatoes/lanhang-lite-linux/main/install.sh | bash
```

这条命令做的事：

1. 下载本仓库源码包（不需要预装 git）；
2. 找本机 .NET 8 SDK，找不到就装进 `~/.dotnet`（**不需要 sudo**，不碰系统目录）；
3. 自包含发布 —— 产物自带 .NET 运行时，装完以后运行不再依赖 SDK；
4. 安装到 `~/.local/opt/lanhang-lite`，并写入启动器 `~/.local/bin/lanhang-lite` 与桌面菜单项「蓝航 Lite」。

装完直接运行：

```bash
lanhang-lite
```

也可以从应用菜单里点「蓝航 Lite」。若 `~/.local/bin` 不在 `PATH`，脚本会提示需要追加的那一行。

卸载：

```bash
curl -fsSL https://raw.githubusercontent.com/Nuclear-Potatoes/lanhang-lite-linux/main/install.sh | bash -s -- --uninstall
```

登录态与课表缓存保留在 `~/.local/share/LanhangLite/`，需要彻底清干净时手动删除。

## 系统要求

- x86_64 Linux（在 Ubuntu 22.04 + KDE 上实测）
- GTK 3（Avalonia 的 X11 后端依赖）
- `libwebkit2gtk-4.0`：只有「办事大厅」「赣青二课」这两个内嵌网页需要，缺了其余功能照常

```bash
# Ubuntu / Debian
sudo apt install libwebkit2gtk-4.0-37
```

> Ubuntu 24.04 起 `libwebkit2gtk-4.0` 已从仓库移除（只剩 4.1），这两个网页页面在该版本上暂时不可用，
> 其余功能不受影响。

## 手动构建

需要 .NET 8 SDK。仓库自带 `NuGet.config`，默认走华为云镜像，换成官方源也能构建。

```bash
git clone https://github.com/Nuclear-Potatoes/lanhang-lite-linux.git
cd lanhang-lite-linux

dotnet build                                  # 编译
dotnet run --project src/Lanhang.Linux        # 直接跑
bash publish.sh                               # 发布自包含版本到 dist/<时间戳>/
dotnet test src/Lanhang.Tests                 # 85 项单元测试
```

## 功能

| 页面 | 说明 |
| --- | --- |
| 课表 | 周网格、连堂合并、单双周、翻周、自建课程、导出 |
| 成绩 | 学期切换、学分/加权平均统计 |
| 校园网 | 原生协议认证（不走浏览器门户），支持记住密码 |
| 工作圈 | 时间线、详情、搜索、过滤、互动消息（只读为主） |
| 办事大厅 | 内嵌 WebKitGTK。登录态经本地反向代理补齐请求头与 Cookie，绕开直接访问的 403 |
| 赣青二课 | 内嵌 WebKitGTK，带前进 / 后退 |
| 设置 | 主题、课前提醒、关闭进托盘、桌面悬浮课表、开机自启 |

桌面悬浮课表：置顶小窗，双击展开全天课程；当天课程全部结束后自动切到第二天。

## 目录结构

```
install.sh                   # 单指令安装 / 卸载脚本
publish.sh                   # 发布自包含版本
src/
  Lanhang.Core/              # 协议 + 规则，零 UI 依赖（复用上游 Windows 端）
  Lanhang.Linux/             # Avalonia 应用
    Views/                   # XAML + 极薄 code-behind
    ViewModels/              # 界面状态与交互
    Services/                # 网页窗口、代理、提醒、托盘、开机自启
    Helpers/                 # 课表网格绘制
  Lanhang.Tests/             # 单元测试
```

## 与上游的关系

`Lanhang.Core` 与课表/成绩的业务规则来自 Windows 端
[lanhang-lite-desktop](https://github.com/Michele-Reber/lanhang-lite-desktop)（MIT，Copyright (c) 2026 Junxuan Wang），
本仓库把 UI 层重写为 Avalonia，并补上了 Linux 特有的部分：WebKitGTK 内嵌网页、办事大厅的反向代理请求头注入、
无边框悬浮窗与托盘。

## 许可

MIT，见 [LICENSE](LICENSE)。上游版权声明一并保留。
