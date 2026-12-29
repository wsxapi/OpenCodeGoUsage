r"""Ensure the active Codex provider carries a non-empty x-opencode-session header.

Source marker
  source folder  : 脱敏复刻发布版（不包含本机路径）
  application    : opencode-go-usage
  dev source tag : Codex develop
  secondary      : none

Usage:
  python fix-codex-session.py [--dry-run] [--file <config.toml>] [--session <id>]

OpenCode Go rejects requests whose x-opencode-session header is missing or empty.
Codex keeps provider headers in ~/.codex/config.toml under the provider section
that model_provider points at (http_headers = { ... }). This script makes sure the
header exists and is non-empty; it keeps the value stable in .opencode-session-id.
"""
import argparse
import io
import os
import re
import shutil
import sys
import uuid

HEADER = "x-opencode-session"
CODEX_CFG = os.path.join(os.path.expanduser("~"), ".codex", "config.toml")
SESSION_FILE = os.path.join(os.path.dirname(os.path.abspath(__file__)), ".opencode-session-id")


def load_session_id(explicit):
    if explicit:
        return explicit.strip()
    if os.path.exists(SESSION_FILE):
        value = io.open(SESSION_FILE, encoding="utf-8").read().strip()
        if value:
            return value
    value = str(uuid.uuid4())
    io.open(SESSION_FILE, "w", encoding="utf-8").write(value + "\n")
    return value


def provider_name(text):
    match = re.search(r'^\s*model_provider\s*=\s*"([^"]+)"', text, re.M)
    return match.group(1) if match else ""


def fix_section(text, provider, session_id):
    """Return (new_text, action)."""
    header_line = '[model_providers.' + provider + ']'
    start = text.find(header_line)
    if start < 0:
        return text, "no-section"
    end = len(text)
    for match in re.finditer(r'^\s*\[[^\]]+\]\s*$', text[start + len(header_line):], re.M):
        end = start + len(header_line) + match.start()
        break
    section = text[start:end]

    line = re.search(r'^\s*http_headers\s*=\s*\{(?P<body>[^}]*)\}', section, re.M)
    if line:
        body = line.group("body")
        if HEADER in body:
            if re.search(r'"' + HEADER + r'"\s*=\s*""', body):
                new_body = re.sub(r'("' + HEADER + r'"\s*=\s*)""', lambda m: m.group(1) + '"' + session_id + '"', body, count=1)
                action = "filled-empty-header"
            else:
                return text, "already-set"
        else:
            new_body = body.rstrip().rstrip(",") + (", " if body.strip() else "") + '"' + HEADER + '" = "' + session_id + '"'
            action = "added-header"
        new_section = section[:line.start("body")] + new_body + section[line.end("body"):]
    else:
        indent = "\n"
        new_section = section.rstrip() + indent + 'http_headers = { "' + HEADER + '" = "' + session_id + '" }' + "\n"
        action = "added-http_headers"
    return text[:start] + new_section + text[end:], action


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--dry-run", action="store_true")
    parser.add_argument("--file", default=CODEX_CFG)
    parser.add_argument("--session", default="")
    args = parser.parse_args()

    path = args.file
    if not os.path.isfile(path):
        print("not-installed: " + path)
        return 2
    text = io.open(path, encoding="utf-8", errors="replace").read()
    provider = provider_name(text)
    if not provider:
        print("no-model_provider in " + path)
        return 3
    session_id = load_session_id(args.session)
    new_text, action = fix_section(text, provider, session_id)
    print("provider=" + provider + " action=" + action)
    if action == "already-set":
        return 0
    if action == "no-section":
        print("section [model_providers." + provider + "] not found")
        return 4
    if args.dry_run:
        print("dry-run: no file written")
        return 0
    shutil.copyfile(path, path + ".bak-opencode-session")
    io.open(path, "w", encoding="utf-8", newline="").write(new_text)
    print("written: " + path)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
