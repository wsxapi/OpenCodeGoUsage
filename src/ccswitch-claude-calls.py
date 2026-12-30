r"""Summarise Claude / Codex calls recorded by CC Switch.

Source marker
  source folder  : 脱敏复刻发布版（不包含本机路径）
  application    : opencode-go-usage
  dev source tag : Codex develop
  secondary      : none

Usage: python ccswitch-claude-calls.py <cc-switch.db> <yyyy-mm-dd> [calls|hourly|daily|window|conn [n]|quota [rStart wStart mStart]]
  calls  (default) TSV: app_type, request_model, model, count, ok, failed, first, last,
                        in_tokens, out_tokens, cache_read_tokens, cache_creation_tokens
  hourly           TSV: hour, app_type, model, count, in_tokens, out_tokens,
                        cache_read_tokens, cache_creation_tokens
  daily            TSV: day,  app_type, model, count, in_tokens, out_tokens,
                        cache_read_tokens, cache_creation_tokens
  quota            TSV, leading QUOTA tag, one line per quota window:
                     window, tokens, in, out, cache_read, cache_create, cost_usd,
                     top models as model~tokens~cost separated by ";"
                   cost is estimated from the published OpenCode Go price list.
  window           TSV, leading type tag, three record kinds:
                     SUM  total_requests, max_occupancy, over_95pct_count, reject_count, window,
                          fail_count_at_32k, fail_count_at_64k, fail_count_at_128k
                     REQ  stamp, app_type, request_model, model, occupancy, remain, out_tokens,
                          in_tokens, cache_read_tokens, cache_creation_tokens, status,
                          session_label
                     REJ  stamp, app_type, model, limit, total, in_messages, completion, over, raw,
                          session_label
                   occupancy = 非缓存输入 + cache_read_tokens + cache_creation_tokens
                     (Codex 行已归一：其 input_tokens 含缓存，非缓存输入 = in - cache_read)
                    REQ rows keep the top TOP_REQUESTS per app_type (not per whole range), so
                    the desktop app can filter by app without one app pushing another out.
  conn             TSV, leading CONN tag, one line per request, newest first:
                     stamp, app_type, request_model, model, status_code, latency_ms,
                     first_token_ms, is_streaming, error_head

Token note
  claude / claude-desktop rows store the non-cached input in input_tokens, so the real
  prompt is input_tokens + cache_read_tokens. Codex rows store the whole prompt in
  input_tokens, with cache_read_tokens as a subset of it; both are normalised here
  (see prompt_parts) before any token total, window occupancy or cost estimate is built.

Cache note
  in_tokens counts only the non-cached part of the prompt. The real prompt size is
  in_tokens + cache_read_tokens, so the cache hit rate is
  cache_read_tokens / (in_tokens + cache_read_tokens).

Created-at values are epoch seconds and are grouped by local time.
"""
import base64
import bisect
import datetime
import gzip
import urllib.request
import glob
import json
import os
import re
import calendar
import sqlite3
import sys

APPS = ("claude", "claude-desktop", "codex")


# ─────────────────────────────────────────────────────────────
# 客户端路径发现（适配不同电脑 / 默认位置 + 其它盘自定义文件夹）
#   顺序：程序传入的 OCG_* 环境变量 → 客户端自身环境变量 → 默认位置 → 其它盘扫描
#   扫描只在前面都没找到时才做，且限制深度，避免拖慢每次刷新。
# ─────────────────────────────────────────────────────────────
_PATH_CACHE = {}
_SKIP_DIR_NAMES = {"windows", "program files", "program files (x86)", "programdata",
                   "appdata", "$recycle.bin", "system volume information", ".git",
                   "node_modules", "venv", "__pycache__", "temp", "tmp"}


def _fixed_drives():
    out = []
    try:
        if os.name == "nt":
            import ctypes
            import string
            mask = ctypes.windll.kernel32.GetLogicalDrives()
            for i, letter in enumerate(string.ascii_uppercase):
                if not (mask & (1 << i)):
                    continue
                root = letter + ":\\"
                if ctypes.windll.kernel32.GetDriveTypeW(root) == 3:  # DRIVE_FIXED
                    out.append(root)
    except Exception:
        pass
    out.sort(key=lambda r: (r.upper().startswith("C:"), r))
    return out


def _scan_for(roots, max_depth, match):
    for root in roots:
        if not root or not os.path.isdir(root):
            continue
        frontier = [(root, 0)]
        while frontier:
            cur, depth = frontier.pop(0)
            try:
                entries = list(os.scandir(cur))
            except Exception:
                continue
            for entry in entries:
                try:
                    if not entry.is_dir(follow_symlinks=False):
                        continue
                except Exception:
                    continue
                if entry.name.lower() in _SKIP_DIR_NAMES:
                    continue
                try:
                    if match(entry.path):
                        return entry.path
                except Exception:
                    pass
                if depth + 1 < max_depth:
                    frontier.append((entry.path, depth + 1))
    return ""


def codex_home():
    """Codex 桌面版/CLI 的 .codex 根目录（含 sessions / config.toml）。"""
    if "codex_home" in _PATH_CACHE:
        return _PATH_CACHE["codex_home"]
    cands = []
    for env in ("OCG_CODEX_HOME", "CODEX_HOME"):
        v = (os.environ.get(env) or "").strip()
        if v:
            cands.append(os.path.expandvars(os.path.expanduser(v)))
    default = os.path.join(os.path.expanduser("~"), ".codex")
    cands.append(default)
    found = ""
    for c in cands:
        if os.path.isdir(c) and (os.path.isdir(os.path.join(c, "sessions")) or os.path.isfile(os.path.join(c, "config.toml"))):
            found = c
            break
    if not found:
        def _match(p):
            return os.path.basename(p).lower() == ".codex" and os.path.isdir(os.path.join(p, "sessions"))
        found = _scan_for(_fixed_drives(), 3, _match)
    _PATH_CACHE["codex_home"] = found or default
    return _PATH_CACHE["codex_home"]


def claude_3p_dir():
    """Claude 桌面版数据目录（含 configLibrary / claude-code-sessions / local-agent-mode-sessions / logs）。"""
    if "claude_3p" in _PATH_CACHE:
        return _PATH_CACHE["claude_3p"]
    cands = []
    v = (os.environ.get("OCG_CLAUDE_3P") or "").strip()
    if v:
        cands.append(os.path.expandvars(os.path.expanduser(v)))
    local = os.environ.get("LOCALAPPDATA") or os.path.join(os.path.expanduser("~"), "AppData", "Local")
    default = os.path.join(local, "Claude-3p")
    cands.append(default)
    found = ""
    for c in cands:
        if os.path.isdir(c):
            found = c
            break
    if not found:
        def _match(p):
            return os.path.basename(p).lower() == "claude-3p"
        found = _scan_for(_fixed_drives(), 3, _match)
    _PATH_CACHE["claude_3p"] = found or default
    return _PATH_CACHE["claude_3p"]


def opencode_db_path():
    """OpenCode 桌面版本机数据库 opencode.db 的完整路径。"""
    if "opencode_db" in _PATH_CACHE:
        return _PATH_CACHE["opencode_db"]
    cands = []
    v = (os.environ.get("OCG_OPENCODE_DB") or "").strip()
    if v:
        cands.append(os.path.expandvars(os.path.expanduser(v)))
    v = (os.environ.get("OPENCODE_DATA_DIR") or "").strip()
    if v:
        cands.append(os.path.join(os.path.expandvars(os.path.expanduser(v)), "opencode.db"))
    v = (os.environ.get("XDG_DATA_HOME") or "").strip()
    if v:
        cands.append(os.path.join(os.path.expandvars(os.path.expanduser(v)), "opencode", "opencode.db"))
    for _env_key in ("LOCALAPPDATA", "APPDATA"):
        v = (os.environ.get(_env_key) or "").strip()
        if v:
            cands.append(os.path.join(os.path.expandvars(os.path.expanduser(v)), "opencode", "opencode.db"))
    default = os.path.join(os.path.expanduser("~"), ".local", "share", "opencode", "opencode.db")
    cands.append(default)
    found = ""
    for c in cands:
        if os.path.isfile(c):
            found = c
            break
    if not found:
        def _match(p):
            # 只认文件（opencode.db），用 scandir 的 entry 判断在下面单独做
            return False
        for root in _fixed_drives():
            if not os.path.isdir(root):
                continue
            frontier = [(root, 0)]
            hit = ""
            while frontier and not hit:
                cur, depth = frontier.pop(0)
                try:
                    entries = list(os.scandir(cur))
                except Exception:
                    continue
                for entry in entries:
                    try:
                        if entry.is_file(follow_symlinks=False) and entry.name.lower() == "opencode.db":
                            hit = entry.path
                            break
                        if entry.is_dir(follow_symlinks=False) and entry.name.lower() not in _SKIP_DIR_NAMES and depth + 1 < 4:
                            frontier.append((entry.path, depth + 1))
                    except Exception:
                        continue
            if hit:
                found = hit
                break
    _PATH_CACHE["opencode_db"] = found or default
    return _PATH_CACHE["opencode_db"]


def prompt_parts(app_type, inp, cread):
    """把上游两种上报口径归一成 (非缓存输入, 缓存读取)。

    claude / claude-desktop：input_tokens 只统计未命中缓存的部分，缓存读取是额外一项。
    codex：input_tokens 是总输入，cache_read 是它的子集（CC Switch 从 Codex 会话
    token_count 事件取值），直接相加会把缓存部分算两遍。
    """
    inp = int(inp or 0)
    cread = int(cread or 0)
    if app_type == "codex":
        return max(0, inp - cread), cread
    return inp, cread
WINDOW = 1048576
TOP_REQUESTS = 300
RESERVE_CASES = (32768, 64000, 131072)


