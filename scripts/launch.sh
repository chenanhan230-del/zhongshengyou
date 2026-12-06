#!/system/bin/sh
# launch.sh — 众生游 真机一键启动（完全脱离电脑）
# 用法: su -c "sh /data/adb/zhongsheng/launch.sh [patch.dll]"

PKG=com.tencent.thelives
ZD=/data/adb/zhongsheng
SHARED=/data/local/tmp/zs_patch.dll
MODSHARED=/data/local/tmp/zs_mod_cs.dll
LOG=$ZD/last.log
INJ=$ZD/frida-inject

log() { echo "[$(date '+%H:%M:%S')] $*" | tee -a "$LOG"; }

: > "$LOG"

if [ -f "$ZD/patch.dll" ]; then
  cp -f "$ZD/patch.dll" "$SHARED" 2>/dev/null
  chmod 644 "$SHARED" 2>/dev/null
fi
if [ -f "$ZD/ZhongShengMod.dll" ]; then
  cp -f "$ZD/ZhongShengMod.dll" "$MODSHARED" 2>/dev/null
  chmod 644 "$MODSHARED" 2>/dev/null
fi
PATCH=${1:-$SHARED}

log "== on-device launch =="
log "patch = $PATCH"
log "mod   = $MODSHARED"

[ -f "$PATCH" ] || { log "[!] 补丁不存在: $PATCH"; exit 1; }
[ -x "$INJ" ] || chmod 755 "$INJ" 2>/dev/null
[ -x "$INJ" ] || { log "[!] 注入器不可执行: $INJ"; exit 1; }

rm -f /data/local/tmp/zs_patch.log

log "[1/3] 清场"
killall -9 "$PKG" 2>/dev/null
am force-stop "$PKG"
sleep 1

log "[2/3] frida-inject spawn 注入（脱离会话常驻）"
if command -v setsid >/dev/null 2>&1; then
  setsid "$INJ" -f "$PKG" -s "$ZD/patch.js" >>"$LOG" 2>&1 &
else
  nohup "$INJ" -f "$PKG" -s "$ZD/patch.js" >>"$LOG" 2>&1 &
fi
sleep 25

log "[3/3] 校验"
if grep -q "已覆盖 mono 内部镜像" "$LOG"; then
  log "RESULT=OK"
else
  log "RESULT=CHECK_LOG"
fi
exit 0
