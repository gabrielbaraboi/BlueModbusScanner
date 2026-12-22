# BlueModbus Scanner

Citește, scrie, caută și decodează Modbus RTU, Modbus TCP și RTU over TCP dintr-un singur program Windows. Are și terminal, parser, convertor HEX și simulator de slave.

**[Descarcă ultima versiune](../../releases/latest)**

- `BlueModbusScanner_Setup_….exe` se instalează doar pentru utilizatorul tău, fără drepturi de administrator.
- `BlueModbusScanner_v…_portabil.zip` pornește direct, fără instalare.
- Manualul PDF e inclus în amândouă.

Merge pe Windows 10 și 11. De la versiunea 1.19.1 programul anunță singur versiunile noi și se poate actualiza din fereastra lui. `actualizare.txt` de la fiecare release e fișierul pe care îl citește pentru asta; nu ai nevoie de el.

Programul nu e semnat digital, deci Windows poate afișa la instalare „Windows protected your PC”: **More info → Run anyway**.

> **Atenție:** unealtă de test și diagnoză, nu produs profesional, fără certificare și fără garanții. Nu o folosi pentru comanda sau monitorizarea permanentă a unei instalații. Verifică adresa și valoarea înainte de orice scriere.

Ce s-a schimbat în fiecare versiune: [CHANGELOG.md](CHANGELOG.md). Autor: Gabriel Baraboi.

## Codul sursă

Program Windows pentru test și diagnoză Modbus (C# 5, WinForms, .NET Framework 4, fără biblioteci externe).

| Folder | Ce conține |
| --- | --- |
| `src/` | codul și `build.bat`, care compilează direct pe Windows, fără Visual Studio |
| `installer/` | scriptul NSIS |
| `test/` | testele automate, câte un fișier pe etapă |
| `manual/` | textul și imaginile manualului; `build.py`, apoi `pdf.js` fac PDF-ul |
| `docs/` | PDF-ul și CITESTE.txt care intră în installer |
| `tools/` | `release.py` face `actualizare.txt`; serverul de test pentru actualizări |

Ce face fiecare fișier: [README_SURSA.txt](README_SURSA.txt). Istoricul versiunilor: [CHANGELOG.md](CHANGELOG.md).

### O versiune nouă

1. Schimbă numărul în `src/Program.cs` și `installer/BlueModbusScanner.nsi` și completează `CHANGELOG.md`: primul rând al versiunii are data, iar liniile cu „- ” apar ca noutăți în fereastra de actualizare.
2. După push: **Actions → Publică versiunea → Run workflow**. GitHub compilează, face installer-ul, zip-ul și `actualizare.txt`, apoi publică release-ul ca **Latest**. Programele instalate îl găsesc în cel mult o zi.

Același lucru, fără publicare: `tools/release.sh` (Linux), cu rezultatul în `out/`.

Fără `actualizare.txt`, sau dacă un fișier e schimbat după ce a fost scris, programul refuză actualizarea.

### Despre istoric

Commit-urile până la 1.19.1 au fost refăcute din arhivele livrate la fiecare versiune, cu data arhivei. Lipsesc sursele pentru 1.0 – 1.2 și 1.3 – 1.5, care nu s-au păstrat separat; 1.13 – 1.15 au apărut doar împreună cu 1.16.
