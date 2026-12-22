#!/usr/bin/env python3
"""Scrie actualizare.txt pentru un release: fisierul pe care il citeste programul ca sa afle de versiunea noua.

  python3 release.py FOLDER VERSIUNE "22 decembrie 2026"

FOLDER contine deja BlueModbusScanner_Setup_<v>.exe, BlueModbusScanner.exe, Manual_BlueModbus_Scanner.pdf,
CITESTE.txt, zip-ul portabil si notes.md (randurile cu "- " devin noutatile din fereastra de actualizare).
Apoi se publica totul in repo:
  gh release create v<v> -R gabrielbaraboi/BlueModbusScanner -t "BlueModbus Scanner <v>" -F notes.md --latest FISIERE
"""
import sys,os,hashlib
d,v,date=sys.argv[1:4]
def line(k,n):
    b=open(os.path.join(d,n),'rb').read(); return '%s=%s|%d|%s'%(k,n,len(b),hashlib.sha256(b).hexdigest())
o=['versiune='+v,'data='+date]
o+=['nou='+l[2:].strip() for l in open(os.path.join(d,'notes.md'),encoding='utf-8') if l.startswith('- ')]
o+=[line('instalare','BlueModbusScanner_Setup_%s.exe'%v)]+[line('portabil',n) for n in ('BlueModbusScanner.exe','Manual_BlueModbus_Scanner.pdf','CITESTE.txt')]
open(os.path.join(d,'actualizare.txt'),'w',encoding='utf-8',newline='\r\n').write('\n'.join(o)+'\n')
