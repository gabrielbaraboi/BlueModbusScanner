import os,hashlib,sys
d='/tmp/claude-0/up/ok'; os.makedirs(d,exist_ok=True)
fs={'BlueModbusScanner_Setup_9.1.0.exe':b'SETUP'*60000,'BlueModbusScanner.exe':b'NOU'*100000,'Manual_BlueModbus_Scanner.pdf':b'PDF9'*50000,'CITESTE.txt':b'citeste'}
o=['versiune=9.1.0','data=24 decembrie 2026','nou=Prima noutate, cu diacritice: ăîșțâ','nou=A doua noutate, ceva mai lungă, ca să se vadă cum trece pe rândul următor în fereastră']
for n,b in fs.items():
    open(d+'/'+n,'wb').write(b); o.append('%s=%s|%d|%s'%('instalare' if 'Setup' in n else 'portabil',n,len(b),hashlib.sha256(b).hexdigest()))
open(d+'/actualizare.txt','w').write('\r\n'.join(o))
os.makedirs('/tmp/claude-0/up/vechi',exist_ok=True); open('/tmp/claude-0/up/vechi/actualizare.txt','w').write('\n'.join(o).replace('9.1.0','1.2.0'))
os.makedirs('/tmp/claude-0/up/rau',exist_ok=True); open('/tmp/claude-0/up/rau/actualizare.txt','w').write('<html>login</html>')
