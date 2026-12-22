import markdown, re
from PIL import Image
md = open('manual.md', encoding='utf-8').read()
body = markdown.markdown(md, extensions=['tables'])
def fig(m):
    alt, src = m.group(1), m.group(2)
    w = Image.open(src).size[0]
    cls = ' class="small"' if w < 900 else ''
    return f'<figure><img{cls} src="{src}" alt="{alt}"><figcaption>{alt}</figcaption></figure>'
body = re.sub(r'<p><img alt="([^"]*)" src="([^"]*)" /></p>', fig, body)
css = """
@page { size: A4; margin: 16mm 15mm 16mm 15mm; }
body { font-family: Inter, 'DejaVu Sans', sans-serif; font-size: 10pt; line-height: 1.45; color: #1d2329; }
h1 { font-size: 24pt; margin: 0 0 2pt; color: #12324f; }
.sub { color: #6b7782; margin: 0 0 14pt; }
h2 { font-size: 15pt; color: #12324f; border-bottom: 1.5pt solid #12324f; padding-bottom: 3pt; margin: 18pt 0 8pt; page-break-after: avoid; break-after: avoid; }
p, li { margin: 0 0 6pt; }
ul, ol { padding-left: 18pt; margin: 0 0 8pt; }
code { font-family: 'DejaVu Sans Mono', monospace; font-size: 8.8pt; background: #eef1f4; padding: 0 3pt; border-radius: 2pt; }
table { border-collapse: collapse; width: 100%; margin: 4pt 0 10pt; font-size: 9pt; page-break-inside: auto; }
tr { page-break-inside: avoid; }
th { background: #12324f; color: #fff; text-align: left; font-weight: 600; }
th, td { border: 0.6pt solid #c9d1d9; padding: 4pt 6pt; vertical-align: top; }
tr:nth-child(even) td { background: #f5f7f9; }
figure { margin: 6pt 0 12pt; page-break-inside: avoid; }
figure img { width: 100%; border: 0.6pt solid #b8c0c8; }
.warn { border-left: 3pt solid #c47f00; background: #fff6e5; padding: 6pt 9pt; margin: 4pt 0 12pt; font-size: 9.5pt; }
figure img.small { width: auto; max-width: 100%; }
figcaption { font-size: 8.5pt; color: #6b7782; margin-top: 3pt; font-style: italic; }
"""
html = f'<!doctype html><html lang="ro"><head><meta charset="utf-8"><title>Manual BlueModbus Scanner</title><style>{css}</style></head><body>{body}</body></html>'
open('manual.html', 'w', encoding='utf-8').write(html)
