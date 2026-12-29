r"""Environment self-check for OpenCode Go usage.

Source marker
  source folder  : 脱敏复刻发布版（不包含本机路径）
  application    : opencode-go-usage
  dev source tag : Codex develop
  secondary      : none

Usage: python ccswitch-doctor.py [cc-switch.db] [--recent-minutes N]
Prints one TSV row per check:
  CHECK <name> <status> <detail> <fix>
status: OK | WARN | FAIL | SKIP
Only local facts are inspected here; the OpenCode API reachability check is done
by the GUI (it owns the API key).
"""
import datetime
import io
import json
import os
import socket
import sqlite3
import sys

LOCAL = os.environ.get("LOCALAPPDATA", "")
ROAMING = os.environ.get("APPDATA", "")
HOME = os.path.expanduser("~")
CLAUDE_3P = os.environ.get("OCG_CLAUDE_3P") or os.path.join(LOCAL, "Claude-3p")
CLAUDE_LIB = os.path.join(CLAUDE_3P, "configLibrary")
CODEX_HOME = os.environ.get("OCG_CODEX_HOME") or os.environ.get("CODEX_HOME") or os.path.join(HOME, ".codex")
HEADER = "x-opencode-session"


def emit(name, status, detail, fix=""):
    print("\t".join(["CHECK", name, status, detail.replace("\t", " "), fix.replace("\t", " ")]))


def load_json(path):
    try:
        with io.open(path, "r", encoding="utf-8") as handle:
            return json.loads(handle.read())
    except Exception:
        return None


def claude_inference_config():
    """Return (path, data) of the Claude Desktop third-party inference config."""
    if not os.path.isdir(CLAUDE_LIB):
        return None, None
    for name in sorted(os.listdir(CLAUDE_LIB)):
        if not name.lower().endswith(".json") or name.startswith("_"):
            continue
        path = os.path.join(CLAUDE_LIB, name)
        data = load_json(path)
        if isinstance(data, dict) and (
            "inferenceGatewayBaseUrl" in data
            or "inferenceProvider" in data
            or "inferenceCustomHeaders" in data
        ):
            return path, data
    return None, None


def read_codex_provider():
    """Return (provider_name, base_url, session_header) from ~/.codex/config.toml."""
    cfg = os.path.join(CODEX_HOME, "config.toml")
    if not os.path.isfile(cfg):
        return None
    try:
        with io.open(cfg, "r", encoding="utf-8", errors="replace") as handle:
            text = handle.read()
    except Exception:
        return None
    provider = ""
    for line in text.splitlines():
        if line.strip().startswith("model_provider"):
            provider = line.split("=", 1)[-1].strip().strip('"').strip("'")
            break
    if not provider:
        return ("", "", "")
    base = ""
    session = ""
    section = "[model_providers." + provider + "]"
    inside = False
    for line in text.splitlines():
        stripped = line.strip()
        if stripped.startswith("[") and stripped.endswith("]"):
            if stripped == section:
                inside = True
                continue
            if inside:
                break
        if not inside:
            continue
        if stripped.startswith("base_url"):
            base = stripped.split("=", 1)[-1].strip().strip('"').strip("'")
        if HEADER in stripped:
            session = stripped.split("=", 1)[-1].strip().strip('"').strip("'")
    return (provider, base, session)


def port_open(host, port):
    try:
        sock = socket.create_connection((host, int(port)), 1.5)
        sock.close()
        return True
    except Exception:
        return False


