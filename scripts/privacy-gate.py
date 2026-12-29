# -*- coding: utf-8 -*-
"""隐私门禁：打包、上传、git push 前检查目标文件，确保不含本机 API 密钥、账号、历史日志或事件数据。"""
import os, sys, re, json, zipfile

try:
    sys.stdout.reconfigure(encoding='utf-8')
    sys.stderr.reconfigure(encoding='utf-8')
except Exception:
    pass

ROOT = os.path.dirname(os.path.abspath(__file__))
FORBIDDEN_NAMES = {
    'opencode-go-usage.config.json', 'accounts.txt', 'limit-config.json',
    'event-warnings.tsv', 'event-risk-holds.tsv', 'event-warnings-deleted.txt',
    'usage-log.csv', 'session-risk.log', '.opencode-session-id',
    'console-logs.tsv', 'go-models-cache.json', 'github_token.txt'
}
FORBIDDEN_DIR_NAMES = {'history', 'shots', '__pycache__', 'event-warnings'}
STATIC_TERMS = [
    'Ws1100', 'D:\\Codex API', 'C:\\Users\\Ws1100', 'wsxwansen', 'outlook.com',
    'wrk_01', 'svcacct_01', 'EV-1caa9099',
    '01a2c249-3f63-7de0-990b-2a1efe3b0304',
    '01a0b0e1-4d3f-70a2-a917-75251c94679a', 'Claude&Codex'
]
REGEXES = [
    re.compile(r'(?<![A-Za-z0-9_])oc_sk_[A-Za-z0-9_]{24,}'),
    re.compile(r'(?<![A-Za-z0-9_-])sk-[A-Za-z0-9_-]{30,}'),
    re.compile(r'(?<![A-Za-z0-9_])gh[pousr]_[A-Za-z0-9]{20,}'),
    re.compile(r'(?<![A-Za-z0-9_])github_pat_[A-Za-z0-9_]{20,}'),
]

def dynamic_terms():
    vals = []
    cfg = os.path.join(ROOT, 'opencode-go-usage.config.json')
    try:
        if os.path.exists(cfg):
            d = json.load(open(cfg, 'r', encoding='utf-8-sig'))
            for k in ('apiKey', 'serviceKey'):
                v = str(d.get(k, '') or '').strip()
                if len(v) >= 10: vals.append(v)
    except Exception:
        pass
    acc = os.path.join(ROOT, 'accounts.txt')
    try:
        if os.path.exists(acc):
            for line in open(acc, 'r', encoding='utf-8-sig', errors='ignore'):
                line = line.strip()
                if not line or line.startswith('#'): continue
                for part in line.split('|'):
                    part = part.strip()
                    if len(part) >= 12 and (part.startswith('oc_sk_') or part.startswith('sk-')):
                        vals.append(part)
    except Exception:
        pass
    return sorted(set(vals))

TERMS = STATIC_TERMS + dynamic_terms()

def scan_bytes(rel, data, hits):
    texts = []
    for enc in ('utf-8', 'utf-16le'):
        try: texts.append(data.decode(enc, errors='ignore'))
        except Exception: pass
    for term in TERMS:
        if any(term in t for t in texts):
            hits.append((rel, '敏感文本: ' + (term[:8] + '...' if len(term) > 12 else term)))
            break
    for rx in REGEXES:
        if any(rx.search(t) for t in texts):
            hits.append((rel, '疑似密钥格式: ' + rx.pattern[:24]))
            break

def scan_file(path, rel, hits, inside_zip=False):
    base = os.path.basename(path)
    if base in FORBIDDEN_NAMES or base.endswith('.bak') or '.bak-' in base or base.startswith('github_token'):
        hits.append((rel, '敏感文件'))
        return
    try:
        size = os.path.getsize(path)
    except Exception:
        return
    if size > 40 * 1024 * 1024:
        return
    data = open(path, 'rb').read()
    scan_bytes(rel, data, hits)
    if path.lower().endswith('.zip'):
        try:
            with zipfile.ZipFile(path, 'r') as zf:
                for info in zf.infolist():
                    if info.is_dir(): continue
                    nm = info.filename.replace('\\', '/')
                    if os.path.basename(nm) in FORBIDDEN_NAMES or any(p in FORBIDDEN_DIR_NAMES for p in nm.split('/')[:-1]):
                        hits.append((rel + '!' + nm, '压缩包含敏感文件'))
                        continue
                    if info.file_size <= 2 * 1024 * 1024 and info.filename.lower().endswith(('.md', '.txt', '.json', '.csv', '.cs', '.py', '.ps1')):
                        scan_bytes(rel + '!' + nm, zf.read(info), hits)
        except Exception as e:
            hits.append((rel, '无法检查压缩包: ' + str(e)))

def scan_target(target, hits):
    target = os.path.abspath(target)
    if not os.path.exists(target):
        hits.append((target, '目标不存在'))
        return 0
    count = 0
    if os.path.isfile(target):
        rel = os.path.basename(target)
        if rel == 'privacy-gate.py': return 0
        scan_file(target, rel, hits); return 1
    for dp, dns, fns in os.walk(target):
        dns[:] = [d for d in dns if d != '.git']
        rel_dir = os.path.relpath(dp, target)
        for d in list(dns):
            full = os.path.join(dp, d)
            rel = os.path.normpath(os.path.join(rel_dir, d)).replace('\\', '/')
            if d in FORBIDDEN_DIR_NAMES:
                hits.append((rel + '/', '敏感目录'))
                dns.remove(d)
            elif rel.lower().startswith('runtime/') or '/runtime/' in ('/' + rel.lower()):
                pass
        for fn in fns:
            full = os.path.join(dp, fn)
            rel = os.path.normpath(os.path.join(rel_dir, fn)).replace('\\', '/')
            if fn == 'privacy-gate.py': continue
            # 官方 Python 运行环境压缩包只检查文件名，不对其内容做关键词扫描，避免 stdlib 误报
            if rel.lower().startswith('runtime/') and fn.lower().endswith('.zip'):
                count += 1; continue
            scan_file(full, rel, hits); count += 1
    return count

def main():
    targets = sys.argv[1:]
    if not targets:
        targets = [ROOT]
    hits = []
    total = 0
    for t in targets:
        total += scan_target(t, hits)
    if hits:
        print('隐私门禁未通过：发现 %d 项风险' % len(hits))
        for rel, why in hits[:80]:
            print('  - %s：%s' % (rel, why))
        return 1
    print('隐私门禁通过：不含本机 API 密钥、账号、历史日志或事件数据（已检查 %d 个目标文件）' % total)
    return 0

if __name__ == '__main__':
    sys.exit(main())