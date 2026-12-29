r"""Repair Claude Desktop's local gateway token and x-opencode-session header.

Source marker
  source folder  : 脱敏复刻发布版（不包含本机路径）
  application    : opencode-go-usage
  dev source tag : Codex develop
  secondary      : 2026-10-08 unified oc_sk_ / local gateway repair

Claude Desktop talks to the CC Switch local endpoint with a local `ccs-...`
gateway token. The upstream OpenCode `oc_sk_...` key belongs in CC Switch's
provider configuration, not in Claude Desktop's `inferenceGatewayApiKey`.
OpenCode Go also requires a stable non-empty `x-opencode-session` header.

Usage:
  python fix-opencode-session.py [--dry-run] [--session <id>] [--db <path>]
"""
import argparse
import datetime
import io
import json
import os
import shutil
import sqlite3
import sys
import uuid

HEADER = "x-opencode-session"
HERE = os.path.dirname(os.path.abspath(__file__))
SESSION_FILE = os.path.join(HERE, ".opencode-session-id")
CONFIG_DIR = os.path.join(os.environ.get("OCG_CLAUDE_3P") or os.path.join(os.environ.get("LOCALAPPDATA", os.path.expanduser("~")), "Claude-3p"), "configLibrary")
DEFAULT_DB = os.path.join(os.path.expanduser("~"), ".cc-switch", "cc-switch.db")


def load_session_id(explicit):
    if explicit:
        return explicit.strip()
    if os.path.exists(SESSION_FILE):
        with io.open(SESSION_FILE, encoding="utf-8") as handle:
            value = handle.read().strip()
        if value:
            return value
    value = str(uuid.uuid4())
    with io.open(SESSION_FILE, "w", encoding="utf-8") as handle:
        handle.write(value + "\n")
    return value


def load_gateway_token(db_path):
    if not os.path.isfile(db_path):
        return "", "CC Switch 数据库不存在：" + db_path
    try:
        con = sqlite3.connect("file:" + db_path.replace("\\", "/") + "?mode=ro", uri=True, timeout=5)
        try:
            row = con.execute("select value from settings where key='claude_desktop_gateway_token'").fetchone()
        finally:
            con.close()
    except Exception as exc:
        return "", "读取 CC Switch 本地网关令牌失败：" + str(exc)
    token = (row[0] if row else "") or ""
    if not token.startswith("ccs-"):
        return "", "CC Switch 尚未生成 claude_desktop_gateway_token（应为 ccs- 开头）"
    return token, ""


def targets():
    if not os.path.isdir(CONFIG_DIR):
        return []
    found = []
    for name in sorted(os.listdir(CONFIG_DIR)):
        if not name.lower().endswith(".json") or name.startswith("_"):
            continue
        path = os.path.join(CONFIG_DIR, name)
        try:
            with io.open(path, encoding="utf-8") as handle:
                data = json.load(handle)
        except Exception:
            continue
        if isinstance(data, dict) and (
            "inferenceGatewayBaseUrl" in data
            or "inferenceProvider" in data
            or "inferenceCustomHeaders" in data
        ):
            found.append((path, data))
    return found




def latest_global_region_error(db_path):
    """Return the latest Claude Desktop upstream privacy-region error, if present."""
    if not os.path.isfile(db_path):
        return ""
    try:
        con = sqlite3.connect("file:" + db_path.replace("\\", "/") + "?mode=ro", uri=True, timeout=5)
        try:
            # 只看最近一条 Claude 请求（只看失败请求会把已解决的旧阻断一直报下去）
            row = con.execute(
                "select status_code, error_message from proxy_request_logs "
                "where app_type='claude-desktop' "
                "order by created_at desc limit 1"
            ).fetchone()
        finally:
            con.close()
    except Exception:
        return ""
    code = (row[0] if row else 0) or 0
    message = (row[1] if row else "") or ""
    if code >= 400 and ("requires Global regions" in message or "Select Global" in message):
        return message
    return ""


