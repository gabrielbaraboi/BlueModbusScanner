#!/usr/bin/env python3
"""Checks the register lists in devices/ and writes devices/index.txt, the file the application reads.

  python3 tools/devices.py          write the index
  python3 tools/devices.py --check  only check that it is up to date
"""
import sys, os, re, glob, hashlib

folder = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'devices')
errors, lines, seen = [], [], {}
for path in sorted(glob.glob(os.path.join(folder, '*.mbl'))):
    name = os.path.basename(path); data = open(path, 'rb').read()
    def bad(text): errors.append(name + ': ' + text)
    if not re.match(r'^[A-Za-z0-9][A-Za-z0-9._-]{0,95}\.mbl$', name): bad('only letters, digits, . _ - in the file name'); continue
    if len(data) > 512 * 1024: bad('larger than 512 KB'); continue
    try: text = data.decode('utf-8-sig')
    except UnicodeDecodeError: bad('not UTF-8'); continue
    meta, count = {}, 0
    for n, line in enumerate(text.splitlines(), 1):
        if not line.strip(): continue
        f = line.split('\t')
        if line.startswith('#'):
            if len(f) > 1: meta[f[0][1:]] = f[1].replace('|', '/').strip()
            continue
        if len(f) < 5 or not f[3].isdigit() or int(f[3]) > 65535 or f[2] not in ('1', '2', '3', '4'): bad('line %d is not a register' % n)
        else: count += 1
        if re.search(r'\b\d{1,3}(\.\d{1,3}){3}\b', line): bad('line %d contains an IP address' % n)
    if 'Conexiune' in meta: bad('contains a saved connection; make the file with "Share a device…"')
    if not meta.get('Vendor') or not meta.get('Model'): bad('#Vendor or #Model is missing')
    if not count: bad('no registers')
    title = (meta.get('Vendor', '') + ' ' + meta.get('Model', '')).lower()
    if title in seen: bad('same vendor and model as ' + seen[title])
    seen[title] = name
    source = meta.get('Source', '')
    if source and not source.startswith('https://'): bad('#Source must start with https://')
    lines.append('device=' + '|'.join([name, str(len(data)), hashlib.sha256(data).hexdigest(), meta.get('Vendor', ''), meta.get('Model', ''), meta.get('Settings', ''), str(count), source]))
if errors: sys.exit('\n'.join(errors))
index = os.path.join(folder, 'index.txt'); new = '\n'.join(lines) + '\n'
old = open(index, encoding='utf-8').read() if os.path.exists(index) else ''
if '--check' in sys.argv: sys.exit(0 if old == new else 'devices/index.txt is not up to date: run python3 tools/devices.py')
open(index, 'w', encoding='utf-8', newline='\n').write(new)
print('%d devices%s' % (len(lines), '' if old != new else ', nothing changed'))
