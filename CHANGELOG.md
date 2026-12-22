# Istoricul versiunilor

## 1.19.2 – 22 decembrie 2026

- Versiune de probă pentru actualizarea din program. Programul funcționează la fel ca 1.19.1.

## 1.19.1 – 22 decembrie 2026

- Actualizările se caută în repo-ul GitHub BlueModbusScanner.
- 1.19.0 căuta la altă adresă, deci nu se poate actualiza singură: 1.19.1 se instalează peste ea.

## 1.19.0 – 22 decembrie 2026

- Programul caută o dată pe zi dacă există o versiune nouă pe GitHub și o anunță în dreapta jos.
- „Instalează și repornește”: descarcă, verifică fișierele, se închide, se actualizează și pornește din nou. Lista și setările rămân.
- Merge și la varianta portabilă.
- Căutare la cerere din „?” (Despre) sau cu Ctrl+K; căutarea zilnică se poate opri din Despre.
- Zip-ul portabil nu mai conține codul sursă.

## 1.18.0 – 22 decembrie 2026

- Schema legăturii: PC, adaptor sau gateway, aparate, cu starea fiecăruia și o concluzie scrisă.
- Pragurile pe grafic: domeniul normal în verde.
- Grafic: scara se reașază lin, capătul liniei pulsează la fiecare valoare, umplere ușoară la o singură serie.
- Trafic și jurnalul Slave colorate: TX cyan, RX verde, erori roșii.
- Harta registrelor la Căutare registre.
- Rezultate grupate la Căutare dispozitive: ID-urile la rând cu același răspuns stau pe un singur rând.
- Biți: cel care tocmai s-a schimbat are chenar.
- Slave: rândurile citite de master clipesc scurt.
- Mai puține zecimale în legenda graficului și în Detalii; tabelul arată valoarea întreagă, ca înainte.
- Tabelele din Registre și Slave umplu lățimea; pictograma Oprește e un pătrat roșu plin.

## 1.17.1 – 22 decembrie 2026

- Linia graficului e rotunjită. Trece prin fiecare valoare citită și nu depășește valorile măsurate.
- Slave: la biți, simularea e doar Fix sau Aleator, cu Min 0 și Max 1.
- Corectat: butoane și liste tăiate la marginea panoului în Grafic, Registre și Parser.
- Corectat: numărul de pe tab-ul Citire / scriere (valori în afara pragurilor) nu se vedea, iar numele tab-ului se muta când apărea.
- Corectat: semnul × dublat pe butonul care golește filtrul.
- Lista de tipuri depinde de zonă: la coil și discrete input doar BOOL, la registre (3x, 4x) fără BOOL.
- Corectat: Căutare dispozitive nu găsea aparatele care răspund mai încet decât timeout-ul. Acum recunoaște răspunsul întârziat, mărește singură timeout-ul și reia.

## 1.17.0 – 22 decembrie 2026

- Puls la schimbare: valoarea schimbată se colorează cyan și se stinge în 0,6 secunde.
- TX / RX lângă starea conexiunii și o bară a ciclului până la următoarea citire.
- Confirmarea scrierii pe rând: verde dacă aparatul a păstrat valoarea, roșu dacă nu.
- Grafic care curge lin cât merge citirea.
- Harta ID-urilor la căutarea de dispozitive.
- Panou de detalii în dreapta tabelului (Ctrl+I).
- Biți: coloană cu pătrățele și nume pentru fiecare bit, salvate în listă.
- Bara de domeniu sub valoare, la rândurile cu praguri.
- Cadrane pe Afișajul mare.
- Rânduri compacte, normale sau aerisite.
- Ctrl+K: caută orice comandă sau registru.
- Animațiile se opresc din meniul Aspect și singure prin Remote Desktop.
- Corectat: bara colorată din stânga rândului putea rămâne după ce valoarea revenea la normal.
- Corectat: la scalare 150 %, lista din Căutare dispozitive ieșea din fereastră.

## 1.16.0 – 22 decembrie 2026