def masked(value):
    if not value:
        return "(空)"
    if len(value) <= 12:
        return value[:4] + "…"
    return value[:6] + "…" + value[-4:]


def main():
    parser = argparse.ArgumentParser(add_help=True)
    parser.add_argument("--dry-run", action="store_true")
    parser.add_argument("--session", default="")
    parser.add_argument("--db", default=DEFAULT_DB)
    args = parser.parse_args()

    session_id = load_session_id(args.session)
    gateway_token, gateway_error = load_gateway_token(args.db)
    global_region_error = latest_global_region_error(args.db)
    now = datetime.datetime.now().strftime("%Y.%m.%d %H:%M:%S")

    print("一键修复：Claude 桌面版本地网关认证 + x-opencode-session")
    print("本机时间：{0}".format(now))
    print("配置目录：{0}".format(CONFIG_DIR))
    print("会话 ID：{0}".format(session_id))
    if gateway_error:
        print("[警告] " + gateway_error)
    else:
        print("CC Switch 本地网关令牌：" + masked(gateway_token))
    if global_region_error:
        print("[阻断] Claude 请求已经通过本地网关，但上游拒绝当前模型：工作区 Privacy 需要选择 Global。")
        print("[阻断标记] GLOBAL_REGIONS_REQUIRED")
    print("")

    items = targets()
    if not items:
        print("没有找到 Claude Desktop 第三方推理配置文件。")
        return 1

    changed = 0
    failed = 0
    for path, data in items:
        name = os.path.basename(path)
        changes = []
        headers = data.get("inferenceCustomHeaders")
        if not isinstance(headers, dict):
            headers = {}
            data["inferenceCustomHeaders"] = headers
        if headers.get(HEADER) != session_id:
            headers[HEADER] = session_id
            changes.append("写入 x-opencode-session")

        base = str(data.get("inferenceGatewayBaseUrl") or "")
        local_gateway = "127.0.0.1" in base or "localhost" in base
        if local_gateway and gateway_token and data.get("inferenceGatewayApiKey") != gateway_token:
            data["inferenceGatewayApiKey"] = gateway_token
            changes.append("同步本地网关令牌 ccs-…")
        elif local_gateway and not gateway_token:
            failed += 1
            print("[失败] {0}  本地网关配置存在，但无法读取 ccs- 网关令牌".format(name))
            continue

        if not changes:
            print("[跳过] {0}  本地网关令牌与会话头均正确".format(name))
            continue
        if args.dry_run:
            print("[预览] {0}  {1}".format(name, "；".join(changes)))
            continue

        backup = path + ".bak-opencode-session-" + datetime.datetime.now().strftime("%Y%m%d-%H%M%S")
        try:
            shutil.copy2(path, backup)
            with io.open(path, "w", encoding="utf-8", newline="") as handle:
                json.dump(data, handle, ensure_ascii=False, indent=2)
                handle.write("\n")
            changed += 1
            print("[已修复] {0}  {1}；备份：{2}".format(name, "；".join(changes), os.path.basename(backup)))
        except Exception as exc:
            failed += 1
            print("[失败] {0}  {1}".format(name, exc))

    print("")
    if args.dry_run:
        print("预览完成：尚未写入。")
        return 0 if not failed else 1
    print("处理完成：{0} 个文件已修复，{1} 个失败。".format(changed, failed))
    if global_region_error:
        print("本地网关认证与 x-opencode-session 已处理；但 Claude 当前请求仍被 OpenCode 云端 Privacy 拒绝。")
        print("请在 OpenCode 控制台的当前工作区 Privacy 中选择 Global；这是云端隐私/数据区域设置，程序不会代替用户修改。")
    else:
        print("请手动完全退出并重新打开 Claude Desktop 后生效；本工具不会结束任何桌面客户端进程。")
    return 0 if not failed else 1


if __name__ == "__main__":
    raise SystemExit(main())
