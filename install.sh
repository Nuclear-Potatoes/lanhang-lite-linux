#!/usr/bin/env bash
# =============================================================================
# 蓝航 Lite · Linux 桌面端 · 单指令安装
#
#   curl -fsSL https://raw.githubusercontent.com/Nuclear-Potatoes/lanhang-lite-linux/main/install.sh | bash
#
# 它做的事：
#   1. 下载仓库源码包（不需要装 git）；
#   2. 找本机 .NET 8 SDK，没有就装进 ~/.dotnet（不碰系统目录、不需要 sudo）；
#   3. 自包含发布（自带 .NET 运行时，装完不再依赖 SDK）；
#   4. 装到 ~/.local/opt/lanhang-lite，并写入启动器与桌面菜单项。
#
# 卸载：
#   curl -fsSL https://raw.githubusercontent.com/Nuclear-Potatoes/lanhang-lite-linux/main/install.sh | bash -s -- --uninstall
#
# 可用环境变量覆盖：
#   INSTALL_DIR  安装目录，默认 ~/.local/opt/lanhang-lite
#   BIN_DIR      启动器目录，默认 ~/.local/bin
#   DOTNET_DIR   自动安装 SDK 的位置，默认 ~/.dotnet
#   BRANCH       安装哪个分支，默认 main
# =============================================================================
set -euo pipefail

REPO="Nuclear-Potatoes/lanhang-lite-linux"
BRANCH="${BRANCH:-main}"
INSTALL_DIR="${INSTALL_DIR:-$HOME/.local/opt/lanhang-lite}"
BIN_DIR="${BIN_DIR:-$HOME/.local/bin}"
DESKTOP_DIR="${DESKTOP_DIR:-$HOME/.local/share/applications}"
DOTNET_DIR="${DOTNET_DIR:-$HOME/.dotnet}"
DOTNET_INSTALL_SCRIPT="${DOTNET_INSTALL_SCRIPT:-https://dot.net/v1/dotnet-install.sh}"

say() { printf '\033[1m==> %s\033[0m\n' "$*"; }
warn() { printf '\033[33m警告：%s\033[0m\n' "$*" >&2; }
die() { printf '\033[31m错误：%s\033[0m\n' "$*" >&2; exit 1; }

# ---------------------------------------------------------------- 卸载
uninstall() {
    say "卸载蓝航 Lite"
    rm -rf "$INSTALL_DIR"
    rm -f "$BIN_DIR/lanhang-lite" "$DESKTOP_DIR/lanhang-lite.desktop"
    command -v update-desktop-database >/dev/null 2>&1 &&
        update-desktop-database "$DESKTOP_DIR" >/dev/null 2>&1 || true
    say "已删除。应用数据（登录态、课表缓存）保留在 ~/.local/share/LanhangLite，需要的话手动删。"
    exit 0
}

[ "${1:-}" = "--uninstall" ] && uninstall

# ---------------------------------------------------------------- 基础依赖
command -v curl >/dev/null 2>&1 || die "缺少 curl，请先安装（Ubuntu/Debian: sudo apt install curl）"
command -v tar >/dev/null 2>&1 || die "缺少 tar，请先安装（Ubuntu/Debian: sudo apt install tar）"

TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT

# ---------------------------------------------------------------- 取源码
say "下载源码（$REPO@$BRANCH）"
SRC_TGZ="$TMP/src.tar.gz"
curl -fsSL "https://github.com/$REPO/archive/refs/heads/$BRANCH.tar.gz" -o "$SRC_TGZ" ||
    die "下载源码失败，检查网络或仓库地址是否正确"
tar -xzf "$SRC_TGZ" -C "$TMP"
SRC="$(find "$TMP" -maxdepth 1 -type d -name 'lanhang-lite-linux-*' | head -1)"
[ -n "$SRC" ] || die "源码包解压后没有找到项目目录"
cd "$SRC"