Cuprinde etapele 1.13 – 1.16, livrate împreună.
- De ce nu merge?: cauzele probabile ale unei erori, cu butoane care le verifică.
- Instantaneu: ține minte valorile și arată ce s-a schimbat de atunci.
- Praguri pe rând: ieșirile din domeniu și revenirile intră în Istoric, cu ora.
- Grafic: zoom cu rotița, derulare cu mouse-ul, a doua axă, salvare și copiere ca imagine.
- Evoluție: mini-grafic pe fiecare rând, coloană ascunsă implicit.
- Listă de scrieri: un set de valori pe unul sau mai multe ID-uri, cu verificare și revenire.
- Identificarea aparatului (FC43): producător, model și versiune, la aparatele care știu funcția.
- Asistent de conectare: la prima pornire și din Recente ▾.
- Grupuri pliabile în tabel, după slave ID sau după nume, oprite implicit.
- Corectat: „Duplică pentru alte ID-uri” pierdea domeniul de scalare, zecimalele și intervalul.
- Corectat: un rând cu numele care începe cu # dispărea din listă la repornire.

## 1.12.1 – 21 decembrie 2026

- Corectat: cu opțiunile „⚙ Citire” deschise, un click pe fereastra principală trimitea tot programul în spatele altor ferestre. Acum se închide doar fereastra mică.

## 1.12.0 – 21 decembrie 2026

- „Doar citire”, bifa de lângă filtru: nicio scriere nu pleacă din program, nici din tabel, nici din fereastra Scriere, nici cadre Modbus de scriere din Terminal. Un lacăt se vede pe orice tab.
- „Găsește tipul după valoare…”: scrii ce arată afișajul aparatului, programul arată tipul, ordinea, scala și adresa care se potrivesc.
- „Test de linie…”: sute de citiri una după alta, erori, timpi și cauza probabilă. Se deschide din Trafic și din Statistici pe slave ID.
- F1 deschide manualul la secțiunea tab-ului deschis; Despre rămâne pe „?”.
- Iconița programului e în culorile BlueNote.

## 1.11.0 – 20 decembrie 2026

- Culorile programului urmează cromatica BlueNote: cyan #00b6ed, verde #95c11e, roșu #e30413 și negru.
- Tab-ul ales e cyan cu text negru; numele grupului activ e pe fond negru. Butoanele pline au text negru: „Pornește…” / „Caută…” verde, „Conectează” / „Deschide” cyan.
- Punctele de stare și semnele de pe tab-uri sunt verde / roșu BlueNote; căutarea în curs e cyan.
- Selecția din tabele e cyan deschis; liniile și antetele sunt gri neutru.
- Graficul începe cu seriile cyan, roșu, verde, negru; valorile din legendă sunt negre.
- Textele colorate pe alb (valori, OK, erori) folosesc variante mai închise, ca să rămână citibile.

## 1.10.2 – 20 decembrie 2026

- Tema închisă a fost scoasă: unele părți Windows (bare de derulare, săgețile câmpurilor numerice, bifele) rămâneau albe, iar schimbarea se vedea pe bucăți. Butonul ◐ nu mai există, iar o setare veche „temă închisă” e ignorată.
- Afișajul mare (F11) își păstrează tema lui închisă.
- Restul aspectului din 1.10 rămâne la fel.

## 1.10.1 – 18 decembrie 2026

- Corectat: după tema închisă și înapoi, coloanele Valoare, Brut (hex), Ora și Stare rămâneau cu fundal închis. Acum tot tabelul revine exact cum era.

## 1.10.0 – 18 decembrie 2026 · aspect

- Tabelul: text normal, iar valoarea, brutul și Min / Max cu cifre monospațiu. Valoarea e mai mare și îngroșată, unitatea în gri. Rânduri mai înalte, linii fine, antet plat, selecție albastru deschis.
- Săgeata ▾ a listelor din tabel (Zonă, Tip, Ordine) apare doar pe celula curentă.
- Starea rândului: punct verde / roșu / gri în coloana Stare și bară roșie (gri la pauză) în stânga, în loc de rânduri roz.
- Butoane plate cu chenar subțire; acțiunea principală plină: „Pornește citirea” verde, „Conectează” albastru (și la Terminal, Slave, căutări, logare).
- Bara Citire / scriere împărțită în grupuri: citire | rânduri | listă | import / export.
- Zona de lucru albă, barele de sus și de jos gri.
- Temă închisă pentru tot programul (butonul ◐), ținută minte.
- Scalare Windows 125–150 %: listele, câmpurile și coloanele cresc odată cu textul; se poate opri din Despre.
- Graficul: grilă discretă, legenda în dreapta, linie verticală sub mouse cu punct pe fiecare serie și ora pe axă.

## 1.9.5 – 18 decembrie 2026

- Starea conexiunii din dreapta navigării, mai scurtă și pe mijloc: „● 192.168.5.143:502 · 12 / 12 OK”, „citirea oprită”.
- Pictograma și numele stau la mijlocul tab-ului.
- „?” încape mereu lângă starea conexiunii.

