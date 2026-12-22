#!/bin/bash
# Compilează și împachetează versiunea din src/Program.cs în folderul „out”. Folosit de GitHub (Actions → Publică versiunea)
# și merge la fel pe orice Linux cu: mono-mcs, mono-devel, nsis, zip, python3.
set -euo pipefail
cd "$(dirname "$0")/.."
V=$(sed -n 's/.*AssemblyVersion("\([0-9]*\.[0-9]*\.[0-9]*\).*/\1/p' src/Program.cs)
[ -n "$V" ] || { echo "Nu găsesc versiunea în src/Program.cs"; exit 1; }
grep -q "define VERSION \"$V\"" installer/BlueModbusScanner.nsi || { echo "installer-ul are alt număr de versiune decât $V"; exit 1; }
python3 - "$V" <<'P'
import sys,re
v=sys.argv[1]; s=open('CHANGELOG.md',encoding='utf-8').read()
m=re.search(r'^## '+re.escape(v)+r' – ([^\n]+)\n(.*?)(?=^## |\Z)',s,re.M|re.S)
if not m or '- ' not in m.group(2): sys.exit('CHANGELOG.md nu are noutățile pentru '+v)
import os,shutil; shutil.rmtree('out',ignore_errors=True); os.makedirs('out')
open('out/notes.md','w',encoding='utf-8').write(m.group(2).strip()+'\n'); open('out/data.txt','w',encoding='utf-8').write(m.group(1).strip())
P
R=/usr/lib/mono/4.0-api
( cd src && mcs -nostdlib -noconfig -r:$R/mscorlib.dll -r:$R/System.dll -r:$R/System.Drawing.dll -r:$R/System.Windows.Forms.dll \
    -codepage:utf8 -langversion:5 -target:winexe -optimize+ -win32icon:app.ico -out:../out/BlueModbusScanner.exe *.cs )
cp docs/Manual_BlueModbus_Scanner.pdf docs/CITESTE.txt out/
( cd installer && makensis -V2 "-DEXEDIR=../out" "-DDOCDIR=../out" BlueModbusScanner.nsi && mv "BlueModbusScanner_Setup_$V.exe" ../out/ )
( cd out && zip -q "BlueModbusScanner_v${V}_portabil.zip" BlueModbusScanner.exe Manual_BlueModbus_Scanner.pdf CITESTE.txt )
python3 tools/release.py out "$V" "$(cat out/data.txt)"
rm out/data.txt; echo "$V" > out/VERSIUNE
ls -la out
