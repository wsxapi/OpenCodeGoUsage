r"""Extract API keys from the local CC Switch database.

Source marker
  source folder  : 脱敏复刻发布版（不包含本机路径）
  application    : opencode-go-usage
  dev source tag : Codex develop
  secondary      : none

Usage: python ccswitch-find-key.py <cc-switch.db>
Prints one key per line, de-duplicated.
"""
import json
import sqlite3
import sys


def main() -> int:
    if len(sys.argv) < 2:
        print("usage: ccswitch-find-key.py <cc-switch.db>", file=sys.stderr)
        return 2

    db = sys.argv[1].replace("\\", "/")
    try:
        con = sqlite3.connect("file:" + db + "?mode=ro", uri=True, timeout=5)
        cur = con.cursor()
        rows = cur.execute(
            "select settings_config, is_current, app_type from providers "
            "where app_type like 'claude%' or app_type = 'codex' "
            "order by is_current desc, case when app_type='claude-desktop' then 0 when app_type='claude' then 1 else 2 end"
        ).fetchall()
    except sqlite3.Error as exc:
        print("read failed: {0}".format(exc), file=sys.stderr)
        return 1

    candidates = []
    for settings_config, is_current, app_type in rows:
        try:
            config = json.loads(settings_config)
        except Exception:
            continue
        if not isinstance(config, dict):
            continue
        env = config.get("env", {})
        if not isinstance(env, dict):
            continue
        for name, value in env.items():
            if not isinstance(value, str):
                continue
            upper = name.upper()
            if not (upper.endswith("AUTH_TOKEN") or upper.endswith("API_KEY")):
                continue
            if not (value.startswith("sk-") or value.startswith("oc_sk_")):
                continue
            # Current providers first; within the same provider prefer the new
            # unified oc_sk_ key over legacy sk- keys.
            priority = (0 if is_current else 10) + (0 if value.startswith("oc_sk_") else 1)
            candidates.append((priority, value))

    seen = set()
    for _priority, value in sorted(candidates, key=lambda item: item[0]):
        if value in seen:
            continue
        seen.add(value)
        print(value)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())