def main():
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    db = args[0] if args else os.path.join(HOME, ".cc-switch", "cc-switch.db")
    recent = 120
    if "--recent-minutes" in sys.argv:
        try:
            recent = int(sys.argv[sys.argv.index("--recent-minutes") + 1])
        except Exception:
            pass

    # 1) helper scripts
    here = os.path.dirname(os.path.abspath(__file__))
    missing = [n for n in ("ccswitch-claude-calls.py", "ccswitch-find-key.py", "fix-opencode-session.py")
               if not os.path.isfile(os.path.join(here, n))]
    if missing:
        emit("助手脚本", "FAIL", "缺少 " + "、".join(missing), "把 tools 目录整体复制过来（exe 与脚本必须在一起）")
    else:
        emit("助手脚本", "OK", "ccswitch-claude-calls.py / ccswitch-find-key.py / fix-opencode-session.py 都在", "")

    # 2) CC Switch database
    have_db = os.path.isfile(db)
    con = None
    if have_db:
        try:
            con = sqlite3.connect("file:" + db.replace("\\", "/").replace("\\", "/") + "?mode=ro", uri=True, timeout=5)
        except Exception as exc:
            con = None
            emit("CC Switch 数据库", "FAIL", "打开失败：" + str(exc), "确认 CC Switch 已安装并至少启动过一次")
    if have_db and con is not None:
        try:
            providers = con.execute("select count(*) from providers").fetchone()[0]
            emit("CC Switch 数据库", "OK", db + "（providers " + str(providers) + " 条）", "")
        except Exception as exc:
            emit("CC Switch 数据库", "FAIL", "读表失败：" + str(exc), "数据库可能是旧版本，升级 CC Switch 后重试")
    elif not have_db:
        emit("CC Switch 数据库", "FAIL", "没有找到 " + db, "安装并启动 CC Switch；或在下方「程序设置」里填写数据库路径")

    # 3) CC Switch proxy port
    listen_port = 0
    if con is not None:
        try:
            rows = con.execute("select distinct listen_port from proxy_config where listen_port is not null").fetchall()
            ports = [int(r[0]) for r in rows if r[0]]
            if ports:
                listen_port = ports[0]
        except Exception:
            pass
    if listen_port:
        if port_open("127.0.0.1", listen_port):
            emit("CC Switch 代理端口", "OK", "127.0.0.1:" + str(listen_port) + " 正在监听", "")
        else:
            emit("CC Switch 代理端口", "FAIL", "127.0.0.1:" + str(listen_port) + " 没有监听",
                 "启动 CC Switch，并在「代理」页把对应 App 的代理开关打开")
    else:
        emit("CC Switch 代理端口", "WARN", "没读到监听端口", "打开一次 CC Switch 的代理页，让配置写入数据库")
    try:
        if con is not None:
            rp = con.execute("select proxy_enabled, enabled from proxy_config where app_type='claude'").fetchone()
            if rp is None:
                emit("CC Switch 路由（Claude）", "WARN", "没读到 claude 的路由配置",
                     "打开 CC Switch → 设置 → 路由，开启「路由总开关」，并在「路由启用」里打开 Claude")
            elif not (rp[0] or 0):
                emit("CC Switch 路由（Claude）", "FAIL", "路由总开关未开启",
                     "CC Switch → 设置 → 路由 → 「本地路由」里打开「路由总开关」；供应商卡片带「需要路由」时，路由不开就连不通")
            elif not (rp[1] or 0):
                emit("CC Switch 路由（Claude）", "FAIL", "路由总开关已开，但「路由启用」里 Claude 未开启",
                     "CC Switch → 设置 → 路由 → 「路由启用」里把 Claude 打开（Codex / Gemini / Grok Build 可保持关闭）")
            else:
                emit("CC Switch 路由（Claude）", "OK",
                     "路由总开关已开；路由启用：Claude 已开启（本地端口 " + str(listen_port or "?") + "）", "")
    except Exception:
        pass

    # 4) Claude Desktop
    claude_installed = os.path.isdir(CLAUDE_3P) or os.path.isdir(os.path.join(ROAMING, "Claude"))
    if not claude_installed:
        emit("Claude 桌面版", "SKIP", "本机未安装 Claude 桌面版", "")
        emit("Claude 第三方配置", "SKIP", "未安装，跳过", "")
        emit("Claude 网关地址", "SKIP", "未安装，跳过", "")
        emit("Claude 代理记录", "SKIP", "未安装，跳过", "")
    else:
        emit("Claude 桌面版", "OK", CLAUDE_3P if os.path.isdir(CLAUDE_3P) else os.path.join(ROAMING, "Claude"), "")
        path, data = claude_inference_config()
        expected_gateway_token = ""
        if con is not None:
            try:
                row = con.execute("select value from settings where key='claude_desktop_gateway_token'").fetchone()
                expected_gateway_token = (row[0] if row else "") or ""
            except Exception:
                expected_gateway_token = ""
        if data is None:
            emit("Claude 第三方配置", "WARN", "没找到第三方推理配置（configLibrary 为空）",
                 "在 Claude 桌面版里配置一次第三方推理（走 CC Switch 的本地代理），再重新检测")
        else:
            session = ""
            headers = data.get("inferenceCustomHeaders")
            if isinstance(headers, dict):
                value = headers.get(HEADER)
                if isinstance(value, str):
                    session = value
            base = data.get("inferenceGatewayBaseUrl") or data.get("inferenceBaseUrl") or data.get("baseUrl") or ""
            gateway_key = data.get("inferenceGatewayApiKey") or ""
            problems = []
            if not session:
                problems.append("x-opencode-session 为空（会导致 HTTP 400 MissingSessionID）")
            if expected_gateway_token and gateway_key != expected_gateway_token:
                problems.append("本地网关令牌不匹配（会导致 HTTP 401 gateway token 无效）")
            if problems:
                emit("Claude 第三方配置", "FAIL", "；".join(problems) + "；base=" + (base or "(未读到)"),
                     "回主界面点「一键修复 Claude 桌面版网关认证 / 会话头」，然后手动重启 Claude 桌面版")
            else:
                emit("Claude 第三方配置", "OK", "本地网关令牌与 x-opencode-session 均正确；base=" + (base or "(未读到)"), "")
        path, data = claude_inference_config()
        if data is not None:
            base = data.get("inferenceGatewayBaseUrl") or ""
            models = data.get("inferenceModels")
            model_count = len(models) if isinstance(models, list) else 0
            problems = []
            if not base:
                problems.append("no-inferenceGatewayBaseUrl")
            elif ("127.0.0.1" not in base) and ("localhost" not in base):
                problems.append("gateway-not-local: " + base)
            elif listen_port and (str(listen_port) not in base):
                problems.append("gateway-port-mismatch: " + base)
            if model_count == 0:
                problems.append("no-models")
            if problems:
                emit("Claude 网关地址", "FAIL", "; ".join(problems),
                     "在 Claude 桌面版里把第三方推理地址改成 CC Switch 的本地代理地址（127.0.0.1:" + str(listen_port or "端口") + "）")
            else:
                emit("Claude 网关地址", "OK", base + "；模型 " + str(model_count) + " 个", "")
        if con is not None:
            try:
                # 只看“最近一条 Claude 请求”（不能只看失败请求：云端改好后旧失败会一直留在库里，会永久误判）
                latest = con.execute("select status_code, error_message from proxy_request_logs where app_type='claude-desktop' order by created_at desc limit 1").fetchone()
                latest_code = (latest[0] if latest else 0) or 0
                latest_error = (latest[1] if latest else "") or ""
                if latest_code >= 400 and ("requires Global regions" in latest_error or "Select Global" in latest_error):
                    emit("OpenCode 工作区区域", "FAIL", "最近一条 Claude 请求仍是 HTTP " + str(latest_code) + "：当前 Go 模型要求工作区 Privacy 选择 Global", "打开 OpenCode 控制台 → 当前工作区 → Privacy → Global；这是云端隐私设置，不能由本地修复脚本代改")
                elif latest_code:
                    emit("OpenCode 工作区区域", "OK", "最近一条 Claude 请求 HTTP " + str(latest_code) + "，未再出现 Global 区域限制", "")
                else:
                    emit("OpenCode 工作区区域", "OK", "库里还没有 Claude 桌面版请求记录（无法判断区域限制）", "")
            except Exception:
                pass
            try:
                since = int(datetime.datetime.now().timestamp()) - recent * 60
                n = con.execute("select count(*) from proxy_request_logs where app_type='claude-desktop' and created_at>=?", (since,)).fetchone()[0]
                total = con.execute("select count(*) from proxy_request_logs where app_type='claude-desktop'").fetchone()[0]
                if n > 0:
                    emit("Claude 代理记录", "OK", "近 " + str(recent) + " 分钟 " + str(n) + " 条（历史共 " + str(total) + " 条）", "")
                elif total > 0:
                    emit("Claude 代理记录", "WARN", "近 " + str(recent) + " 分钟没有新记录（历史有 " + str(total) + " 条）",
                         "在 Claude 里发一条消息，确认走的是本地代理，然后重新检测")
                else:
                    emit("Claude 代理记录", "FAIL", "一条记录都没有", "确认 Claude 的第三方地址指向 CC Switch 的本地代理端口")
            except Exception:
                pass

    # 5) Codex
    codex_cfg = os.path.join(CODEX_HOME, "config.toml")
    if not os.path.isfile(codex_cfg):
        emit("Codex 桌面版", "SKIP", "本机未安装 Codex（没有 ~/.codex/config.toml）", "")
        emit("Codex 供应商配置", "SKIP", "未安装，跳过", "")
        emit("Codex 调用记录", "SKIP", "未安装，跳过", "")
    else:
        emit("Codex 桌面版", "OK", codex_cfg, "")
        info = read_codex_provider()
        if info is None:
            emit("Codex 供应商配置", "FAIL", "config.toml 读不出来", "检查文件编码，或重新生成一次 Codex 配置")
        else:
            provider, base, session = info
            if session:
                emit("Codex 供应商配置", "OK", "provider=" + (provider or "(空)") + "；x-opencode-session 已设置", "")
            else:
                emit("Codex 供应商配置", "FAIL", "provider=" + (provider or "(空)") + " 的 x-opencode-session 为空",
                     "本程序不改 Codex 配置（避免与其它工具抢写）；需要时手动运行 tools\\fix-codex-session.py 补 x-opencode-session")
        if con is not None:
            try:
                since = int(datetime.datetime.now().timestamp()) - recent * 60
                n = con.execute("select count(*) from proxy_request_logs where app_type='codex' and created_at>=?", (since,)).fetchone()[0]
                total = con.execute("select count(*) from proxy_request_logs where app_type='codex'").fetchone()[0]
                if n > 0:
                    emit("Codex 调用记录", "OK", "近 " + str(recent) + " 分钟 " + str(n) + " 条（历史共 " + str(total) + " 条）", "")
                elif total > 0:
                    emit("Codex 调用记录", "WARN", "近 " + str(recent) + " 分钟没有新记录（历史有 " + str(total) + " 条）",
                         "在 Codex 里发一条消息，确认会话日志同步在工作，然后重新检测")
                else:
                    emit("Codex 调用记录", "FAIL", "一条记录都没有", "确认 Codex 的会话日志同步（codex_session）已启用")
            except Exception:
                pass

    if con is not None:
        con.close()
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