# ---------------------------------------------------------------- .NET SDK
find_dotnet() {
    if command -v dotnet >/dev/null 2>&1; then
        command -v dotnet
        return 0
    fi
    if [ -x "$DOTNET_DIR/dotnet" ]; then
        printf '%s\n' "$DOTNET_DIR/dotnet"
        return 0
    fi
    return 1
}

if ! DOTNET="$(find_dotnet)"; then
    say "本机没有 .NET SDK，安装到 $DOTNET_DIR（约 200MB，只影响当前用户）"
    curl -fsSL "$DOTNET_INSTALL_SCRIPT" -o "$TMP/dotnet-install.sh" ||
        die "下载 dotnet-install.sh 失败"
    bash "$TMP/dotnet-install.sh" --channel 8.0 --install-dir "$DOTNET_DIR" \
        --no-path >/dev/null
    DOTNET="$DOTNET_DIR/dotnet"
fi

say "使用 .NET SDK：$("$DOTNET" --version)"

# ---------------------------------------------------------------- 构建
say "构建（首次要还原 NuGet 包，几分钟）"
OUT="$TMP/out"
"$DOTNET" publish src/Lanhang.Linux/Lanhang.Linux.csproj \
    -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=false \
    -p:DebugType=none -o "$OUT" --nologo ||
    die "构建失败。若卡在 NuGet 还原，可把 NuGet.config 里的镜像换回 https://api.nuget.org/v3/index.json 后重试"

[ -x "$OUT/Lanhang.Linux" ] || die "构建产物里没有可执行文件 Lanhang.Linux"

# ---------------------------------------------------------------- 安装
say "安装到 $INSTALL_DIR"
rm -rf "$INSTALL_DIR"
mkdir -p "$INSTALL_DIR" "$BIN_DIR" "$DESKTOP_DIR"
cp -a "$OUT/." "$INSTALL_DIR/"
# 桌面项要一张真实存在的 PNG（Avalonia 资源不一定落到发布目录）
cp -f "$SRC/src/Lanhang.Linux/Assets/app-256.png" "$INSTALL_DIR/app-256.png"

cat > "$BIN_DIR/lanhang-lite" <<EOF
#!/usr/bin/env bash
exec "$INSTALL_DIR/Lanhang.Linux" "\$@"
EOF
chmod +x "$BIN_DIR/lanhang-lite"

cat > "$DESKTOP_DIR/lanhang-lite.desktop" <<EOF
[Desktop Entry]
Type=Application
Version=1.0
Name=蓝航 Lite
Comment=南昌航空大学「蓝航」第三方桌面客户端（Linux 版）
Exec=$INSTALL_DIR/Lanhang.Linux
Icon=$INSTALL_DIR/app-256.png
Terminal=false
Categories=Education;Network;
StartupWMClass=Lanhang.Linux
EOF
command -v update-desktop-database >/dev/null 2>&1 &&
    update-desktop-database "$DESKTOP_DIR" >/dev/null 2>&1 || true

# 内嵌网页（办事大厅 / 赣青二课）要系统 WebKitGTK，缺了只影响这两个页面
if ! ldconfig -p 2>/dev/null | grep -q 'libwebkit2gtk-4.0'; then
    warn "没找到 libwebkit2gtk-4.0，办事大厅与赣青二课页面会打不开。"
    warn "Ubuntu/Debian: sudo apt install libwebkit2gtk-4.0-37（24.04 起该包已被移除，需自行处理）"
fi

say "完成：$INSTALL_DIR"
printf '\n  启动：lanhang-lite\n  或从应用菜单点「蓝航 Lite」\n'
case ":$PATH:" in
    *":$BIN_DIR:"*) ;;
    *)
        printf '\n  %s 不在 PATH 里，把下面这行加进 ~/.bashrc：\n\n    export PATH="%s:$PATH"\n' \
            "$BIN_DIR" "$BIN_DIR"
        ;;
esac
