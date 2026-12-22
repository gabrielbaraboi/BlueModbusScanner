# server de test: imită github.com/<repo>/releases  (latest/download redirectează, ca GitHub)
import http.server,os,sys,time,hashlib
root=sys.argv[1]
class H(http.server.BaseHTTPRequestHandler):
    def log_message(s,*a): open(root+'/req.log','a').write(s.path+'\n')
    def do_GET(s):
        p=s.path.split('?')[0]
        mode=p.split('/')[1]; rest='/'.join(p.split('/')[2:])
        if mode=='gol': s.send_error(404); return
        if rest.startswith('latest/download/'):
            s.send_response(302); s.send_header('Location','/%s/f/%s'%(mode,rest.split('/')[-1])); s.end_headers(); return
        n=rest.split('/')[-1]
        f=os.path.join(root,mode,n)
        if not os.path.exists(f): f=os.path.join(root,'ok',n)
        if not os.path.exists(f): s.send_error(404); return
        d=open(f,'rb').read()
        if mode=='stricat' and n.endswith('.exe'): d=d[:-1]+b'X'
        if mode=='taiat' and n.endswith('.exe'): d=d[:len(d)//2]
        s.send_response(200); s.send_header('Content-Length',str(len(d))); s.end_headers()
        for i in range(0,len(d),20000):
            try: s.wfile.write(d[i:i+20000])
            except Exception: return
            if mode=='lent': time.sleep(.05)
http.server.ThreadingHTTPServer(('127.0.0.1',5899),H).serve_forever()