def _codex_log_rows_range(start_epoch):
    """读取本机 Codex 会话日志中 start_epoch 之后的逐轮 token（用于原生 calls/hourly/daily/window）。"""
    import glob
    from collections import defaultdict
    root = os.path.join(codex_home(), "sessions")
    files = glob.glob(os.path.join(root, "**", "rollout-*.jsonl"), recursive=True)
    start_dt = datetime.datetime.fromtimestamp(start_epoch)
    cutoff_date = (start_dt - datetime.timedelta(days=1)).strftime("%Y-%m-%d")
    out = []
    for path in files:
        try:
            if os.path.getmtime(path) < start_epoch - 2 * 86400:
                continue
            base = os.path.basename(path)
            mdate = re.search(r"rollout-(\d{4}-\d{2}-\d{2})T", base)
            old_file = bool(mdate and mdate.group(1) < cutoff_date)
            head_model = _head_model(path)
            file_sid = ""
            mm = re.findall(r"[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}", base)
            if mm:
                file_sid = mm[0]
            turs = []
            tcs = []
            with open(path, "r", encoding="utf-8", errors="replace") as fh:
                if old_file:
                    size = os.path.getsize(path)
                    if size > 8 * 1024 * 1024:
                        fh.seek(size - 8 * 1024 * 1024)
                        fh.readline()
                for line in fh:
                    if '"input_tokens"' not in line:
                        continue
                    is_tur = '"token_usage_record"' in line
                    is_tc = '"token_count"' in line
                    if not (is_tur or is_tc):
                        continue
                    try:
                        obj = json.loads(line)
                    except Exception:
                        continue
                    pay = obj.get("payload") or {}
                    if not isinstance(pay, dict):
                        continue
                    ts = obj.get("timestamp") or ""
                    dt = None
                    for fmt in ("%Y-%m-%dT%H:%M:%S.%fZ", "%Y-%m-%dT%H:%M:%SZ"):
                        try:
                            dt = datetime.datetime.strptime(ts, fmt)
                            break
                        except Exception:
                            dt = None
                    if dt is None:
                        continue
                    epoch = calendar.timegm(dt.timetuple())
                    if epoch < start_epoch:
                        continue
                    if is_tur:
                        usage = pay.get("usage") or {}
                        model = str(pay.get("model") or head_model or "")
                        sid = str(pay.get("session_id") or pay.get("thread_id") or file_sid or "")
                        kind = "tur"
                    elif pay.get("type") == "token_count":
                        usage = (pay.get("info") or {}).get("last_token_usage") or {}
                        model = head_model
                        sid = file_sid
                        kind = "tc"
                    else:
                        continue
                    if not isinstance(usage, dict) or not usage:
                        continue
                    inp = int(usage.get("input_tokens") or 0)
                    cac = int(usage.get("cached_input_tokens") or 0)
                    outp = int(usage.get("output_tokens") or 0)
                    if inp + outp <= 0:
                        continue
                    if kind == "tur":
                        turs.append((epoch, inp, cac, outp, model, sid))
                    else:
                        tcs.append((epoch, inp, cac, outp, model, sid))
            lookup = defaultdict(list)
            for ep, inp, cac, outp, model, sid in turs:
                lookup[(inp, cac, outp)].append(ep)
            merged = list(turs)
            for e in tcs:
                if any(abs(e[0] - x) <= 90 for x in lookup.get((e[1], e[2], e[3]), [])):
                    continue
                merged.append(e)
            out.extend(merged)
        except Exception:
            continue
    out.sort(key=lambda r: -r[0])
    return out