## 1.9.4 – 18 decembrie 2026 · navigarea

- Grup nou UNELTE (Parser, HEX), în dreapta; DIAGNOZĂ = Trafic, Terminal.
- Starea conexiunii principale în capătul navigării, vizibilă pe orice tab; click = Citire / scriere.
- Semne pe tab-uri: erori pe Citire, logare pe Grafic, procent la căutări, Terminal conectat, Slave pornit cu numărul de mastere.
- Grupul tab-ului deschis cu chenar albastru dublu; pictograme pe tab-uri.
- Orice tab (în afară de Citire / scriere) se poate muta într-o fereastră separată; ferestrele se redeschid la pornire.
- „Despre” devine „?” în capătul navigării.

## 1.9.3 – 18 decembrie 2026

- Fiecare grup din navigare într-o casetă cu chenar, cu numele scris închis, nu gri.
- Tab-ul ales: fond albastru închis, text alb, fără îngroșare – vecinii nu se mai mută.

## 1.9.2 – 18 decembrie 2026

- Sus stă mereu conexiunea tab-ului: pe Terminal și Slave bara lor (Mod, IP / COM, Conectează / Pornește slave) urcă în locul celei principale.
- Slave are grupul lui, SIMULARE; Ctrl+Tab merge în ordinea din navigare.
- „Din Conexiune” devine „Din conexiunea principală”.
- Corectat: pornit direct pe Terminal / Slave, navigarea arăta Citire / scriere.

## 1.9.1 – 18 decembrie 2026

- Fără spațiul gol mare de sub bara Conexiune și de deasupra tabelului (barele erau măsurate greșit pe Windows).
- Bara de sus are aceeași înălțime pe toate tab-urile: navigarea și zona de lucru nu se mai mută.

## 1.9.0 – 18 decembrie 2026 · etapa 6 a auditului UX

- Interval de citire pe fiecare rând (ex. contorul o dată pe minut, tensiunile la fiecare ciclu); salvat în .mbl.
- Afișaj mare (F11): 1–12 valori scrise mare, pentru al doilea monitor sau un ecran în tablou; temă închisă, mereu deasupra, ecran complet.
- Tab-urile grupate: LUCRU, CĂUTARE, DIAGNOZĂ.

## 1.8.5 – 18 decembrie 2026 · etapa 5 a auditului UX

- „Scrie mereu cu FC16 / FC15”, pentru aparatele care nu acceptă FC06 / FC05; la excepția 01 mesajul spune s-o bifezi.
- Reîncercări la timeout (0…3), pentru linii RS485 cu zgomot.
- Rezumatul legăturii („● 12 / 12 OK · 38 ms”) și statistici pe fiecare slave ID: cereri, timeout-uri, CRC, excepții, timpi de răspuns.
- Scală pe domeniu: 0…27648 → 0…10 sau 4000;20000;0;100, la citire și la scriere.
- „Recente”: ultimele 8 conexiuni reușite, cu nume.
- Șablonul poate ține minte și conexiunea; la deschidere întreabă dacă o aplică.

## 1.8.4 – 18 decembrie 2026 · etapa 4 a auditului UX

- Pe Terminal, Slave, Parser și HEX bara de sus se strângea pe un rând (înlocuită în 1.9.2).
- Terminal și Slave: buton „Din Conexiune” și aceeași listă de porturi, cu numele adaptorului.
- Coloana Zecimale (auto sau 0…6); valorile aliniate la dreapta.
- Tooltip-uri pe câmpuri și mesaje de validare care spun ce e corect.
- Butonul „Rânduri ▾”, cu „Coloane…”.
- Click pe „ID 3 nu răspunde”: arată doar rândurile lui, reîncearcă acum, pauză; în filtru id:3.
- Opțiunile de citire într-o fereastră mică (⚙ Citire).
- Pictograme Windows pe butoane, aceleași pentru aceleași acțiuni.
- Tabelul din Slave: Modicon, sortare, filtru, Ctrl+Z / Ctrl+Y.

## 1.8.3 – 18 decembrie 2026 · etapa 3 a auditului UX

- Ctrl+S salvează în lista deschisă, „*” în titlu la schimbări; Ctrl+Shift+S = șablon nou.
- Căutare dispozitive: „Folosește și conectează”.
- „+ Adaugă” propune adresa următoare, ține minte tipul și ordinea, are Scală și arată ce se adaugă.
- Enter în IP, Port, COM sau Baud conectează.
- Tabelul gol arată pașii de început.
- Fereastra Scriere citește înapoi și arată ce a rămas în aparat.
- Logarea pornește și citirea; portul COM ocupat în bara de sus se poate elibera la cerere.

