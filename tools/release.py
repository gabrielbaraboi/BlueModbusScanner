#!/usr/bin/env python3
"""Writes actualizare.txt for a release: the file the application reads to learn about the new version.

  python3 release.py FOLDER VERSION "23 December 2026" [news.ro.txt]

FOLDER already contains the installer, the exe, the manual, README.txt and notes.md (lines starting with "- "
become the news in the update window). news.ro.txt holds the version, the date and the news in Romanian.
The keys and the file name are Romanian because version 1.19 already reads them.
"""
import sys, os, hashlib

folder, version, date = sys.argv[1:4]

def entry(key, name):
    data = open(os.path.join(folder, name), 'rb').read()
    return '%s=%s|%d|%s' % (key, name, len(data), hashlib.sha256(data).hexdigest())

def news(lines): return [l.strip()[2:].strip() for l in lines if l.startswith('- ')]

en = news(open(os.path.join(folder, 'notes.md'), encoding='utf-8'))
ro_date, ro = date, en
if len(sys.argv) > 4:
    lines = open(sys.argv[4], encoding='utf-8').read().split('\n')
    if lines[0].strip() != version: sys.exit('news.ro.txt is for %s, not for %s' % (lines[0].strip(), version))
    ro_date, ro = lines[1].strip(), news(lines)
out = ['versiune=' + version, 'data=' + ro_date, 'date=' + date]
out += ['nou=' + l for l in ro] + ['new=' + l for l in en]
out += [entry('instalare', 'BlueModbusScanner_Setup_%s.exe' % version)]
out += [entry('portabil', n) for n in ('BlueModbusScanner.exe', 'Manual_BlueModbus_Scanner.pdf', 'README.txt')]
open(os.path.join(folder, 'actualizare.txt'), 'w', encoding='utf-8', newline='\r\n').write('\n'.join(out) + '\n')
