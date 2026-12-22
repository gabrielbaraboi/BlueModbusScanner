const { chromium } = require('playwright');
(async () => {
  const b = await chromium.launch(); const p = await b.newPage();
  await p.goto('file:///home/claude/manual_pdf/manual.html'); await p.waitForLoadState('networkidle');
  await p.pdf({ path: '/home/claude/manual_pdf/Manual_BlueModbus_Scanner.pdf', format: 'A4', printBackground: true,
    displayHeaderFooter: true, headerTemplate: '<span></span>',
    footerTemplate: '<div style="font-size:8px;color:#888;width:100%;text-align:center;font-family:sans-serif">Manual BlueModbus Scanner · pagina <span class="pageNumber"></span> din <span class="totalPages"></span></div>',
    margin: { top: '16mm', bottom: '18mm', left: '15mm', right: '15mm' } });
  await b.close();
})();