def load_rows(db_path, start):
    fixed = []
    # 1) CC Switch 代理表（有则读；没有 CC Switch 也不影响后面读取本机 Codex / OpenCode 记录）
    try:
        if db_path and os.path.exists(db_path):
            con = sqlite3.connect("file:" + db_path.replace("\\", "/") + "?mode=ro", uri=True, timeout=5)
            cur = con.cursor()
            placeholders = ",".join("?" for _ in APPS)
            sql = (
                "select app_type, request_model, model, status_code, created_at, input_tokens, output_tokens, "
                "cache_read_tokens, cache_creation_tokens, session_id "
                "from proxy_request_logs where app_type in (" + placeholders + ") "
                "and created_at >= ? order by created_at"
            )
            rows = cur.execute(sql, (*APPS, start)).fetchall()
            con.close()
            # 统一口径：in 一律改成「非缓存输入」。Codex 行的 input_tokens 是总输入（含缓存），
            # 需要减掉 cache_read，否则命中率、token 合计、金额都会把缓存算两遍。
            for app_type, request_model, model, status_code, created_at, inp, outp, cread, ccreate, session_id in rows:
                fresh, cached = prompt_parts(app_type, inp, cread)
                fixed.append((app_type, request_model, model, status_code, created_at, fresh, outp, cached, ccreate, session_id))
    except Exception:
        pass

    # 2) 合并 Codex 本机会话日志（Codex 直连时不走 CC Switch 代理表，代理表会停在旧日期）
    try:
        for ep, inp, cac, outp, model, sid in _codex_log_rows_range(start):
            fresh = max(0, inp - cac)
            model = model or "--"
            dup = False
            for pr in fixed:
                if pr[0] == "codex" and abs(pr[4] - ep) <= 5:
                    total_pr = int(pr[5] or 0) + int(pr[7] or 0)
                    if abs(total_pr - inp) <= max(500, inp // 50):
                        dup = True
                        break
            if dup:
                continue
            fixed.append(("codex", model, model, 200, ep, fresh, outp, cac, 0, sid or ""))
    except Exception:
        pass

    # 3) 合并 OpenCode 桌面版本机库 session_message（每轮 assistant 记录）
    try:
        for od in _opencode_desktop_rows(10000, start):
            ep = int(od.get("epoch") or 0)
            if ep < start:
                continue
            inp = int(od.get("in") or 0)
            outp = int(od.get("out") or 0)
            cr = int(od.get("cr") or 0)
            if inp + outp <= 0:
                continue
            try:
                st = int(str(od.get("status") or "200"))
            except Exception:
                st = 200
            model = od.get("model") or od.get("rmodel") or "--"
            fixed.append((od.get("app") or "opencode-desktop", od.get("rmodel") or model, model, st, ep, inp, outp, cr, 0, od.get("sid") or ""))
    except Exception:
        pass
    return fixed


def stamp(value):
    return datetime.datetime.fromtimestamp(value).strftime("%Y.%m.%d %H:%M:%S")


def emit_calls(rows):
    agg = {}
    for app_type, request_model, model, status_code, created_at, inp, outp, cread, ccreate, _sid in rows:
        key = (app_type or "", request_model or "", model or "")
        item = agg.setdefault(key, {
            "count": 0, "ok": 0, "fail": 0,
            "first": created_at, "last": created_at, "in": 0, "out": 0,
            "cread": 0, "ccreate": 0,
        })
        item["count"] += 1
        if isinstance(status_code, int) and 200 <= status_code < 300:
            item["ok"] += 1
        else:
            item["fail"] += 1
        item["first"] = min(item["first"], created_at)
        item["last"] = max(item["last"], created_at)
        item["in"] += int(inp or 0)
        item["out"] += int(outp or 0)
        item["cread"] += int(cread or 0)
        item["ccreate"] += int(ccreate or 0)

    for (app_type, request_model, model), item in sorted(
        agg.items(), key=lambda kv: (-kv[1]["count"], kv[0])
    ):
        print("\t".join([
            app_type,
            request_model,
            model,
            str(item["count"]),
            str(item["ok"]),
            str(item["fail"]),
            stamp(item["first"]),
            stamp(item["last"]),
            str(item["in"]),
            str(item["out"]),
            str(item["cread"]),
            str(item["ccreate"]),
        ]))


def rate_band_of(rate):
    """缓存命中率档位：4 最佳>=99.9 / 3 优秀>=99 / 2 良好>=95 / 1 90~95 / 0 掉缓存<90"""
    if rate >= 99.9:
        return 4
    if rate >= 99.0:
        return 3
    if rate >= 95.0:
        return 2
    if rate >= 90.0:
        return 1
    return 0


def group(rows, bucket):
    agg = {}
    for app_type, _request_model, model, _status_code, created_at, inp, outp, cread, ccreate, _sid in rows:
        key = (bucket(created_at), app_type or "", model or "")
        item = agg.setdefault(key, {"count": 0, "in": 0, "out": 0, "cread": 0, "ccreate": 0,
                                    "bands": [0, 0, 0, 0, 0]})
        item["count"] += 1
        n_in = int(inp or 0)
        n_out = int(outp or 0)
        n_cr = int(cread or 0)
        item["in"] += n_in
        item["out"] += n_out
        item["cread"] += n_cr
        item["ccreate"] += int(ccreate or 0)
        total = n_in + n_out + n_cr
        rate = (n_cr * 100.0 / total) if total > 0 else 0.0
        item["bands"][rate_band_of(rate)] += total
    return agg


def emit_grouped(agg, first_key):
    for key in sorted(agg, key=lambda k: (k[0], -agg[k]["count"], k[1])):
        item = agg[key]
        print("\t".join([
            first_key(key),
            key[1],
            key[2],
            str(item["count"]),
            str(item["in"]),
            str(item["out"]),
            str(item["cread"]),
            str(item["ccreate"]),
            str(item["bands"][0]),
            str(item["bands"][1]),
            str(item["bands"][2]),
            str(item["bands"][3]),
            str(item["bands"][4]),
        ]))


def emit_hourly(rows):
    # 小时桶带本机日期（YYYY-MM-DD HH），避免多天混在一个 0~23 小时里且无法看出是哪一天
    emit_grouped(group(rows, lambda ts: datetime.datetime.fromtimestamp(ts).strftime("%Y-%m-%d %H")),
                 lambda key: key[0])


def emit_daily(rows):
    emit_grouped(group(rows, lambda ts: datetime.datetime.fromtimestamp(ts).strftime("%Y-%m-%d")),
                 lambda key: key[0])


def clean(text, limit=400):
    if not text:
        return ""
    text = re.sub(r"\s+", " ", str(text)).strip()
    mark = text.find('{"')
    if mark > 0:
        text = text[mark:]
    return text[:limit]


def parse_reject(message):
    limit = total = inp = comp = 0
    m = re.search(r"maximum context length (?:of|is)\s+(\d+)\s+tokens", message)
    if m:
        limit = int(m.group(1))
    m = re.search(r"requested (?:a total of\s+)?(\d+)\s+tokens", message)
    if m:
        total = int(m.group(1))
    m = re.search(r"(\d+)\s*(?:tokens?)?[^0-9]{0,30}(?:input messages|in the messages)", message)
    if m:
        inp = int(m.group(1))
    m = re.search(r"(\d+)\s*(?:tokens?)?[^0-9]{0,20}(?:for the completion|in the completion)", message)
    if m:
        comp = int(m.group(1))
    if total <= 0:
        total = inp + comp
    if limit <= 0:
        limit = WINDOW
    return limit, total, inp, comp



SESSION_GUARD_SECONDS = 21600  # 只在“下一次完成的轮次”落在这个时长内才认领


def _short_text(text, limit=48):
    text = " ".join(str(text or "").split())
    if len(text) > limit:
        text = text[:limit] + "..."
    return text


def _codex_titles():
    titles = {}
    home = codex_home()
    try:
        cands = [p for p in glob.glob(os.path.join(home, "state_*.sqlite")) if os.path.isfile(p)]
    except Exception:
        return titles
    cands.sort(key=lambda p: os.path.getmtime(p), reverse=True)
    for path in cands[:2]:
        try:
            con = sqlite3.connect("file:" + path.replace("\\", "/") + "?mode=ro", uri=True, timeout=3)
        except Exception:
            continue
        try:
            def _usable(text):
                # 跳过附件头 / 以 # 开头的非口语首句（例如 "# Files mentioned by the user:"）
                t = (text or "").strip()
                if not t:
                    return ""
                if t.startswith("#") or "Files mentioned by the user" in t:
                    return ""
                return _short_text(t)

            for tid, title, name, first, cwd in con.execute(
                    "select id, coalesce(title, ''), coalesce(name, ''), coalesce(first_user_message, ''), coalesce(cwd, '') "
                    "from threads"):
                proj = ""
                try:
                    proj = os.path.basename((cwd or "").rstrip("\\/")) if cwd else ""
                except Exception:
                    proj = ""
                # 优先 Codex 会话名称(threads.name) → 可用标题 → 可用首句 → 项目目录名
                label = _usable(name) or _usable(title) or _usable(first) or _short_text(proj)
                if tid and label and tid not in titles:
                    titles[tid] = label
        except Exception:
            pass
        finally:
            con.close()
        if titles:
            break
    return titles


def _claude_sessions():
    metas = {}
    base = os.path.join(claude_3p_dir(), "claude-code-sessions")
    for path in glob.glob(os.path.join(base, "*", "*", "*")):
        name = os.path.basename(path)
        if name.startswith("deleted_"):
            sid = "local_" + name[len("deleted_"):]
            if sid not in metas:
                metas[sid] = {"title": "", "cwd": "", "last": 0.0, "deleted": True}
            continue
        if not name.startswith("local_"):
            continue
        try:
            with open(path, encoding="utf-8") as handle:
                data = json.load(handle)
        except Exception:
            continue
        if not isinstance(data, dict) or not data.get("sessionId"):
            continue
        metas[data["sessionId"]] = {
            "title": _short_text(data.get("title"), 48),
            "cwd": data.get("cwd") or "",
            "last": (data.get("lastActivityAt") or 0) / 1000.0,
            "deleted": False,
        }
    return metas


def _claude_turns():
    """Claude 桌面版每轮结束会往 usage-ledger 写一条带 sessionId 的记录。"""
    turns = []
    base = os.path.join(claude_3p_dir(), "local-agent-mode-sessions")
    for path in glob.glob(os.path.join(base, "*", "*", "usage-ledger", "*.ndjson")):
        try:
            handle = open(path, encoding="utf-8")
        except Exception:
            continue
        with handle:
            for line in handle:
                line = line.strip()
                if not line:
                    continue
                try:
                    data = json.loads(line)
                except Exception:
                    continue
                ts = data.get("ts")
                sid = data.get("sessionId")
                if ts and sid:
                    turns.append((float(ts) / 1000.0, sid))
    turns.sort()
    return turns


def _claude_focus():
    """Claude 桌面版主进程日志里的「会话激活」时间线。

    每次发消息都会记下 LocalSessions.sendMessage: sessionId=local_...，
    假日志还在就是逐轮归属最可靠的来源（usage-ledger 停写后尤其重要）。
    """
    events = []
    base = os.path.join(claude_3p_dir(), "logs")
    if not os.path.isdir(base):
        return events
    for name in sorted(os.listdir(base)):
        if not name.startswith("main") or not name.endswith(".log"):
            continue
        try:
            handle = open(os.path.join(base, name), "r", encoding="utf-8", errors="replace")
        except Exception:
            continue
        try:
            for line in handle:
                if "LocalSessions." not in line:
                    continue
                pos = line.find("sessionId=local_")
                if pos < 0:
                    continue
                try:
                    ts = datetime.datetime.strptime(line[:19], "%Y-%m-%d %H:%M:%S").timestamp()
                except ValueError:
                    continue
                tail = line[pos + len("sessionId="):].split()[0].strip()
                hit = re.match(r"(local_[0-9a-fA-F\-]{8,})", tail)
                if hit:
                    events.append((ts, hit.group(1)))
        finally:
            handle.close()
    events.sort()
    return events


_SESSION_CACHE = None


def session_index():
    global _SESSION_CACHE
    if _SESSION_CACHE is None:
        turns = _claude_turns()
        claude = _claude_sessions()
        focus = _claude_focus()
        activity = sorted((meta["last"], sid) for sid, meta in claude.items() if meta.get("last"))
        _SESSION_CACHE = {
            "codex": _codex_titles(),
            "claude": claude,
            "turns": turns,
            "keys": [item[0] for item in turns],
            "activity": activity,
            "activity_keys": [item[0] for item in activity],
            "focus": focus,
            "focus_keys": [item[0] for item in focus],
        }
    return _SESSION_CACHE


def session_label(app_type, session_id, created_at):
    """返回该条请求所属对话的名称；取不到就返回空串，绝不猜。"""
    index = session_index()
    if app_type == "codex":
        return index["codex"].get(session_id or "", "")
    if app_type == "claude-desktop":
        keys = index["keys"]
        turns = index["turns"]
        sid = ""
        pos = bisect.bisect_left(keys, created_at)
        if pos < len(turns) and turns[pos][0] - created_at <= SESSION_GUARD_SECONDS:
            sid = turns[pos][1]
        if not sid and index["focus_keys"]:
            # usage-ledger 没记录：用主进程日志里「最后一次激活的会话」。
            fk = index["focus_keys"]
            fpos = bisect.bisect_right(fk, created_at) - 1
            if fpos >= 0 and created_at - fk[fpos] <= SESSION_GUARD_SECONDS:
                sid = index["focus"][fpos][1]
        if not sid:
            # 该轮还没结束：用会话 lastActivityAt 兜底，只认 5 分钟内的强信号
            akt = index["activity"]
            apos = bisect.bisect_left(index["activity_keys"], created_at)
            if apos < len(akt) and akt[apos][0] - created_at <= 300:
                sid = akt[apos][1]
        if not sid:
            return ""
        meta = index["claude"].get(sid)
        if meta is None:
            return ""
        if meta["title"]:
            return meta["title"]
        if meta["deleted"]:
            return "（已删除会话）" + sid[len("local_"):][:8]
        return "（无标题会话）"
    return ""


def load_rejects(db_path, start):
    con = sqlite3.connect("file:" + db_path.replace("\\", "/") + "?mode=ro", uri=True, timeout=5)
    cur = con.cursor()
    placeholders = ",".join("?" for _ in APPS)
    sql = (
        "select created_at, app_type, request_model, model, error_message, session_id "
        "from proxy_request_logs where app_type in (" + placeholders + ") "
        "and created_at >= ? and error_message is not null and error_message <> '' "
        "and error_message like '%context length%' order by created_at desc"
    )
    return cur.execute(sql, (*APPS, start)).fetchall()


def emit_window(rows, since, db_path):
    total_requests = 0
    max_occupancy = 0
    over_soft = 0
    entries = []
    for app_type, request_model, model, status_code, created_at, inp, outp, cread, ccreate, session_id in rows:
        fresh, cached = prompt_parts(app_type, inp, cread)
        occupancy = fresh + cached + int(ccreate or 0)
        if occupancy <= 0:
            continue
        total_requests += 1
        max_occupancy = max(max_occupancy, occupancy)
        if occupancy >= WINDOW * 95 // 100:
            over_soft += 1
        entries.append((occupancy, created_at, app_type or "", request_model or "", model or "",
                        int(outp or 0), fresh, cached, int(ccreate or 0), status_code,
                        session_id))

    rejects = load_rejects(db_path, int(since.timestamp()))
    fails = {case: 0 for case in RESERVE_CASES}
    for entry in entries:
        for case in RESERVE_CASES:
            if entry[0] + case > WINDOW:
                fails[case] += 1
    print("\t".join(["SUM", str(total_requests), str(max_occupancy), str(over_soft),
                     str(len(rejects)), str(WINDOW)]
                    + [str(fails[case]) for case in RESERVE_CASES]))

    entries.sort(key=lambda item: (-item[0], -item[1]))
    emitted = {}
    for entry in entries:
        app_key = entry[2] or ""
        if emitted.get(app_key, 0) >= TOP_REQUESTS:
            continue
        emitted[app_key] = emitted.get(app_key, 0) + 1
        (occupancy, created_at, app_type, request_model, model, outp, inp, cread, ccreate,
         status_code, session_id) = entry
        print("\t".join([
            "REQ", stamp(created_at), app_type, request_model, model,
            str(occupancy), str(WINDOW - occupancy), str(outp), str(inp), str(cread), str(ccreate),
            "" if status_code is None else str(status_code),
            session_label(app_type, session_id, created_at),
        ]))

    for created_at, app_type, request_model, model, message, session_id in rejects:
        limit, total, inp, comp = parse_reject(message)
        print("\t".join([
            "REJ", stamp(created_at), app_type or "", model or request_model or "",
            str(limit), str(total), str(inp), str(comp), str(max(0, total - limit)), clean(message),
            session_label(app_type, session_id, created_at),
        ]))

GO_PRICES = {
    # model: (input, output, cache_read, cache_create) USD per 1M tokens
    "deepseek-v4.1-flash": (0.15, 0.60, 0.003, 0.0),
    "deepseek-v4-flash": (0.15, 0.60, 0.003, 0.0),
    "deepseek-v4-flash-vision-exp": (0.15, 0.60, 0.003, 0.0),
    "deepseek-v4-pro": (0.66, 1.98, 0.022, 0.0),
    "deepseek-flash": (0.15, 0.60, 0.003, 0.0),
    "glm-5.3-flash": (0.15, 0.50, 0.03, 0.0),
    "glm-5.3": (1.40, 4.40, 0.26, 0.0),
    "glm-5.2": (1.40, 4.40, 0.26, 0.0),
    "glm-5.1": (1.40, 4.40, 0.26, 0.0),
    "kimi-k3": (3.00, 15.00, 0.30, 0.0),
    "kimi-k2.7-code": (0.95, 4.00, 0.19, 0.0),
    "kimi-k2.6": (0.95, 4.00, 0.16, 0.0),
    "longcat-2.0": (0.30, 1.20, 0.006, 0.0),
    "mimo-v2.5": (0.14, 0.28, 0.0028, 0.0),
    "mimo-v2.5-pro": (0.435, 0.87, 0.003625, 0.0),
    "minimax-m3": (0.30, 1.20, 0.06, 0.0),
    "minimax-m2.7": (0.30, 1.20, 0.06, 0.375),
    "minimax-m2.5": (0.30, 1.20, 0.06, 0.375),
    "muse-spark-1.3-contributor": (0.10, 0.20, 0.002, 0.0),
    "muse-spark-1.2-contributor": (0.10, 0.20, 0.002, 0.0),
    "qwen3.8-max": (2.00, 6.00, 0.25, 0.0),
    "qwen3.8-flash": (0.15, 0.47, 0.016, 0.0),
    "qwen3.7-max": (2.50, 7.50, 0.50, 0.0),
    "qwen3.7-plus": (0.40, 1.60, 0.04, 0.50),
    "qwen3.6-plus": (0.50, 3.00, 0.05, 0.625),
    "hy4-preview": (0.834, 2.501, 0.042, 0.0),
    "hy3": (0.14, 0.58, 0.035, 0.0),
    "grok-4.6": (2.00, 6.00, 0.50, 0.0),
    "gpt-5.6-luna": (0.20, 1.20, 0.02, 0.25),
}
GO_MODELS = {  # OpenCode Go /v1/models 返回的模型清单，用于筛掉其它供应商的 Codex 会话流量
    "deepseek-v4-flash", "deepseek-v4-flash-vision-exp", "deepseek-flash", "deepseek-v4.1-flash",
    "deepseek-v4-pro", "glm-5.1", "glm-5.2", "glm-5.3", "glm-5.3-flash", "grok-4.6",
    "muse-spark-1.2-contributor", "muse-spark-1.3-contributor", "omen-alpha", "gpt-5.6-luna",
    "hy3", "hy4-preview", "kimi-k2.6", "kimi-k2.7-code", "kimi-k3", "longcat-2.0",
    "mimo-v2.5", "mimo-v2.5-pro", "minimax-m2.5", "minimax-m2.7", "minimax-m3",
    "qwen3.6-plus", "qwen3.7-max", "qwen3.7-plus", "qwen3.8-flash", "qwen3.8-max",
}

GO_PEAK = {  # 该模型在 Peak 时段价格翻倍：周一至周五 01:00-04:00 与 06:00-10:00 UTC
    "deepseek-v4.1-flash", "deepseek-v4-flash", "deepseek-v4-flash-vision-exp",
    "deepseek-v4-pro", "deepseek-flash",
}
GO_MONTHLY_LIMIT = {   # 官方表「每月限制」（基础额度，不含促销加倍数）
    "deepseek-v4.1-flash": 60.0,   # 2026-09-27：官方把 4x 促销转为常驻 $60
    "deepseek-v4-flash": 30.0,
    "deepseek-v4-flash-vision-exp": 15.0, "deepseek-v4-pro": 15.0,
    "deepseek-flash": 15.0,
    "glm-5.3-flash": 60.0, "glm-5.3": 15.0, "glm-5.2": 60.0, "glm-5.1": 60.0,
    "kimi-k3": 15.0, "kimi-k2.7-code": 60.0, "kimi-k2.6": 60.0,
    "longcat-2.0": 60.0, "mimo-v2.5": 60.0, "mimo-v2.5-pro": 15.0,
    "minimax-m3": 60.0, "minimax-m2.7": 60.0, "minimax-m2.5": 60.0,
    "muse-spark-1.3-contributor": 60.0, "muse-spark-1.2-contributor": 60.0,
    "qwen3.8-max": 15.0, "qwen3.8-flash": 30.0, "qwen3.7-max": 30.0,
    "qwen3.7-plus": 60.0, "qwen3.6-plus": 60.0,
    "hy4-preview": 30.0, "hy3": 60.0, "grok-4.6": 15.0, "gpt-5.6-luna": 15.0,
}


GO_REQUEST_ESTIMATE = {   # 官方文档「预估请求数」：每 5 小时 / 每周 / 每月（1x 基础额度）
    "glm-5.3-flash": (6320, 15790, 31580),
    "glm-5.3": (220, 540, 1080),
    "glm-5.2": (880, 2150, 4300),
    "glm-5.1": (880, 2150, 4300),
    "kimi-k3": (110, 250, 490),
    "kimi-k2.7-code": (1350, 3380, 6750),
    "kimi-k2.6": (1150, 2880, 5750),
    "longcat-2.0": (11400, 28600, 57200),
    "mimo-v2.5": (30100, 75200, 150400),
    "mimo-v2.5-pro": (3250, 8150, 16300),
    "minimax-m3": (3200, 8000, 16000),
    "minimax-m2.7": (3400, 8500, 17000),
    "minimax-m2.5": (3400, 8500, 17000),
    "muse-spark-1.3-contributor": (45300, 113300, 226600),
    "muse-spark-1.2-contributor": (45300, 113300, 226600),
    "qwen3.8-max": (160, 400, 810),
    "qwen3.8-flash": (5400, 13500, 27000),
    "qwen3.7-max": (170, 420, 840),
    "qwen3.7-plus": (4300, 10800, 21600),
    "qwen3.6-plus": (3300, 8200, 16300),
    "deepseek-v4.1-flash": (6500, 16250, 32500),
    "deepseek-v4-pro": (1050, 2600, 5200),
    "deepseek-v4-flash": (13000, 32500, 65000),
    "deepseek-v4-flash-vision-exp": (6500, 16250, 32500),
    "deepseek-flash": (13000, 32500, 65000),
    "hy4-preview": (1350, 3380, 6770),
    "hy3": (4300, 10750, 21500),
    "grok-4.6": (169, 423, 845),
    "gpt-5.6-luna": (2050, 5100, 10250),
}

# ---- 官方 /v1/models：每模型 go.monthly_usage（Go 套餐月额度 USD）+ 单价 + Peak 规则 ----
# 2026-12 起 opencode 把月额度改成了按模型各自美元额度（Go / Go Plus 各一套），
# 而且这几个月里从 $60 → $80 → $100 变过好几次。这里直接读官方 /v1/models（公开接口），
# 不再把美元额度写死在表里；取不到时才回退下面的 GO_MONTHLY_LIMIT / GO_PRICES / GO_PEAK。
GO_MODELS_URL = "https://opencode.ai/zen/go/v1/models"
GO_MODELS_TTL = 6 * 3600          # 6 小时内不重复联网
GO_MODELS_ATTEMPT_GAP = 300       # 失败后 5 分钟内不重试
_GO_MODELS_MEM = [None, False]    # [data, loaded]


def _go_models_cache_path():
    return os.path.join(os.path.dirname(os.path.abspath(__file__)), "history", "go-models-cache.json")


def load_go_models(force=False):
    """读官方 /v1/models（公开，无需密钥）。返回 {"fetched_at", "attempt_at", "models"}；取不到返回 None。"""
    if _GO_MODELS_MEM[1] and not force:
        return _GO_MODELS_MEM[0]
    path = _go_models_cache_path()
    data = None
    try:
        if os.path.exists(path):
            with open(path, encoding="utf-8") as fh:
                obj = json.load(fh)
            if isinstance(obj, dict) and isinstance(obj.get("models"), dict):
                data = obj
    except Exception:
        data = None
    now = int(datetime.datetime.now().timestamp())
    fetched = int((data or {}).get("fetched_at") or 0)
    attempt = int((data or {}).get("attempt_at") or 0)
    fresh = data is not None and (now - fetched) < GO_MODELS_TTL and data.get("v") == 2
    if not fresh and (now - attempt) >= GO_MODELS_ATTEMPT_GAP:
        models = None
        try:
            req = urllib.request.Request(GO_MODELS_URL, headers={
                "User-Agent": "opencode-go-usage/2.2", "Accept": "application/json"})
            with urllib.request.urlopen(req, timeout=12) as resp:
                raw = json.loads(resp.read().decode("utf-8", "replace"))
            got = {}
            for item in (raw.get("data") or []):
                mid = str(item.get("id") or "").strip()
                if not mid:
                    continue
                go = item.get("go") or {}
                mu = go.get("monthly_usage") or {}
                cost = item.get("cost") or {}
                text = cost.get("text") or {}
                inp = (text.get("input") or {}).get("price")
                cache = ((text.get("input") or {}).get("cache") or {})
                cr = cache.get("read")
                outp = (text.get("output") or {}).get("price")
                limits_oc = item.get("limit") or {}
                got[mid] = {
                    "ctx": limits_oc.get("context"),
                    "ctx_in": limits_oc.get("input"),
                    "name": item.get("name") or mid,
                    "type": item.get("type") or "",
                    "go": mu.get("go"),
                    "go_plus": mu.get("go-plus"),
                    "in": inp, "out": outp, "cr": cr,
                    "peak": bool(cost.get("multipliers")),
                }
            if got:
                models = got
        except Exception:
            models = None
        if models is not None:
            data = {"v": 2, "fetched_at": now, "attempt_at": now, "models": models}
        else:
            if data is None:
                data = {"fetched_at": 0, "attempt_at": now, "models": {}}
            else:
                data["attempt_at"] = now
        try:
            os.makedirs(os.path.dirname(path), exist_ok=True)
            tmp = path + ".tmp"
            with open(tmp, "w", encoding="utf-8") as fh:
                json.dump(data, fh, ensure_ascii=False)
            os.replace(tmp, path)
        except Exception:
            pass
    _GO_MODELS_MEM[0] = data
    _GO_MODELS_MEM[1] = True
    return data


def go_models_info():
    """(fetched_at, count)：界面显示“月额度表同步时间”。"""
    data = load_go_models()
    if not data:
        return 0, 0
    return int(data.get("fetched_at") or 0), len(data.get("models") or {})


def go_model_meta(model):
    data = load_go_models()
    if not data:
        return None
    return (data.get("models") or {}).get(model)


def go_monthly_limit(model):
    """月额度 USD：优先官方 /v1/models 的 go.monthly_usage.go，取不到回退本地表。"""
    meta = go_model_meta(model)
    if meta:
        try:
            value = float(meta.get("go") or 0)
            if value > 0:
                return value
        except Exception:
            pass
    return float(GO_MONTHLY_LIMIT.get(model, 0.0) or 0.0)


def go_price_of(model):
    meta = go_model_meta(model)
    if meta and meta.get("in") is not None and meta.get("out") is not None:
        try:
            return (float(meta["in"]), float(meta["out"]), float(meta.get("cr") or 0.0), 0.0)
        except Exception:
            pass
    return GO_PRICES.get(model)


def go_is_peak_model(model):
    meta = go_model_meta(model)
    if meta is not None:
        return bool(meta.get("peak"))
    return model in GO_PEAK


def go_model_ids():
    ids = set(GO_MODELS)
    data = load_go_models()
    if data:
        for mid, meta in (data.get("models") or {}).items():
            if (meta.get("type") or "chat") == "chat":
                ids.add(mid)
    return ids


LIMIT_CONFIG_FILE = "limit-config.json"
LIMIT_DEFAULTS = {
    "baseMonthlyUsd": 15.0,            # 1x 基础月额度（官方表：$15 / $30 / $60 都是它的倍数）
    "promoMultiplier": 1.0,            # 促销倍数（已停用，恒为 1.0）
    "promoEndLocal": "",               # 促销结束（本机时间）——已转常驻，留空
    "promoModels": [],
}


def load_limit_config():
    """读 limit-config.json（程序设置页写入），缺失就用上面的默认值。"""
    cfg = dict(LIMIT_DEFAULTS)
    path = os.path.join(os.path.dirname(os.path.abspath(__file__)), LIMIT_CONFIG_FILE)
    try:
        if os.path.exists(path):
            with open(path, encoding="utf-8") as fh:
                data = json.load(fh)
            if isinstance(data, dict):
                for key in ("baseMonthlyUsd", "promoMultiplier", "promoEndLocal"):
                    if key in data and data[key] not in (None, ""):
                        cfg[key] = data[key]
                models = data.get("promoModels")
                if isinstance(models, list) and models:
                    cfg["promoModels"] = [str(m) for m in models]
    except Exception:
        pass
    return cfg


def parse_local(text, fallback=None):
    for fmt in ("%Y-%m-%d %H:%M:%S", "%Y.%m.%d %H:%M:%S", "%Y-%m-%dT%H:%M:%S"):
        try:
            return datetime.datetime.strptime(str(text).strip(), fmt)
        except Exception:
            continue
    return fallback


def promo_active(cfg, now=None):
    """促销是否还在生效。促销结束时间按本机时区解析。"""
    now = now or datetime.datetime.now()
    end = parse_local(cfg.get("promoEndLocal", ""), None)
    if end is None:
        return False
    return now < end


def limit_multiplier(model, cfg, now=None):
    # 2026-09-27：DeepSeek V4.1 Flash 的 4x 促销已由官方转为常驻 $60（已写进 GO_MONTHLY_LIMIT），
    # 促销倍数机制随之停用：无论配置怎么写都返回 1.0，避免旧的 promoMultiplier 再次放大额度。
    return 1.0


def effective_limit(model, cfg, now=None):
    base = go_monthly_limit(model)
    return base * limit_multiplier(model, cfg, now)


def effective_estimate(model, cfg, now=None):
    base = GO_REQUEST_ESTIMATE.get(model)
    if not base:
        return None
    mult = limit_multiplier(model, cfg, now)
    return tuple(int(round(v * mult)) for v in base)


def is_peak(created_at):
    value = datetime.datetime.utcfromtimestamp(int(created_at))
    if value.weekday() >= 5:
        return False
    hour = value.hour
    return (1 <= hour < 4) or (6 <= hour < 10)


def row_cost(model, created_at, inp, outp, cread, ccreate):
    price = go_price_of(model)
    if price is None:
        return None
    pin, pout, pcr, pcc = price
    if go_is_peak_model(model) and is_peak(created_at):
        pin, pout, pcr, pcc = pin * 2, pout * 2, pcr * 2, pcc * 2
    return (inp * pin + outp * pout + cread * pcr + ccreate * pcc) / 1000000.0


def go_provider_ids(con):
    ids = set()
    for row in con.execute("select id, name from providers"):
        if "opencode go" in (row[1] or "").lower():
            ids.add(row[0])
    return ids


def emit_quota(db_path, starts, since=0):
    """套餐窗口 token：与 calls/hourly/daily 同源，合并 CC Switch 代理表 + Codex 本机会话日志 + OpenCode 桌面版；
    不再只读 CC Switch 代理表（否则 Codex 直连/OpenCode 桌面版的近期用量会被漏掉，5 小时/每周窗口显示为 0 → 界面 --）。"""
    earliest = min(starts.values())
    if earliest <= 0:
        # 所有账号·全部时间（界面「所有账号用量」）：保持快速，只读 CC Switch 代理表，不扫描全部 Codex/OpenCode 历史
        rows = []
        try:
            con = sqlite3.connect("file:" + db_path.replace("\\", "/") + "?mode=ro", uri=True, timeout=5)
            ids = go_provider_ids(con)
            goids = go_model_ids()
            raw = con.execute("select created_at, coalesce(model, request_model, ''), input_tokens, output_tokens, cache_read_tokens, cache_creation_tokens, provider_id, provider_type, app_type from proxy_request_logs order by created_at").fetchall()
            con.close()
            for created_at, model, inp, outp, cread, ccreate, provider_id, provider_type, app_type in raw:
                if provider_id in ids or (provider_type == "codex_session" and model in goids):
                    app = app_type or ("codex" if provider_type == "codex_session" else "")
                    fresh, cached = prompt_parts(app, inp or 0, cread or 0)
                    rows.append((app, model, model, 200, created_at, fresh, outp or 0, cached, ccreate or 0, ""))
        except Exception:
            rows = []
    else:
        rows = load_rows(db_path, earliest)
    rows.sort(key=lambda r: r[4])
    limit_cfg = load_limit_config()
    for label in ("rolling", "weekly", "monthly"):
        begin = starts[label]
        tok = tok_in = tok_out = tok_cr = tok_cc = 0
        ex_tok = ex_in = ex_out = ex_cr = 0
        cost_sum = 0.0
        unknown = False
        req_count = 0
        per_model = {}
        for app_type, request_model, model, status_code, created_at, raw_inp, outp, raw_cread, raw_ccreate, _sid in rows:
            if created_at < begin:
                continue
            inp = int(raw_inp or 0)
            outp = int(outp or 0)
            cread = int(raw_cread or 0)
            ccreate = int(raw_ccreate or 0)
            if since > 0 and created_at < since:
                ex_tok += inp + outp + cread + ccreate
                ex_in += inp
                ex_out += outp
                ex_cr += cread
                continue
            total = inp + outp + cread + ccreate
            tok += total
            tok_in += inp
            tok_out += outp
            tok_cr += cread
            tok_cc += ccreate
            req_count += 1
            item = per_model.setdefault(model or "(unknown)", [0, 0.0])
            item[0] += total
            row_cost_value = row_cost(model, created_at, inp, outp, cread, ccreate)
            if row_cost_value is None:
                if total > 0:
                    unknown = True
            else:
                item[1] += row_cost_value
                cost_sum += row_cost_value
        ranked = [(name, value) for name, value in per_model.items() if value[0] > 0]
        order = sorted(ranked, key=lambda kv: -kv[1][0])[:3]
        models = ";".join("%s~%d~%.6f~%.4f" % (name, value[0], value[1], effective_limit(name, limit_cfg))
                          for name, value in order)
        print("\t".join(["QUOTA", label, str(tok), str(tok_in), str(tok_out), str(tok_cr),
                          str(tok_cc), "%.6f" % cost_sum, "1" if unknown else "0", models,
                          str(req_count), str(ex_tok), str(ex_in), str(ex_out), str(ex_cr)]))

def _opencode_catalog_ctx():
    """opencode 桌面版 opencode.db 内嵌的 models.dev 目录：模型 id -> (context, input_limit)。
    覆盖网页账号（opencode，含 -free 免费模型）与 API 登录（opencode-go）。"""
    out = {}
    db = opencode_db_path()
    if not db or not os.path.isfile(db):
        return out
    try:
        con = sqlite3.connect("file:" + db.replace("\\", "/") + "?mode=ro", uri=True, timeout=3)
        rows = con.execute(
            "select key, value from kv where key like 'models-dev:%:catalog' order by key desc limit 1"
        ).fetchall()
        con.close()
    except Exception:
        return out
    cat = None
    for _key, val in rows:
        try:
            j = json.loads(val or "{}")
            raw = gzip.decompress(base64.b64decode(j.get("base") or "")).decode("utf-8")
            parsed = json.loads(raw)
            if isinstance(parsed, list):
                cat = parsed
        except Exception:
            cat = None
    if not cat:
        return out
    # opencode-go（API 登录）优先；opencode（网页账号）补齐（含免费模型）
    for want in ("opencode-go", "opencode"):
        for prov in cat:
            if not isinstance(prov, dict):
                continue
            info = prov.get("info")
            if not isinstance(info, dict) or info.get("id") != want:
                continue
            for m in (prov.get("models") or []):
                if not isinstance(m, dict):
                    continue
                mid = str(m.get("id") or m.get("modelID") or "").strip()
                if not mid or mid in out:
                    continue
                lim = m.get("limit") if isinstance(m.get("limit"), dict) else {}
                try:
                    ctx = int(lim.get("context") or 0)
                    ctx_in = int(lim.get("input") or 0)
                except Exception:
                    continue
                if ctx > 0:
                    out[mid] = (ctx, ctx_in if (ctx_in > 0 and ctx_in < ctx) else 0)
    return out


def _codex_catalog_ctx():
    """Codex 自定义模型目录（config.toml 的 model_catalog_json 或默认 ~/.codex/codex-model-catalog.json）。"""
    out = {}
    home = (os.environ.get("OCG_CODEX_HOME") or os.path.join(os.path.expanduser("~"), ".codex")).strip()
    cands = []
    cfg = os.path.join(home, "config.toml")
    try:
        if os.path.isfile(cfg):
            for line in open(cfg, encoding="utf-8", errors="ignore"):
                mm = re.match(r'\s*model_catalog_json\s*=\s*"([^"]+)"', line)
                if mm:
                    cp = mm.group(1).replace("\\\\", "\\")
                    cands.append(os.path.expandvars(os.path.expanduser(cp)))
                    break
    except Exception:
        pass
    cands.append(os.path.join(home, "codex-model-catalog.json"))
    for cp in cands:
        if not cp or not os.path.isfile(cp):
            continue
        try:
            cj = json.load(open(cp, encoding="utf-8"))
        except Exception:
            continue
        for m in (cj.get("models") or []):
            if not isinstance(m, dict):
                continue
            mid = str(m.get("slug") or m.get("id") or "").strip()
            try:
                cw = int(m.get("context_window") or 0)
            except Exception:
                cw = 0
            if mid and cw > 0 and mid not in out:
                out[mid] = cw
        if out:
            break
    return out


def emit_limits():
    """官方额度与预估请求数（促销中会给出促销值与结束后的回落值）。"""
    cfg = load_limit_config()
    now = datetime.datetime.now()
    active = promo_active(cfg, now)
    print("\t".join(["CFG", "baseMonthlyUsd", "%.4f" % float(cfg.get("baseMonthlyUsd", 15.0) or 15.0),
                      "promoMultiplier", "%.4f" % float(cfg.get("promoMultiplier", 1) or 1),
                      "promoActive", "1" if active else "0",
                      "promoEndLocal", str(cfg.get("promoEndLocal", "")),
                      "promoModels", ",".join(cfg.get("promoModels") or [])]))
    for model in sorted(GO_REQUEST_ESTIMATE):
        est = GO_REQUEST_ESTIMATE.get(model)
        if not est:
            continue
        eff = effective_estimate(model, cfg, now) or est
        print("\t".join(["LIMIT", model,
                          "%.2f" % go_monthly_limit(model),
                          "%.2f" % effective_limit(model, cfg, now),
                          str(est[0]), str(est[1]), str(est[2]),
                          str(eff[0]), str(eff[1]), str(eff[2])]))
    data_ctx = load_go_models()
    seen_ctx = set()
    if data_ctx:
        for mid, meta in (data_ctx.get("models") or {}).items():
            ctx = meta.get("ctx") if isinstance(meta, dict) else None
            ctx_in = meta.get("ctx_in") if isinstance(meta, dict) else None
            if ctx:
                print("\t".join(["CTX", str(mid), str(ctx), str(ctx_in or 0)]))
                seen_ctx.add(str(mid))
    # opencode 桌面版网页账号 / API 登录：用 opencode.db 内嵌的 models.dev 目录补齐
    # Go 列表里没有的模型上下文（如网页免费版 deepseek-v4.1-flash-free = 200K）
    for mid, pair in _opencode_catalog_ctx().items():
        if mid in seen_ctx:
            continue
        print("\t".join(["CTX", mid, str(pair[0]), str(pair[1])]))
        seen_ctx.add(mid)
    # Codex 自定义模型目录（model_catalog_json 或 ~/.codex/codex-model-catalog.json）
    for mid, ctx in _codex_catalog_ctx().items():
        if mid in seen_ctx:
            continue
        print("\t".join(["CTX", mid, str(ctx), "0"]))
        seen_ctx.add(mid)
    fetched_at, count = go_models_info()
    print("\t".join(["GOMODELS", str(fetched_at), str(count)]))


def emit_usage(db_path, start, end):
    """任意窗口的本机用量（供与官方 Usage API 对账）。"""
    con = sqlite3.connect("file:" + db_path.replace("\\", "/") + "?mode=ro", uri=True, timeout=5)
    cur = con.cursor()
    ids = go_provider_ids(con)
    rows = cur.execute(
        "select created_at, coalesce(model, request_model, ''), input_tokens, output_tokens, "
        "cache_read_tokens, cache_creation_tokens, provider_id, provider_type, app_type "
        "from proxy_request_logs where created_at >= ? and created_at <= ? order by created_at",
        (int(start), int(end))).fetchall()
    per_model = {}
    tot = [0, 0, 0, 0, 0, 0.0]
    for created_at, model, inp, outp, cread, ccreate, provider_id, provider_type, app_type in rows:
        if not (provider_id in ids or provider_type == "codex_session"):
            continue
        fresh, cached = prompt_parts(app_type, inp, cread)
        outp = outp or 0
        ccreate = ccreate or 0
        total = fresh + cached + ccreate + outp
        value = row_cost(model, created_at, fresh, outp, cached, ccreate) or 0.0
        item = per_model.setdefault(model or "(unknown)", [0, 0, 0, 0, 0, 0.0])
        item[0] += 1
        item[1] += fresh
        item[2] += outp
        item[3] += cached
        item[4] += ccreate
        item[5] += value
        tot[0] += 1
        tot[1] += fresh
        tot[2] += outp
        tot[3] += cached
        tot[4] += ccreate
        tot[5] += value
    print("\t".join(["USAGE", str(int(start)), str(int(end)), str(tot[0]), str(tot[1]), str(tot[2]),
                      str(tot[3]), str(tot[4]), str(tot[1] + tot[2] + tot[3] + tot[4]), "%.6f" % tot[5]]))
    for model, item in sorted(per_model.items(), key=lambda kv: -(kv[1][1] + kv[1][2] + kv[1][3] + kv[1][4])):
        print("\t".join(["USAGEMODEL", model, str(item[0]), str(item[1]), str(item[2]), str(item[3]),
                          str(item[4]), str(item[1] + item[2] + item[3] + item[4]), "%.6f" % item[5]]))


def parse_iso_utc(text):
    value = str(text or "").strip()
    if not value:
        return 0
    value = value.replace("Z", "+00:00")
    try:
        return int(datetime.datetime.fromisoformat(value).timestamp())
    except Exception:
        return 0


def _official_int(v):
    try:
        s = str(v if v is not None else "").strip().replace(",", "")
        if not s:
            return 0
        return int(float(s))
    except Exception:
        return 0


def emit_official(csv_path):
    """解析官方 Usage API 导出的 CSV：请求数 / token / 价目折算金额 / 时间覆盖 / 思考强度分布。"""
    import csv as _csv
    agg = {}
    effort = {}
    rows = 0
    req_total = 0
    tot_in = tot_out = tot_reason = tot_cr = tot_cw = 0
    price_sum = 0.0
    unknown = 0
    first = None
    last = None
    with open(csv_path, encoding="utf-8", newline="") as fh:
        for row in _csv.DictReader(fh):
            rows += 1
            req_total += _official_int(row.get("requests"))
            model = (row.get("model") or "").strip()
            inp = _official_int(row.get("input_tokens"))
            outp = _official_int(row.get("output_tokens"))
            reason = _official_int(row.get("reasoning_tokens"))
            cread = _official_int(row.get("cache_read_tokens"))
            cw = _official_int(row.get("cache_write_5m_tokens")) + _official_int(row.get("cache_write_1h_tokens"))
            stamp = parse_iso_utc(row.get("created_at") or row.get("last_active_at"))
            if not stamp:
                day_txt = (row.get("day") or "").strip()
                if day_txt:
                    stamp = parse_iso_utc(day_txt + "T00:00:00Z")
            if stamp:
                first = stamp if first is None else min(first, stamp)
                last = stamp if last is None else max(last, stamp)
            if "reasoning_effort" in row:   # v2 按日聚合的 CSV 没有该列，别造 "(未提供)" 桶
                effort_key = (row.get("reasoning_effort") or "").strip() or "(未提供)"
                effort[effort_key] = effort.get(effort_key, 0) + 1
            total = inp + outp + cread + cw
            tot_in += inp; tot_out += outp; tot_reason += reason; tot_cr += cread; tot_cw += cw
            cost = row_cost(model, stamp or int(datetime.datetime.now().timestamp()), inp, outp, cread, cw)
            if cost is None:
                unknown += 1
                cost = 0.0
            price_sum += cost
            item = agg.setdefault(model or "(空)", {"rows": 0, "in": 0, "out": 0, "reason": 0, "cr": 0, "cw": 0, "cost": 0.0})
            item["rows"] += 1; item["in"] += inp; item["out"] += outp; item["reason"] += reason
            item["cr"] += cread; item["cw"] += cw; item["cost"] += cost
    print("\t".join(["OFFTOT", str(req_total if req_total > 0 else rows), str(tot_in), str(tot_out), str(tot_reason), str(tot_cr),
                      str(tot_cw), str(tot_in + tot_out + tot_cr + tot_cw), "%.6f" % price_sum,
                      str(unknown), str(first or 0), str(last or 0)]))
    for key, count in sorted(effort.items(), key=lambda kv: -kv[1]):
        print("\t".join(["OFFEFFORT", key, str(count)]))
    for model, item in sorted(agg.items(), key=lambda kv: -(kv[1]["in"] + kv[1]["out"] + kv[1]["cr"] + kv[1]["cw"])):
        tokens = item["in"] + item["out"] + item["cr"] + item["cw"]
        print("\t".join(["OFFMODEL", model, str(item["rows"]), str(item["in"]), str(item["out"]),
                          str(item["reason"]), str(item["cr"]), str(item["cw"]), str(tokens),
                          "%.6f" % item["cost"]]))


def emit_codex_durations(days=3):
    """从 Codex 会话日志推算每次请求的端到端耗时（CC Switch 对 codex 行不记耗时）。

    日志里一次请求的时间轴：function_call_output（上一步的工具结果 / 用户消息）
    → [模型思考+生成] → response_item(function_call|message) → token_usage_record。
    因此耗时 ≈ 输出项时间 − 上一次 function_call_output / 用户消息时间。
    """
    import json as _json
    base = os.path.join(codex_home(), "sessions")
    if not os.path.isdir(base):
        return
    cutoff = (datetime.datetime.now() - datetime.timedelta(days=max(1, days))).timestamp()
    cutoff_date = (datetime.datetime.now() - datetime.timedelta(days=max(1, days) + 1)).strftime("%Y-%m-%d")
    files = []
    for root, _dirs, names in os.walk(base):
        for name in names:
            if name.startswith("rollout-") and name.endswith(".jsonl"):
                path = os.path.join(root, name)
                try:
                    if os.path.getmtime(path) >= cutoff:
                        files.append(path)
                except OSError:
                    continue
    files.sort(key=os.path.getmtime)

    for path in files:
        start_ts = None
        last_output_ts = None
        pending_end = None
        turn_effort = ""
        # 性能优化：mtime 在近 3 天内、但文件名日期很老的大会话文件（被恢复过的旧会话，单个可达 400MB+），
        # 只读取文件末尾 8MB（近 3 天的记录都在尾部）；避免每次刷新把几百 MB 旧日志整份逐行扫一遍。
        base_name = os.path.basename(path)
        mdate = re.search(r"rollout-(\d{4}-\d{2}-\d{2})T", base_name)
        old_file = bool(mdate and mdate.group(1) < cutoff_date)
        try:
            fh = open(path, encoding="utf-8", errors="replace")
        except OSError:
            continue
        with fh:
            if old_file:
                try:
                    size = os.path.getsize(path)
                    if size > 8 * 1024 * 1024:
                        fh.seek(size - 8 * 1024 * 1024)
                        fh.readline()
                except OSError:
                    pass
            for line in fh:
                if ('"token_usage_record"' not in line and '"response_item"' not in line
                        and '"user_message"' not in line and '"turn_context"' not in line):
                    continue
                try:
                    obj = _json.loads(line)
                except Exception:
                    continue
                ts = parse_iso_utc(obj.get("timestamp", ""))
                if not ts:
                    continue
                kind = obj.get("type")
                payload = obj.get("payload") if isinstance(obj.get("payload"), dict) else {}
                if kind == "turn_context":
                    eff = payload.get("effort") or payload.get("reasoning_effort") or ""
                    if eff:
                        turn_effort = str(eff)
                    continue
                if kind == "response_item":
                    item_type = payload.get("type") or (payload.get("item") or {}).get("type") or ""
                    role = (payload.get("item") or {}).get("role") or payload.get("role") or ""
                    if item_type == "message" and role == "user":
                        last_output_ts = ts       # 用户消息 = 新请求的起点
                    elif item_type in ("function_call", "message"):
                        pending_end = ts          # 模型输出项 = 该请求结束
                    elif item_type == "function_call_output":
                        last_output_ts = ts       # 工具结果 = 下一请求的起点
                    continue
                if kind == "event_msg" and payload.get("type") == "user_message":
                    last_output_ts = ts
                    continue
                if kind == "token_usage_record":
                    if pending_end and last_output_ts and pending_end >= last_output_ts:
                        session_id = payload.get("session_id") or ""
                        usage = payload.get("usage") or {}
                        print("\t".join(["CDUR", str(session_id),
                                          str(pending_end),
                                          str(int((pending_end - last_output_ts) * 1000)),
                                          str(usage.get("input_tokens") or 0),
                                          str(usage.get("output_tokens") or 0),
                                          turn_effort]))
                    pending_end = None
        continue
    return


def _codex_log_label(sid, epoch):
    """日志来源的对话名称：只显示真实会话名称（不显示会话 ID）。"""
    name = session_label("codex", sid, epoch) or ""
    name = name.strip()
    if len(name) > 24:
        name = name[:24] + "\u2026"
    return name or "(\u672a\u547d\u540d\u4f1a\u8bdd)"


def _codex_log_rows(limit=60):
    """Codex 本机会话日志（~/.codex/sessions/**/rollout-*.jsonl）里的逐轮 token 用量。
    返回 [(utc_epoch, input_total, cached_input, output, model, session_id)]（新->旧）。
    注意：Codex 的 input_tokens 是总输入，cached_input_tokens 是它的子集。"""
    import glob
    root = os.path.join(codex_home(), "sessions")
    files = glob.glob(os.path.join(root, "**", "rollout-*.jsonl"), recursive=True)
    cand = sorted(((os.path.getmtime(f), f) for f in files), reverse=True)[:3]
    out = []
    for _mtime, path in cand:
        last_model = ""
        last_sid = ""
        file_sid = ""
        head_model = ""
        try:
            base = os.path.basename(path)
            mm2 = re.findall(r"[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}", base)
            if mm2:
                file_sid = mm2[0]
        except Exception:
            file_sid = ""
        # 长会话的 rollout 文件可能有几十上百 MB，模型名只出现在文件开头的
        # turn_context / session_meta 里；只扫尾部 2MB 会拿不到模型（显示 --）。
        try:
            with open(path, "r", encoding="utf-8", errors="replace") as hf:
                hbuf = hf.read(262144)
            for hl in hbuf.split("\n"):
                if '"model"' not in hl:
                    continue
                try:
                    ho = json.loads(hl)
                except Exception:
                    continue
                hp = ho.get("payload") or {}
                if isinstance(hp, dict):
                    cm = hp.get("model") or (hp.get("info") or {}).get("model") or ""
                    if cm:
                        head_model = str(cm)
                        break
        except Exception:
            head_model = ""
        try:
            size = os.path.getsize(path)
            start = max(0, size - 2 * 1024 * 1024)
            with open(path, "r", encoding="utf-8", errors="replace") as fh:
                if start:
                    fh.seek(start)
                    fh.readline()
                for line in fh:
                    if '"model"' in line and len(last_model) == 0:
                        try:
                            mo = json.loads(line)
                            mm = mo.get("payload") or {}
                            if isinstance(mm, dict):
                                cand_model = mm.get("model") or (mm.get("info") or {}).get("model") or ""
                                if cand_model:
                                    last_model = str(cand_model)
                        except Exception:
                            pass
                    if '"input_tokens"' not in line:
                        continue
                    try:
                        obj = json.loads(line)
                    except Exception:
                        continue
                    payload = obj.get("payload") or {}
                    usage = None
                    if obj.get("type") == "token_usage_record":
                        usage = payload.get("usage") or {}
                    elif isinstance(payload, dict) and payload.get("type") == "token_count":
                        usage = (payload.get("info") or {}).get("last_token_usage") or {}
                    if not isinstance(usage, dict) or not usage:
                        continue
                    inp = int(usage.get("input_tokens") or 0)
                    cac = int(usage.get("cached_input_tokens") or 0)
                    outp = int(usage.get("output_tokens") or 0)
                    if inp + outp <= 0:
                        continue
                    ts = obj.get("timestamp") or ""
                    dt = None
                    for fmt in ("%Y-%m-%dT%H:%M:%S.%fZ", "%Y-%m-%dT%H:%M:%SZ"):
                        try:
                            dt = datetime.datetime.strptime(ts, fmt); break
                        except Exception:
                            dt = None
                    if dt is None:
                        continue
                    epoch = calendar.timegm(dt.timetuple())   # UTC 秒，与代理表 created_at 同口径
                    row_sid = payload.get("session_id") or payload.get("thread_id") or ""
                    if not row_sid:
                        row_sid = last_sid or file_sid
                    if row_sid:
                        last_sid = row_sid
                    out.append((epoch, inp, cac, outp, (last_model or head_model), row_sid))
        except Exception:
            continue
    out.sort(key=lambda r: -r[0])
    return out[:limit]


def _head_model(path):
    """从 rollout 文件开头取模型名（模型名只写在 turn_context 里，长会话尾部拿不到）。"""
    try:
        with open(path, "r", encoding="utf-8", errors="replace") as hf:
            hbuf = hf.read(262144)
        for hl in hbuf.split("\n"):
            if '"model"' not in hl:
                continue
            try:
                ho = json.loads(hl)
            except Exception:
                continue
            hp = ho.get("payload") or {}
            if isinstance(hp, dict):
                cm = hp.get("model") or (hp.get("info") or {}).get("model") or ""
                if cm:
                    return str(cm)
    except Exception:
        pass
    return ""


def _codex_log_errors(limit=30):
    """从会话日志里取失败轮次（429 / 5xx）：[(epoch, status, duration_ms, message, model, sid)]
    失败轮次不会产生 token 记录，不补的话“最近 10 次请求”会一直停在上一次成功的时间。"""
    import glob as _glob
    root = os.path.join(codex_home(), "sessions")
    dirs = []
    for delta in (0, 1):
        d = datetime.date.today() - datetime.timedelta(days=delta)
        dirs.append(os.path.join(root, d.strftime("%Y"), d.strftime("%m"), d.strftime("%d")))
    files = []
    for d in dirs:
        files.extend(_glob.glob(os.path.join(d, "rollout-*.jsonl")))
    files = sorted(set(files), key=lambda f: os.path.getmtime(f), reverse=True)[:6]
    out = []
    for f in files:
        base = os.path.basename(f)
        msid = re.findall(r"[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}", base)
        file_sid = msid[0] if msid else ""
        model = _head_model(f)
        try:
            with open(f, "r", encoding="utf-8", errors="replace") as fh:
                for line in fh:
                    if '"task_complete"' not in line or '"error"' not in line:
                        continue
                    try:
                        o = json.loads(line)
                    except Exception:
                        continue
                    pay = o.get("payload") or {}
                    if not isinstance(pay, dict) or pay.get("type") != "task_complete":
                        continue
                    err = pay.get("error")
                    if not isinstance(err, dict) or not err:
                        continue
                    ts = o.get("timestamp") or ""
                    dt = None
                    for fmt in ("%Y-%m-%dT%H:%M:%S.%fZ", "%Y-%m-%dT%H:%M:%SZ"):
                        try:
                            dt = datetime.datetime.strptime(ts, fmt)
                            break
                        except Exception:
                            dt = None
                    if dt is None:
                        continue
                    epoch = calendar.timegm(dt.timetuple())
                    status = 0
                    info = err.get("codex_error_info") or {}
                    if isinstance(info, dict):
                        for v in info.values():
                            if isinstance(v, dict) and v.get("http_status_code"):
                                try:
                                    status = int(v.get("http_status_code"))
                                    break
                                except Exception:
                                    status = 0
                    msg = str(err.get("message") or "")
                    if not status:
                        m2 = re.search(r"last status:\s*(\d{3})", msg)
                        if m2:
                            status = int(m2.group(1))
                    if not status:
                        # OpenCode Go / Codex 有时把真实 HTTP 状态只写在错误正文里，例如 [400101] ...（上游 400）。
                        # 不能直接回退成 500，否则程序连通性表会把 400 误报成 500。
                        for pat in (r"\[(\d{3})\d{2,}\]", r"(?:http[_ ]?status|status(?:Code)?)\s*[:=]\s*(\d{3})", r"\bHTTP\s+(\d{3})\b"):
                            m3 = re.search(pat, msg, re.IGNORECASE)
                            if m3:
                                cand = int(m3.group(1))
                                if 400 <= cand <= 599:
                                    status = cand
                                    break
                    if not status:
                        status = 500
                    try:
                        dur = int(pay.get("duration_ms") or 0)
                    except Exception:
                        dur = 0
                    out.append((epoch, status, dur, msg, model, file_sid))
        except Exception:
            continue
    out.sort(key=lambda r: -r[0])
    return out[:limit]


def _opencode_desktop_rows(limit=60, since_epoch=0):
    """opencode 桌面版（rune）本地库 ~/.local/share/opencode/opencode.db：
    session_message 里 type='assistant' 的每条 = 一次模型请求（含 tokens / 首字 / 完成时间 / variant）。"""
    db = opencode_db_path()
    if not os.path.exists(db):
        return []
    out = []
    rows = []
    try:
        con = sqlite3.connect("file:" + db.replace("\\", "/") + "?mode=ro", uri=True, timeout=3)
        try:
            if since_epoch:
                rows = con.execute(
                    "select m.id, m.session_id, m.time_created, m.data, coalesce(v.title,'') "
                    "from session_message m left join session_v2 v on v.id = m.session_id "
                    "where m.type = 'assistant' and m.time_created >= ? order by m.time_created desc limit ?",
                    (int(since_epoch * 1000), int(limit))).fetchall()
            else:
                rows = con.execute(
                    "select m.id, m.session_id, m.time_created, m.data, coalesce(v.title,'') "
                    "from session_message m left join session_v2 v on v.id = m.session_id "
                    "where m.type = 'assistant' order by m.time_created desc limit ?",
                    (int(limit),)).fetchall()
        except Exception:
            # 兼容没有 session_v2 或列结构变动的 opencode 版本：退回只读 session_message
            try:
                if since_epoch:
                    rows = con.execute(
                        "select id, session_id, time_created, data, '' from session_message "
                        "where type = 'assistant' and time_created >= ? order by time_created desc limit ?",
                        (int(since_epoch * 1000), int(limit))).fetchall()
                else:
                    rows = con.execute(
                        "select id, session_id, time_created, data, '' from session_message "
                        "where type = 'assistant' order by time_created desc limit ?",
                        (int(limit),)).fetchall()
            except Exception:
                rows = []
        con.close()
    except Exception:
        return []
    good = ("", "stop", "length", "tool-calls", "function-call", "content-filter")
    for mid_msg, sid, tcreated, data, title in rows:
        try:
            d = json.loads(data or "{}")
        except Exception:
            continue
        tm = d.get("time") or {}
        created = tm.get("created") or tcreated or 0
        completed = tm.get("completed") or tm.get("streamed") or created
        firstt = tm.get("firstToken") or 0
        toks = d.get("tokens") or {}
        cache = toks.get("cache") or {}
        mm = d.get("model") or {}
        model_id = str(mm.get("id") or "")
        variant = str(mm.get("variant") or "")
        fin = str(d.get("finish") or "").strip()
        epoch = int(completed / 1000) if completed > 10 ** 12 else int(completed)
        label = (title or "").strip() or (sid or "opencode 桌面版会话")
        if len(label) > 24:
            label = label[:24] + "\u2026"
        out.append({
            "msgid": mid_msg or "",
            "epoch": epoch,
            "app": "opencode-desktop",
            "rmodel": model_id or "--",
            "model": model_id or "--",
            "status": "200" if fin in good else "500",
            "latency": str(max(0, int(completed - created))),
            "first": (str(max(0, int(firstt - created))) if firstt else ""),
            "stream": "1",
            "head": ("来源：opencode 桌面版本机库（opencode.db）" + ("；finish=" + fin if fin else "") + "；variant=" + (variant or "default"))[:200],
            "label": label,
            "sid": sid or "",
            "in": int(toks.get("input") or 0),
            "out": int(toks.get("output") or 0),
            "cr": int(cache.get("read") or 0),
            "effort": variant,
        })
    return out


def emit_conn(db_path, limit):
    rows = []
    # CC S 数据库不是必需的：没有安装 CC S 的新电脑上，仍然继续读取 Codex 日志与 opencode.db
    try:
        if db_path and os.path.exists(db_path):
            con = sqlite3.connect("file:" + db_path.replace("\\", "/") + "?mode=ro", uri=True, timeout=5)
            cur = con.cursor()
            placeholders = ",".join("?" for _ in APPS)
            sql = (
                "select created_at, app_type, request_model, model, status_code, latency_ms, "
                "first_token_ms, is_streaming, error_message, session_id, input_tokens, output_tokens, cache_read_tokens "
                "from proxy_request_logs where app_type in (" + placeholders + ") "
                "order by created_at desc limit ?"
            )
            for row in cur.execute(sql, (*APPS, int(limit))):
                created_at, app_type, request_model, model, status, latency, first, streaming, err, session_id, inp, outp, cread = row
                head = (err or "").replace("\t", " ").replace("\r", " ").replace("\n", " ").strip()
                if len(head) > 200:
                    head = head[:200] + "..."
                rows.append({"epoch": int(created_at), "app": app_type or "", "rmodel": request_model or "", "model": model or "",
                             "status": "" if status is None else str(status),
                             "latency": "" if latency is None else str(latency),
                             "first": "" if first is None else str(first),
                             "stream": "1" if streaming else "0", "head": head,
                             "label": session_label(app_type, session_id, created_at), "sid": session_id or "",
                             "in": int(inp or 0), "out": int(outp or 0), "cr": int(cread or 0)})
            con.close()
    except Exception:
        rows = []

    # 合并 Codex 本机会话日志：Codex 不走 CC Switch 代理时，代理表里一条都没有，
    # 用日志补上「请求体 / 缓存读 / 计费新增 / 命中率」（缺 TTFT 与上游端到端）
    seen_log = []
    for epoch, inp, cac, outp, model, sid in _codex_log_rows(int(limit) * 2):
        dup = False
        for r in rows:
            if r["app"] == "codex" and abs(r["epoch"] - epoch) <= 3 and abs(r["in"] - inp) <= max(500, inp // 50):
                dup = True
                break
        if not dup:
            # 同一轮在日志里会同时出现 token_usage_record 与 token_count 两条，去重
            for se, si in seen_log:
                if abs(se - epoch) <= 5 and abs(si - inp) <= 200:
                    dup = True
                    break
        if dup:
            continue
        seen_log.append((epoch, inp))
        rows.append({"epoch": epoch, "app": "codex", "rmodel": model or "--", "model": model or "--",
                     "status": "200", "latency": "", "first": "", "stream": "1",
                     "head": ("来源：Codex 本机会话日志（客户端口径；缓存读≥50% 才采用，否则置 --）"
                              if cac * 2 >= inp else
                              "来源：Codex 本机会话日志（该条缓存读字段异常，已置 --）"),
                     "label": _codex_log_label(sid, epoch),
                     "sid": sid,
                     "in": inp, "out": outp,
                     "cr": (cac if (inp > 0 and cac * 2 >= inp) else -1)})

    # 失败轮次（429 / 5xx）：日志里不产生 token 记录，单独补成一行，时间用真实请求时间
    for epoch, status, dur, msg, model, sid in _codex_log_errors(30):
        dup = False
        for r in rows:
            if r["app"] == "codex" and abs(r["epoch"] - epoch) <= 3:
                dup = True
                break
        if dup:
            continue
        rows.append({"epoch": epoch, "app": "codex", "rmodel": model or "--", "model": model or "--",
                     "status": str(status), "latency": (str(dur) if dur > 0 else ""),
                     "first": "", "stream": "1",
                     "head": ("来源：Codex 本机会话日志（失败轮次）｜" + msg)[:200],
                     "label": _codex_log_label(sid, epoch), "sid": sid,
                     "in": 0, "out": 0, "cr": -1})

    # opencode 桌面版（rune）：本机 opencode.db 里的 assistant 消息（每轮一条；不经过 CC S 代理表）
    seen_od = set()
    for od in _opencode_desktop_rows(max(30, int(limit))):
        key = od.get("msgid") or (od["epoch"], od["in"], od["out"])
        if key in seen_od:
            continue
        seen_od.add(key)
        rows.append({
            "epoch": od["epoch"], "app": od["app"], "rmodel": od["rmodel"], "model": od["model"],
            "status": od["status"], "latency": od["latency"], "first": od["first"], "stream": od["stream"],
            "head": od["head"], "label": od["label"], "sid": od["sid"],
            "in": od["in"], "out": od["out"], "cr": od["cr"], "effort": od["effort"],
        })

    rows.sort(key=lambda r: -r["epoch"])
    limit_int = int(limit)
    if limit_int >= 20:
        # 防止高速的 Codex 请求把稀疏的 Claude / OpenCode 桌面版挤出 limit 之外：
        # 每个稀疏应用各自保底最新 per_app 条，总输出条数仍为 limit。
        per_app = min(40, max(10, limit_int // 4))
        sparse = ([r for r in rows if (r.get("app") or "").startswith("claude")][:per_app]
                  + [r for r in rows if r.get("app") == "opencode-desktop"][:per_app])
        if sparse:
            main = rows[:limit_int]
            main_ids = set(id(r) for r in main)
            extra = [r for r in sparse if id(r) not in main_ids]
            if extra and len(extra) < limit_int:
                main = rows[:max(0, limit_int - len(extra))] + extra
                main.sort(key=lambda r: -r["epoch"])
                rows = main
    for r in rows[:limit_int]:
        print("\t".join([
            "CONN", stamp(r["epoch"]), r["app"], r["rmodel"], r["model"],
            r["status"], r["latency"], r["first"], r["stream"], r["head"],
            r["label"], r["sid"], str(r["in"]), str(r["out"]), str(r["cr"]),
            str(r.get("effort", "")),
        ]))


def emit_rate429(db_path, minutes=60):
    """统计最近 N 分钟内的 429：CC S 代理表 + Codex 本机会话日志。
    Codex 直连 opencode 时不会进代理表，所以必须同时看日志。"""
    since = int((datetime.datetime.now() - datetime.timedelta(minutes=max(1, int(minutes)))).timestamp())
    ccs = 0
    last = 0
    log_count = 0
    ray = ""
    try:
        c3 = sqlite3.connect("file:" + db_path.replace("\\", "/") + "?mode=ro", uri=True, timeout=5)
        row = c3.execute("select count(*), coalesce(max(created_at), 0) from proxy_request_logs "
                         "where status_code = 429 and created_at >= ?", (since,)).fetchone()
        if row:
            ccs = int(row[0] or 0)
            last = max(last, int(row[1] or 0))
    except Exception:
        pass
    try:
        import glob as _glob
        root = os.path.join(codex_home(), "sessions")
        dirs = []
        for delta in (0, 1):
            d = datetime.date.today() - datetime.timedelta(days=delta)
            dirs.append(os.path.join(root, d.strftime("%Y"), d.strftime("%m"), d.strftime("%d")))
        files = []
        for d in dirs:
            files.extend(_glob.glob(os.path.join(d, "rollout-*.jsonl")))
        files = sorted(set(files), key=lambda f: os.path.getmtime(f), reverse=True)
        for f in files[:8]:
            try:
                with open(f, "r", encoding="utf-8", errors="replace") as fh:
                    for line in fh:
                        if '"http_status_code": 429' not in line and "429 Too Many Requests" not in line:
                            continue
                        try:
                            o = json.loads(line)
                        except Exception:
                            continue
                        ts = o.get("timestamp") or ""
                        dt = None
                        for fmt in ("%Y-%m-%dT%H:%M:%S.%fZ", "%Y-%m-%dT%H:%M:%SZ"):
                            try:
                                dt = datetime.datetime.strptime(ts, fmt)
                                break
                            except Exception:
                                dt = None
                        if dt is None:
                            continue
                        epoch = calendar.timegm(dt.timetuple())
                        if epoch < since:
                            continue
                        log_count += 1
                        if epoch > last:
                            last = epoch
                        if not ray:
                            mray = re.search(r"([0-9a-f]{16}-[A-Z]{3})", line)
                            if mray:
                                ray = mray.group(1)
            except Exception:
                continue
    except Exception:
        pass
    print("\t".join(["RATE429", str(ccs + log_count), str(last), str(ccs), str(log_count), ray]))


def main() -> int:
    if len(sys.argv) < 3:
        print("usage: ccswitch-claude-calls.py <db> <yyyy-mm-dd> [calls|hourly|daily]", file=sys.stderr)
        return 2

    mode = sys.argv[3] if len(sys.argv) > 3 else "calls"
    if mode == "rate429":
        minutes = 60
        if len(sys.argv) > 4:
            try:
                minutes = int(sys.argv[4])
            except ValueError:
                minutes = 60
        emit_rate429(sys.argv[1], minutes)
        return 0
    if mode == "zeromiss":
        since = int(sys.argv[4]) if len(sys.argv) > 4 else 0
        con2 = sqlite3.connect("file:" + sys.argv[1].replace("\\", "/") + "?mode=ro", uri=True, timeout=5)
        ids2 = go_provider_ids(con2)
        go_ids2 = go_model_ids()
        raw2 = con2.execute("select created_at, coalesce(model, request_model, ''), input_tokens, output_tokens, "
                            "cache_read_tokens, cache_creation_tokens, provider_id, provider_type, app_type "
                            "from proxy_request_logs where created_at >= ? order by created_at desc", (since,)).fetchall()
        big = []
        for created_at, model, inp, outp, cread, ccreate, pid, ptype, app in raw2:
            if not (pid in ids2 or (ptype == "codex_session" and model in go_ids2)):
                continue
            i, c = prompt_parts(app or "", inp or 0, cread or 0)
            if i + (outp or 0) + c + (ccreate or 0) < 5000:
                continue
            big.append((created_at, i, c, outp or 0, "claude" in (app or "").lower()))
        zero = [r for r in big if r[2] == 0 and (r[1] + r[2]) >= 20000]
        wasted = 0.0
        for created_at, i, c, o, _isclaude in zero:
            factor = 2.0 if is_peak(created_at) else 1.0
            wasted += i * (0.15 - 0.003) / 1e6 * factor
        recent = [r for r in big if r[4]][:10]   # 最近 10 条里只看 Claude（Codex 走自己的会话，不参与这个判定）
        recent_zero = len([r for r in recent if r[2] == 0 and (r[1] + r[2]) >= 20000])
        print("\t".join(["ZEROMISS", str(len(zero)), str(sum(r[1] for r in zero)),
                          "%.6f" % wasted, str(recent_zero), str(len(recent))]))
        return 0
    if mode == "quota":
        now = datetime.datetime.now()
        defaults = {
            "rolling": int((now - datetime.timedelta(hours=5)).timestamp()),
            "weekly": int((now - datetime.timedelta(days=7)).timestamp()),
            "monthly": int((now - datetime.timedelta(days=30)).timestamp()),
        }
        starts = dict(defaults)
        for index, label in enumerate(("rolling", "weekly", "monthly")):
            if len(sys.argv) > 4 + index:
                try:
                    starts[label] = int(sys.argv[4 + index])
                except ValueError:
                    pass
        since = 0
        if len(sys.argv) > 7:
            try:
                since = int(sys.argv[7])
            except ValueError:
                since = 0
        emit_quota(sys.argv[1], starts, since)
        return 0
    if mode == "limits":
        emit_limits()
        return 0
    if mode == "official":
        if len(sys.argv) < 5:
            print("usage: helper <db> <yyyy-mm-dd> official <csv-path>", file=sys.stderr)
            return 2
        emit_official(sys.argv[4])
        return 0
    if mode == "codexdur":
        days = 3
        if len(sys.argv) > 4:
            try:
                days = int(sys.argv[4])
            except ValueError:
                pass
        emit_codex_durations(days)
        return 0
    if mode == "usage":
        start = int(sys.argv[4]) if len(sys.argv) > 4 else int((datetime.datetime.now() - datetime.timedelta(hours=24)).timestamp())
        end = int(sys.argv[5]) if len(sys.argv) > 5 else int(datetime.datetime.now().timestamp())
        emit_usage(sys.argv[1], start, end)
        return 0
    if mode == "conn":
        limit = 10
        if len(sys.argv) > 4:
            try:
                limit = int(sys.argv[4])
            except ValueError:
                pass
        emit_conn(sys.argv[1], max(1, min(limit, 500)))
        return 0

    try:
        since = datetime.datetime.strptime(sys.argv[2], "%Y-%m-%d")
    except ValueError:
        since = datetime.datetime.now().replace(hour=0, minute=0, second=0, microsecond=0)

    rows = load_rows(sys.argv[1], int(since.timestamp()))
    if mode == "hourly":
        emit_hourly(rows)
    elif mode == "daily":
        emit_daily(rows)
    elif mode == "window":
        emit_window(rows, since, sys.argv[1])
    else:
        emit_calls(rows)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())