#!/usr/bin/env bash
# 发布成可整目录分发的自包含版本（自带 .NET 运行时，目标机不用另装 SDK）。
#
# 每次输出到 dist/<时间戳>/，不删旧目录 —— 出错时可以回滚到上一个版本。
set -euo pipefail

ROOT="$(cd "$(dirname "$0")" && pwd)"
DOTNET="${DOTNET:-dotnet}"
STAMP="$(date +%Y%m%d-%H%M%S)"
OUT="$ROOT/dist/$STAMP"

echo "== 发布 =="
echo "dotnet : $("$DOTNET" --version)"
echo "输出   : $OUT"
echo

"$DOTNET" publish "$ROOT/src/Lanhang.Linux/Lanhang.Linux.csproj" \
  -c Release \
  -r linux-x64 \
  --self-contained true \
  -p:PublishSingleFile=false \
  -o "$OUT"

# 图标资源是 AvaloniaResource，发布目录里只需要 exe 旁边的 Assets（RemoteImage 读本地图标路径）
if [ ! -d "$OUT/Assets" ] && [ -d "$ROOT/src/Lanhang.Linux/Assets" ]; then
  cp -r "$ROOT/src/Lanhang.Linux/Assets" "$OUT/Assets"
fi

if [ ! -x "$OUT/Lanhang.Linux" ]; then
  echo "发布失败：没有生成可执行文件 Lanhang.Linux" >&2
  exit 1
fi

cat > "$OUT/启动.sh" <<'EOF'
#!/usr/bin/env bash
cd "$(dirname "$0")"
exec ./Lanhang.Linux "$@"
EOF
chmod +x "$OUT/启动.sh"

echo
echo "完成：$OUT"
echo "运行：$OUT/Lanhang.Linux"