## 1.8.2 – 18 decembrie 2026 · etapa 2 a auditului UX

- Bara de stare jos, cu ora și culoare după nivel; „Istoric” cu ultimele 200 de evenimente.
- Starea reală a legăturii: Port deschis / Comunică / niciun răspuns.
- Jurnalul scrierilor (scrieri.log).
- Avertismentele mici apar în bara de jos, nu în ferestre.

## 1.8.1 – 18 decembrie 2026 · etapa 1 a auditului UX

- Lista se salvează singură la 2 secunde după orice schimbare; setările la 30 de secunde.
- Scriere sigură a fișierelor, cu copii de rezervă în %APPDATA%\BlueModbusScanner\Copii de rezervă.
- O listă .mbl deschisă cu dublu-click merge în fereastra existentă; o fereastră în plus își ține setările separat.
- Slave: butoane cu acțiunea scrisă (Înlocuiește / Adaugă / Anulează).
- Avertisment pentru slave ID 0 și 248…255.

## 1.8 – 17 decembrie 2026

- Adresa se poate scrie ca Modicon (40001…) sau ca adresă de PLC (Xinje, Delta, Kinco).
- Scriere direct din tabel, pe unul sau mai multe rânduri; „Comută coil”.
- „Interpretează valoarea citită”: aceiași octeți în toate tipurile și ordinile.
- Ctrl+Z / Ctrl+Y, filtru (Ctrl+F), coloana Unitate și liste de stări.
- Import din Excel / CSV, export pentru SCADA și export al valorilor.
- Valoarea schimbată în galben, Min / Max, ID-urile moarte sărite 10 s, pauză pe rânduri, „Citește o dată” (F6).
- Reconectare automată; lista de porturi cu numele adaptorului.
- Zoom în tabel (Ctrl + rotița); listele .mbl deschise cu dublu-click.

## 1.7 – 17 decembrie 2026 · ergonomie

- Editare pe mai multe rânduri deodată (Slave ID, Zonă, Tip, Ordine, Scală, Grafic).
- Ordinea octeților după tip (AB / BA, ABCD / CDAB / BADC / DCBA, 8 litere la 64 de biți).
- „Duplică pentru alte slave ID-uri” (Ctrl+D), sortare la click pe antet.
- Scurtături: F5, Ctrl+N, Ctrl+S, Ctrl+O, Ctrl+Enter, Delete.
- Fereastra își ține minte poziția, mărimea și ultimul tab.

## 1.6 – 17 decembrie 2026 · Slave (simulator)

- Programul se poate da drept echipament: Modbus TCP, RTU over TCP sau RTU pe COM, pe unul sau mai multe ID-uri.
- Registre din Citire / scriere, din șablon sau de mână; simulare Fix, Rampă, Sinus, Aleator, Contor, Comută.
- Scrierile masterului se văd; defecte simulate (timeout, întârziere, excepții).
- Jurnal cu cererile decodate; funcțiile 01–06, 08, 15, 16, 22, 23.

## 1.5

- „Salvează listă” cere doar un nume: listele devin șabloane în %APPDATA%\BlueModbusScanner\Liste.
- „Deschide listă” arată șabloanele salvate.

## 1.4

- Programul se numește BlueModbus Scanner (BlueModbusScanner.exe).
- „Despre” spune că e o unealtă de test, fără garanții.
- Setările și listele din vechiul Modbus Scanner se preiau singure; installer-ul îl dezinstalează pe cel vechi.

## 1.3

- Installer Windows: meniul Start, scurtătură opțională, dezinstalare din Setări.
- Fereastra Despre (F1); versiunea în titlu.

## 1.2.1

- Coloana Ora înaintea coloanei Stare.
- Lățimile coloanelor țin cont de scalarea Windows și se țin minte; „Potrivește lățimea” și „Lățimi implicite”.

## 1.2

- Copiere din tabel (brut, valoare, rând, tot tabelul); alegerea coloanelor.
- Tab nou: Căutare registre (ce adrese există pe un dispozitiv).
- Tab nou: Convertor HEX.
- „Descoperire” devine „Căutare dispozitive”.

## 1.0 – 1.1

- Prima versiune, ca Modbus Scanner: un program care să înlocuiască CAS Modbus Scanner, cu citire și scriere Modbus RTU și TCP și căutarea dispozitivelor (atunci „Descoperire”). Notele acestor versiuni nu s-au păstrat în program.
