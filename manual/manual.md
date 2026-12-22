# Manual BlueModbus Scanner

<p class="sub">Versiunea 1.19.1 · Gabriel Baraboi · 22 decembrie 2026</p>

BlueModbus Scanner citește, scrie, caută și decodează Modbus RTU, Modbus TCP și RTU over TCP dintr-un singur program Windows și poate simula un echipament slave. Autor: Gabriel Baraboi. Manualul ia fiecare tab pe rând, în ordinea din aplicație.

**Ce e nou în 1.19.** Programul anunță când apare o versiune nouă și se actualizează singur la cererea ta.

**Ce e nou în 1.18.** Schema legăturii, pragurile pe grafic, trafic colorat, harta registrelor, rezultate grupate la căutare, biți care arată că s-au schimbat și scara graficului care se reașază lin.

**Ce e nou în 1.17.** Valorile care se schimbă pulsează, rândul confirmă scrierea, TX / RX lângă starea conexiunii, bara ciclului, grafic care curge lin, harta ID-urilor la căutare, panou de detalii, biții cu nume, bara de domeniu, cadrane pe afișajul mare, rânduri compacte sau aerisite și Ctrl+K pentru orice comandă.

**Ce e nou în 1.13 – 1.16.** „De ce nu merge?”, instantaneu și comparație, praguri pe rând, zoom și a doua axă pe grafic, graficul ca imagine, mini-grafic în tabel, listă de scrieri, identificarea aparatului, asistent de conectare și grupuri pliabile.

**Ce e nou în 1.12.** Modul „Doar citire”, căutarea tipului după valoarea de pe aparat, testul de linie, F1 deschide manualul la secțiunea potrivită, iconița în culorile BlueNote.

**Ce e nou în 1.11.** Culorile programului sunt cele din cromatica BlueNote: cyan, verde, roșu și negru.

**Ce e nou în 1.10.** Aspect nou: tabel mai curat (text normal, valoarea mai mare, stare cu bară și punct colorat în loc de rânduri roz), butoane plate cu acțiunea principală plină, zona de lucru albă, imagine corectă la scalare 125–150 %, grafic cu legenda în dreapta și linie care urmează mouse-ul.

**Ce e nou în 1.9.** Interval de citire pe fiecare rând, afișaj mare pentru valori, tab-uri grupate pe LUCRU / CĂUTARE / DIAGNOZĂ / SIMULARE / UNELTE, cu pictograme, semne de activitate și starea conexiunii principale, tab-uri în fereastră separată, sus mereu conexiunea tab-ului deschis. Din 1.8.1–1.8.5: salvare automată cu copii de rezervă, bara de jos cu istoric, Ctrl+S pe lista curentă, propuneri în Adaugă, coloana Zecimale, scală pe domeniu (0…27648 → 0…10), reîncercări, statistici pe slave ID, conexiuni recente și conexiunea salvată în listă. Fiecare e descrisă la locul ei mai jos.

<div class="warn"><b>Atenție:</b> BlueModbus Scanner e o unealtă de test și diagnoză pentru uz intern, nu un produs profesional. Nu e certificată și nu are garanții. Nu o folosi pentru comanda sau monitorizarea permanentă a unei instalații. Verifică adresa și valoarea înainte de orice scriere: registrele se modifică direct în echipament.</div>

## 1. Instalare și pornire

Merge pe Windows 10 și 11 cu .NET Framework 4, care e inclus în Windows.

**Cu installer (recomandat).** Rulează `BlueModbusScanner_Setup_1.19.1.exe` → **Înainte** → bifezi dacă vrei scurtătură pe desktop → **Instalează**. Programul se instalează doar pentru utilizatorul tău, în `%LOCALAPPDATA%\Programs\BlueModbus Scanner`, deci nu cere drepturi de administrator. Apare în meniul Start (împreună cu manualul) și în **Setări → Aplicații → Aplicații instalate**, de unde îl poți dezinstala. Pentru o versiune nouă rulezi installer-ul nou peste cel vechi: setările și listele rămân. Installer-ul asociază și fișierele `.mbl`: dublu-click pe o listă primită de la un coleg o deschide direct în program. O listă `.mbl` sau un tabel `.csv` se poate și trage cu mouse-ul peste fereastră.

Programul se numea înainte „Modbus Scanner”. Dacă ai instalat versiunea 1.3, installer-ul nou o dezinstalează singur, iar la prima pornire programul preia setările și listele vechi.

**Fără instalare.** Din zip-ul portabil pornești direct `BlueModbusScanner.exe`. Înainte să dezarhivezi: click dreapta pe zip → **Properties** → bifează **Unblock** → OK.

**Actualizări.** Programul caută singur, o dată pe zi, dacă a apărut o versiune nouă pe GitHub. Când există, în dreapta jos apare **Versiune nouă: …**. Click pe el arată ce s-a schimbat și butonul **Instalează și repornește**: programul descarcă fișierele, verifică dacă au ajuns întregi, se închide, se actualizează și pornește din nou. Lista și setările rămân. Citirea, logarea, Slave-ul și Terminalul se opresc la repornire, deci nu actualiza în mijlocul unei măsurători. **Sari peste versiunea asta** ascunde anunțul până la următoarea.

![Fereastra de actualizare și anunțul din dreapta jos](n32_actualizare.png)

Căutarea se poate face oricând din **?** (Despre) → **Actualizări…** sau cu Ctrl+K. Tot în Despre o poți opri pe cea zilnică: atunci programul nu mai iese pe internet decât când apeși tu. Fără internet nu apare niciun mesaj, iar programul merge la fel. Merge și la varianta portabilă, dacă folderul ei se poate modifica. Prima versiune care se poate actualiza singură e 1.19.1: de la una mai veche o instalezi ca până acum.

**Dacă Windows blochează programul.** La „Windows protected your PC” (SmartScreen) apeși **More info → Run anyway**. La **„Smart App Control blocked an app”** nu există buton de ocolire, pentru că programul nu e semnat digital: fie oprești Smart App Control (Windows Security → App & browser control), fie rulezi pe un PC unde e oprit.

Setările (conexiunea, opțiunile din fiecare tab, poziția și mărimea ferestrei, ultimul tab deschis) și lista de registre se salvează singure în `%APPDATA%\BlueModbusScanner`: lista la 2 secunde după orice schimbare, setările la cel mult 30 de secunde și la închidere. Dacă PC-ul se oprește brusc, pierzi cel mult ultimele secunde. Fișierele se scriu întâi într-o copie temporară, deci nu rămân pe jumătate scrise, iar versiunea anterioară ajunge în `%APPDATA%\BlueModbusScanner\Copii de rezervă`. Dacă un fișier de setări sau o listă se strică, programul pornește din copia de rezervă.

**Mai multe ferestre.** Dublu-click pe o listă `.mbl` când programul e deja deschis o trimite în fereastra existentă, nu deschide alta. Pornit din nou din meniul Start, programul deschide o fereastră în plus (de exemplu pentru încă un COM); aceasta își ține setările și lista separat (`setari_2.txt`, `lista_curenta_2.mbl`), ca să nu le suprascrie pe ale primei ferestre.

**Asistentul de conectare.** Apare singur la prima pornire și te duce în patru pași de la fire la prima valoare: cum e legat aparatul, unde îl caut, ce am găsit, primul registru. Pe RS485 încearcă singur cele mai întâlnite viteze și parități. La ultimul pas scrii adresa din manual și, dacă vrei, ce arată aparatul acum: programul află singur tipul și corectează o adresă decalată cu 1. Îl deschizi oricând din **Recente ▾** sau din lista goală.

![Asistentul de conectare: aparatele găsite](n22_asistent.png)

**Caută o comandă (Ctrl+K).** Scrii ce vrei să faci, de exemplu „export”, „prag” sau „citește o dată”, și apeși Enter. Merge fără diacritice și găsește și registrele din listă, după nume, ID sau adresă. Comenzile care nu se pot folosi acum sunt gri și spun de ce.

![Ctrl+K: comenzile găsite pentru „export”](n25_comenzi.png)

**Navigarea.** Sub bara de sus, tab-urile sunt grupate după ce faci: **LUCRU** (Citire / scriere, Grafic și logare), **CĂUTARE** (Dispozitive, Registre), **DIAGNOZĂ** (Trafic, Terminal), **SIMULARE** (Slave) și, în dreapta, **UNELTE** (Parser, HEX), care nu comunică. Fiecare grup e într-o casetă cu chenar, cu numele lui în stânga; grupul tab-ului deschis are chenarul cyan și numele pe fond negru, iar tab-ul deschis are fond cyan și text negru. Fiecare tab are pictograma lui. Ctrl+Tab și Ctrl+Shift+Tab trec de la un tab la altul în ordinea din navigare. Bara de sus și navigarea au aceeași înălțime și poziție pe toate tab-urile, deci zona de lucru nu se mută când schimbi tab-ul.

![Navigarea: grupurile în casete, UNELTE, starea conexiunii și „?” în dreapta](n01_navigare.png)

**Ce merge în fundal.** Pe tab-uri apar semne, ca să vezi ce rulează fără să intri pe ele:

| Tab | Semn | Ce înseamnă |
| --- | --- | --- |
| Citire / scriere | număr pe roșu | câte rânduri nu răspund, cât merge citirea |
| Grafic și logare | punct roșu | logarea în fișier merge |
| Dispozitive, Registre | procent portocaliu | căutarea e în curs |
| Terminal | punct verde | Terminalul e conectat |
| Slave | punct verde sau număr | simulatorul e pornit; numărul = câte mastere sunt conectate |
| orice tab | ↗ | tab-ul e într-o fereastră separată |

Ținând mouse-ul pe tab vezi și explicația. Semnele au loc rezervat, deci tab-urile nu se mută când apar.

![Semnele de pe tab-uri: 2 rânduri nu răspund, căutare dispozitive la 62 %, Slave pornit](n12_nav_semne.png)

**Starea conexiunii principale** stă în capătul din dreapta al navigării, de exemplu „● 192.168.5.143:502 · 12 / 12 OK · 38 ms”. Când citirea e oprită scrie „○ 192.168.5.143:502 · citirea oprită”. Se vede pe orice tab, și pe Terminal și Slave, unde sus e bara lor; culoarea e verde când toate rândurile răspund, portocaliu când doar unele. Click pe ea te duce la Citire / scriere.

**Tab în fereastră separată.** Click dreapta pe un tab → **Deschide „Trafic” în fereastră separată**: tab-ul se mută într-o fereastră a lui, pe care o poți pune pe al doilea monitor, iar în fereastra principală rămâne un mesaj cu **Arată fereastra** și **Adu înapoi aici**. Merge cu orice tab în afară de Citire / scriere. La Terminal și Slave, bara lor de conexiune pleacă împreună cu tab-ul. Când închizi fereastra, tab-ul revine la locul lui. Ferestrele separate și locul lor se țin minte: la următoarea pornire se redeschid singure (pe ecran, chiar dacă monitorul de atunci nu mai e conectat).

**Bara de jos și Istoricul.** Mesajele programului (conectat, scris, ID care nu răspunde, listă salvată) apar în bara de jos a ferestrei, cu ora și culoare: verde OK, cyan închis informație, portocaliu atenție, roșu eroare. Un mesaj important nu dispare sub altele: **Istoric ▾** din dreapta jos ține ultimele 200 de evenimente din sesiune, iar **Toate evenimentele…** le arată într-o fereastră din care le poți copia. Click pe mesaj îl marchează ca văzut. Tot de acolo deschizi **Jurnalul scrierilor** (`scrieri.log`): fiecare scriere trimisă în aparat, cu ora, conexiunea, slave-ul, adresa, valoarea și rezultatul.

![Bara de jos: un avertisment rămâne vizibil, cu ora la care a apărut](n10_bara_jos.png)

![Istoric: evenimentele sesiunii, cu jurnalul scrierilor la un click](n02_istoric.png)

Dacă programul dă o eroare, afișează un mesaj și scrie detaliile în `BlueModbusScanner_eroare.txt`, lângă exe sau în `%TEMP%`. Trimite fișierul acela, nu o captură a mesajului: conține linia exactă unde a apărut problema.

**Scalarea Windows (125 %, 150 %).** Pe laptopuri cu text mărit din Windows, listele, câmpurile și coloanele cresc odată cu textul, ca nimic să nu se taie. Dacă ceva arată ciudat, debifează în **Despre** opțiunea „Mărește listele și câmpurile odată cu scalarea Windows” și repornește programul: Windows îl mărește atunci singur (imaginea e puțin mai neclară).

**Ajutor (F1).** Tasta F1 deschide manualul la secțiunea tab-ului deschis, în Edge sau Chrome. Dacă niciunul nu e instalat, manualul se deschide în cititorul de PDF, iar bara de jos îți spune pagina.

**Despre.** Butonul **?** din capătul din dreapta al navigării arată versiunea și autorul, deschide manualul PDF instalat cu programul și folderul cu setări.

Codul sursă are și un `build.bat`, care compilează programul direct pe PC cu compilatorul din Windows. De la 1.19 nu mai e în zip-ul portabil, ci separat.

## 2. Bara Conexiune

Sus stă mereu conexiunea pe care o folosește tab-ul deschis. Pe Citire / scriere, Grafic, Dispozitive, Registre, Trafic, Parser și HEX e bara **Conexiune** de mai jos, conexiunea principală. Pe Terminal și Slave, în locul ei apare conexiunea lor (secțiunile 8 și 9).

![Bara Conexiune pe Modbus RTU (COM)](w00_conexiune.png)

| Câmp | Ce alegi | Observații |
| --- | --- | --- |
| Tip | Modbus RTU (COM), Modbus TCP, RTU over TCP | RTU over TCP = gateway serial–Ethernet care trimite cadre RTU brute (cu CRC) pe TCP |
| Port, Baud, Paritate, Date, Stop | doar la RTU | lângă COM apare numele adaptorului (ex. „COM5 – USB-SERIAL CH340”); un adaptor abia conectat la USB se alege singur; ⟳ reîncarcă lista; implicit 19200 8E1 |
| IP, Port | doar la TCP și RTU over TCP | Modbus TCP folosește de obicei portul 502 |
| Timeout ms | cât așteaptă un răspuns | 1000 ms e un punct bun de plecare; pe RS485 lent crește-l |
| Pauză ms | pauza minimă între două cereri RTU | mărește-o dacă unele dispozitive răspund intermitent |

Apasă **Conectează** sau Enter în câmpul IP, Port, COM sau Baud. Dacă portul COM e ocupat de alt program (alt SCADA, Terminalul din aplicație), mesajul o spune direct.

**Starea legăturii.** Sub bară vezi ce se întâmplă de fapt, nu doar că portul e deschis:

- **○ Port deschis** (gri): conexiunea e deschisă, dar încă n-a venit niciun răspuns;
- **● Comunică** (verde): aparatul răspunde;
- **⚠ niciun răspuns** (portocaliu): portul e deschis, dar nimic nu răspunde; verifică slave ID-ul, baud-ul, paritatea și firele A / B (la TCP IP-ul și portul).

Lângă ea, cât timp merge citirea, apare un rezumat: câte rânduri active s-au citit bine și timpul mediu de răspuns (ex. „● 2 / 3 OK · 11 ms”). Click pe el deschide statisticile pe slave ID (vezi secțiunea 3).

![Bara Conexiune cu Recente ▾, starea „Comunică” și rezumatul legăturii](n09_stare.png)

**Recente ▾.** Ultimele conexiuni reușite (COM cu baud și paritate, sau IP:port) se țin minte. Alegi una și setările se pun în bară; din submeniu o poți **Denumi** („Tablou TG1”) sau **Scoate din listă**.

**Pe Terminal și Slave** bara de sus arată conexiunea lor (titlul ei spune a cui e: „Terminal”, „Slave”). Conexiunea principală rămâne deschisă și citirea continuă; o vezi din nou pe orice alt tab.

**Reconectare automată.** Dacă adaptorul USB e scos, cablul de rețea cade sau echipamentul repornește, eticheta devine portocalie („⚠ COM5 s-a deconectat – reîncerc automat…”), iar citirea continuă singură când legătura revine. Nu trebuie să apeși Deconectează / Conectează.

Toate adresele din aplicație sunt **0-based**, adică exact numărul trimis în cadrul Modbus. Unde contează, apare și notația clasică (40001, 30001 etc.).

## 3. Citire / scriere

Aici ții lista de registre pe care le citești ciclic. Fiecare rând arată valoarea decodată, unitatea, octeții bruți în HEX, starea și ora ultimei citiri.

**Lista goală.** Când nu ai niciun registru, în locul tabelului apar cele patru moduri de a începe: **+ Adaugă registre…**, **Deschide un șablon ▾**, **Lipește din Excel (Ctrl+V)** și **Caută dispozitive**.

![Lista goală: de unde pornești](n07_gol.png)

![Citire / scriere: un analizor de rețea citit pe Modbus TCP](w01_citire.png)

Bara are două rânduri: sus acțiunile, grupate și despărțite prin linii subțiri (citire | rânduri | listă | import / export), jos filtrul și butonul **⚙ Citire ▾** cu opțiunile de citire (rezumate lângă el, ex. „grupat, max 100 reg, gol ≤ 10 · reîncearcă o dată”). Ținând mouse-ul pe un buton sau pe un antet de coloană vezi ce face. **Rânduri ▾** are aceleași comenzi ca click dreapta pe rânduri, pentru cine nu le găsește acolo. Butonul acțiunii principale e plin: **Pornește citirea** verde, **Conectează** cyan, amândouă cu text negru (când citirea merge sau ești conectat, devine buton obișnuit). Coloana Modicon stă lângă Adresă, Unitate (în gri) lângă Valoare, care e scrisă mai mare și îngroșat. Valoarea care tocmai s-a schimbat pulsează cyan. Starea fiecărui rând se vede discret: punct verde în coloana Stare când răspunde, iar rândurile cu eroare au o bară roșie în stânga și punct roșu (pe pauză: bară și punct gri, text gri). Săgeata ▾ a listelor din tabel (Zonă, Tip, Ordine) apare doar pe celula pe care lucrezi.

![Citire / scriere: „Oprește citirea” (citirea merge), grupurile de butoane, un rând care răspunde și două cu bară roșie (ID 9 nu răspunde)](n13_tabel.png)

**Adăugare.** Butonul **+ Adaugă…** (Ctrl+N) cere slave ID, zonă, adresa de start, câte elemente, tipul de date, ordinea octeților, scala, unitatea și un nume opțional. Lista de ordini se schimbă după tip (vezi tabelul de mai jos). La tipurile pe 32/64 biți adresele cresc din 2 în 2 sau din 4 în 4.

Cu un rând selectat, fereastra propune același slave, zonă, tip, ordine și scală, la adresa imediat de după el (după un FLOAT32 la 3000 → 3002). Fără selecție pornește cu ce ai folosit ultima dată și de la adresa de după ultima adăugare. Jos vezi exact ce se adaugă, de exemplu „4 × FLOAT32 CDAB pe ID 4 → 4x HR 3002…3009 (8 registre) · Modicon 43003…43010”.

![Fereastra Adaugă: rezumatul de jos arată adresele și Modicon înainte să apeși Adaugă](n04_adauga.png)

**Adresa, în trei feluri.** Scrii adresa cum o ai în documentație; celelalte câmpuri se completează singure:

- **0-based** (zecimal sau hex, 0xA080) – exact numărul din cadrul Modbus;
- **Modicon** din manualul aparatului: 40001 = HR 0, 43010 = HR 3009, 30001 = IR 0, 00001 = coil 0, 10001 = DI 0; zona se alege din prima cifră;
- **adresa din PLC**: alegi modelul (Xinje XD5 / XDM / XL5, Xinje XDH, Xinje XD1 / XD3, Xinje XC, Delta DVP, Kinco K5) și scrii HD0, D100, X10, M5, VW100… La Xinje, X și Y sunt în octal (X7 → X10). Când folosești adresa de PLC la un tip pe 32 de biți, ordinea trece pe cea a PLC-ului (Xinje / Delta: CDAB).

![HD100 la Xinje XD5 = HR 41188 (0xA0E4); ordinea trece singură pe CDAB](w14_adauga_plc.png)

Aceleași câmpuri apar și în fereastra de scriere. În tabel, coloana **Modicon** se poate edita (scrii 43010 și rândul trece pe HR 3009), iar coloana **Adresă PLC** (ascunsă implicit) arată și primește adrese de PLC pentru modelul ales din click dreapta pe antet → **Model PLC**.

**Editare direct în tabel.** Numele, slave-ul, zona, adresa, tipul, ordinea și scala se schimbă în celulă. Bifa **Grafic** trimite registrul în tab-ul Grafic și logare. Ținând mouse-ul pe o adresă vezi și numărul Modicon (ex. 43010) și adresa în hex.

| Coloană | Ce înseamnă |
| --- | --- |
| Zonă | 4x HR (holding), 3x IR (input), 0x Coil, 1x DI (discrete input) |
| Modicon | adresa în notația clasică (43010 = HR 3009); se poate edita |
| Adresă PLC | adresa în PLC-ul ales (HD0, D100, X10); ascunsă implicit, se arată din click dreapta pe antet |
| Tip | INT16, UINT16, HEX16, BIN16, INT32, UINT32, FLOAT32, INT64, UINT64, FLOAT64; BOOL la coils și DI |
| Ordine | depinde de tip. **16 biți:** AB (normal) sau BA (octeți inversați). **32 biți:** ABCD = cuvântul high primul; CDAB = cuvântul low primul (Xinje, Delta); BADC = octeți inversați; DCBA = tot inversat. **64 biți:** aceleași patru, scrise pe 8 litere (ABCDEFGH, GHEFCDAB, BADCFEHG, HGFEDCBA). La coils și DI nu există ordine („—”) |
| Scală | valoarea afișată = brut × scală; ex. 0.1 pentru o temperatură ×10 (se poate scrie și „/10”); sau un domeniu, vezi mai jos |
| Zecimale | câte zecimale arată Valoare / Min / Max: auto (după tip) sau 0…6 |
| Interval | cât de des se citește rândul: auto (la fiecare ciclu) sau ex. 10 s, 1 min; ascunsă implicit, vezi „Interval de citire pe rând” |
| Valoare | valoarea citită; scrii aici ca să trimiți o valoare nouă (vezi „Scriere din tabel”); numerele sunt aliniate la dreapta |
| Unitate | V, A, kWh, °C… apare în grafic, în logare și la export; sau o listă de stări, vezi mai jos |
| Min / Max | cea mai mică și cea mai mare valoare de la pornire (ascunse implicit; click dreapta pe rând → Resetează min / max) |
| Brut (hex) | registrele exact cum au venit, înainte de orice conversie |
| Stare | OK, timeout, excepție Modbus (ex. „Excepție 02: adresă ilegală”), cu punct verde / roșu / gri; rândurile cu eroare au și o bară roșie în stânga |

Dacă schimbi tipul unui registru, ordinea se păstrează ca sens: un FLOAT32 CDAB trecut pe INT16 devine AB, un DCBA devine BA.

**Scală pe domeniu.** Pentru intrări analogice scrii în Scală domeniul brut și domeniul real: `0…27648 → 0…10` (un traductor 0–10 bar pe un modul Siemens) sau `4000;20000;0;100` (4–20 mA citit ca 4000–20000, afișat 0–100 %). Valoarea afișată se calculează liniar, iar la scriere valoarea se transformă invers și se rotunjește la întreg. Un factor simplu (0.1, /10) merge ca înainte.

**Zecimale.** Implicit numărul apare cu câte zecimale are (230.4318). Pune 1 sau 2 în coloana Zecimale ca să-l vezi ca pe display-ul aparatului (230.43). Se aplică și la Min / Max și la afișajul mare; copierea valorii și logarea CSV păstrează valoarea completă.

**Interval de citire pe rând.** Un contor de energie nu trebuie citit la fiecare secundă, ca tensiunile. Selectezi rândurile, click dreapta → **Setează → Interval de citire…** și scrii `10 s`, `1 min` sau `500 ms` (un număr fără unitate înseamnă secunde; `auto` sau 0 = la fiecare ciclu). Coloana **Interval** apare singură; o poți ascunde sau arăta și din **Rânduri ▾ → Coloane…**. Rândurile lente se citesc doar când le vine rândul, deci ciclul pentru celelalte e mai scurt. La pornirea citirii și la ⟳ O dată (F6) se citesc toate, indiferent de interval. Intervalul se salvează în listă (`.mbl`).

**Unitate și stări.** În coloana Unitate scrii unitatea (V, A, kWh). Pentru registre de stare scrii lista de stări, de exemplu `0=Oprit, 1=Pornit, 2=Avarie`: lângă valoare apare eticheta, „1 (Pornit)”. Merge și la coils.

**Lucrul pe mai multe rânduri.** Selectezi rândurile cu Ctrl / Shift (sau Ctrl+A) și schimbi o celulă în coloanele Slave, Zonă, Tip, Ordine, Scală, Zecimale, Interval, Unitate sau Grafic pe oricare dintre ele: valoarea nouă se aplică la toate cele selectate. La text (Slave, Scală, Unitate) apeși F2 sau începi să scrii; la listele derulante și la bifă merge și cu mouse-ul. Același lucru îl găsești în click dreapta → **Setează pe cele N rânduri selectate**: Slave ID, Zonă, Tip de date, Ordine octeți, Scală, Unitate, Pune / Scoate de pe grafic și Nume cu prefix (ex. „TG1 ” în fața tuturor numelor). Dacă o valoare nu se potrivește unui rând (un tip de registru pe un coil), rândul acela e sărit, iar bara de jos spune câte s-au schimbat.

![Click dreapta pe 4 rânduri selectate → Setează → Ordine octeți](w12_selectie.png)

**Bifa Grafic pentru toate.** Click pe antetul **Grafic** bifează toate rândurile (cu filtru: doar pe cele afișate); încă un click le debifează. Antetul arată starea: ☑ toate, ☐ niciunul, ◪ doar unele. Tasta Space pe coloana Grafic bifează / debifează rândurile selectate.

**Duplică pentru alte slave ID-uri.** Ai lista pentru un analizor și mai sunt 9 identice pe aceeași linie RS485? Selectezi rândurile, click dreapta → **Duplică pentru alte slave ID-uri…** (Ctrl+D), scrii `2-10` și primești câte o copie pentru fiecare ID, cu „(ID n)” la nume. **Decalaj adresă / copie** e pentru cazul invers, aceleași date la adrese diferite (ex. 10 circuite la câte 20 de registre distanță pe același slave).

![Duplică rândurile selectate pe ID-urile 2, 3 și 4](w13_duplica.png)

**Sortare.** Click pe antetul Nume, Slave, Zonă, Adresă, Modicon, Tip, Ordine, Scală, Unitate sau Stare sortează lista; al doilea click inversează. Numele se sortează natural („Curent L2” înainte de „Curent L10”), iar Stare pune erorile primele.

**Filtru.** În caseta 🔍 (Ctrl+F) scrii ce cauți: o parte din nume, adresa, Modicon (43028), `id5` sau `id:5`, tipul, unitatea sau textul din Stare. Mai multe cuvinte trebuie să apară toate. **doar cu erori** arată numai rândurile cu timeout sau excepție. Bara de jos spune câte rânduri se văd; Esc sau ✕ golește filtrul. Citirea continuă pentru toată lista, filtrul doar ascunde rânduri. Copierea tabelului, bifa Grafic din antet și exportul lucrează pe rândurile afișate.

**Anulează / Refă.** Ctrl+Z anulează ultima schimbare din listă (ștergere, editare, sortare, import, deschiderea unui șablon), Ctrl+Y o reface. Ultimele 100 de pași se țin minte. Primele două rânduri din click dreapta arată ce se anulează.

| Tastă | Ce face |
| --- | --- |
| F5 | pornește / oprește citirea |
| F6 | citește lista o dată (fără citire continuă) |
| Ctrl+F | filtru |
| Ctrl+Z / Ctrl+Y | anulează / refă |
| Ctrl+V | lipește registre din Excel (în tabel) |
| Ctrl + rotița, Ctrl+plus / minus / 0 | mărește / micșorează textul din tabel |
| Ctrl+N sau Insert | Adaugă registre |
| Ctrl+D | duplică rândurile selectate pentru alte ID-uri |
| Ctrl+A | selectează toate rândurile |
| F2 | editează celula (pe toate rândurile selectate) |
| Space (pe Grafic) | bifează / debifează rândurile selectate |
| Ctrl+Enter | Scriere în registrul selectat |
| Delete | șterge rândurile selectate |
| Ctrl+S | salvează lista în fișierul ei (șablonul deschis) |
| Ctrl+Shift+S | salvează ca șablon nou |
| Ctrl+O | deschide o listă (șablon) |
| F11 | afișaj mare pentru rândurile selectate |
| Ctrl+K | caută orice comandă sau registru |
| Ctrl+I | panoul de detalii |
| Enter (în bara Conexiune) | conectează |
| Ctrl+Tab / Ctrl+Shift+Tab | tab-ul următor / anterior, în ordinea din navigare |
| F1 | manualul, la secțiunea tab-ului deschis |

**Citirea ciclică.** **▶ Pornește citirea** citește toată lista la intervalul ales (implicit 1000 ms). **⟳ O dată** (F6) citește lista o singură dată, fără citire continuă. Cu **Grupează citirile** bifat, registrele apropiate de pe același slave se citesc într-o singură cerere (max. registre pe cerere și câte adrese goale se pot sări sunt reglabile). Dacă un bloc dă „adresă ilegală”, registrele lui se citesc automat separat, ca să nu pice tot blocul din cauza unei adrese.

**Opțiuni de citire (⚙ Citire ▾).** Butonul deschide o fereastră mică, care rămâne deschisă cât lucrezi:

- **Grupează citirile**, cu max registre pe cerere și câte adrese goale se pot sări într-un bloc;
- **Sari peste ID-urile care nu răspund** (vezi mai jos);
- **Reîncercări la timeout**: de câte ori se repetă o cerere fără răspuns înainte să fie trecută ca eroare (0 = deloc); util pe linii RS485 cu zgomot;
- **Scrie mereu cu FC16 / FC15**, și pentru un singur registru sau coil, pentru aparatele care nu acceptă FC06 / FC05. Dacă o scriere primește „Excepție 01: funcție ilegală”, mesajul îți spune să bifezi opțiunea.

![⚙ Citire: grupare, ID-uri sărite, reîncercări și scrierea cu FC16](n05_optiuni.png)

**Ce se mișcă pe ecran.** Mișcarea arată mereu ceva:

- valoarea care s-a schimbat pulsează cyan și se stinge în 0,6 secunde;
- **TX / RX**, lângă starea conexiunii, clipesc la fiecare cadru trimis sau primit; RX roșu înseamnă răspuns stricat, iar TX fără RX înseamnă că nu răspunde nimeni;
- linia subțire de sub butoane se umple până la următoarea citire (la intervale de cel puțin o secundă).

Animațiile se opresc din click dreapta → **Aspect → Animații** și singure prin Remote Desktop. Atunci valoarea schimbată rămâne galbenă 1,5 secunde, ca înainte.

**De ce nu merge?** Când un rând dă eroare sau conectarea eșuează, lângă opțiunile de citire apare butonul **De ce nu merge?** (la fel click dreapta pe rând sau dublu-click pe Stare). Fereastra arată cauzele probabile, cea mai probabilă prima, în funcție de eroare și de ce răspunde în jur: dacă alte ID-uri merg, nu te trimite să verifici paritatea. Multe cauze au un buton care le verifică sau le rezolvă: mărește timeout-ul, caută setările, măsoară linia, încearcă adresele vecine și cealaltă zonă (3x / 4x).

![De ce nu merge? Cauza probabilă și adresele încercate](n20_dece.png)

**ID-uri care nu răspund.** Cu **Sari peste ID-urile care nu răspund** bifat, un slave care dă timeout de două ori la rând e sărit 10 secunde, apoi se reîncearcă. Așa un aparat oprit nu mai încetinește citirea celorlalte: rândurile lui arată „Nu răspunde – reîncerc la …”, iar sub tabel apare „⚠ ID 3 nu răspunde”. Click pe text deschide un meniu: **Arată doar rândurile ID 3**, **Reîncearcă acum** sau **Pune ID 3 pe pauză**.

**Statistici pe slave ID.** Click pe rezumatul legăturii de sub bara Conexiune (ex. „● 2 / 3 OK · 11 ms”) deschide statisticile citirii ciclice pentru fiecare ID: cereri, OK, timeout-uri și procentul lor, erori CRC, excepții, reîncercări, timpul mediu și maxim de răspuns, ultimul răspuns bun și ultima eroare. Un ID cu multe timeout-uri sau CRC arată unde e problema (cablu, terminator, adresă), nu toată linia. **Resetează** pune contoarele pe zero; **Copiază** le pune în clipboard pentru raport.

![Statistici pe slave ID: ID 7 nu a răspuns niciodată, ID 1 și 2 merg](n03_statistici.png)

**Afișaj mare.** Selectezi 1–12 rânduri și apeși F11 (sau click dreapta → **Afișaj mare (rândurile selectate)…**). Se deschide o fereastră separată cu valorile scrise mare, câte o casetă pe rând, cu nume și unitate: o poți pune pe al doilea monitor sau pe un ecran din tablou și o citești de la câțiva metri. Caseta unui rând cu eroare e roșie și spune de ce; o valoare veche (citirea s-a oprit) apare cu „citit la …”. Click dreapta pe fereastră: **Temă închisă** (pentru ecrane în hală), **Mereu deasupra**, **Ecran complet** (F11 sau dublu-click), **Adaugă rândurile selectate**, **Scoate valoarea aceasta** și **Închide** (Esc). Fereastra își ține minte locul, tema și opțiunile.

**Cadrane.** În Afișaj mare, click dreapta → **Cadrane**: rândurile cu praguri sau cu scală pe domeniu devin cadrane, cu domeniul normal în verde. Restul rămân cu cifre.

![Afișaj mare cu cadrane](n26_cadrane.png)

![Afișaj mare: șase valori, o stare din listă și un aparat care nu răspunde](n06_afisaj.png)

**Pauză și citire la cerere.** Click dreapta → **Pune pe pauză citirea**: rândurile rămân în listă, gri, dar nu se mai citesc (util când un registru dă eroare și vrei să-l păstrezi). **Reia citirea** le pornește iar. **Citește acum rândurile selectate** le citește imediat, chiar dacă citirea e oprită sau sunt pe pauză.

**Valoarea în detaliu.** Ținând mouse-ul pe valoare vezi biții (15…0 și care sunt pe 1), octeții în hex și cât a durat cererea.

**Praguri.** Click dreapta → **Setează → Praguri…** sau coloana **Praguri** (click dreapta pe antet): scrii domeniul normal, `210…240`, `min 210` sau `max 50`. Când valoarea iese din el, rândul se colorează portocaliu, tab-ul primește un semn cu numărul de depășiri, iar ieșirea și revenirea intră în Istoric, cu ora. Istoricul ține doar sesiunea curentă, iar programul nu trimite notificări: e o unealtă de urmărit, nu un sistem de alarmare.

**Bara de domeniu.** La rândurile cu praguri, sub valoare apare o linie: verde e domeniul normal, portocaliu ce e în afara lui, iar semnul negru arată unde e valoarea. La „max 50” linia pornește de la 0; la „min 210” nu apare, fiindcă nu există un capăt de sus. Se ascunde din **Aspect**.

**Instantaneu.** Butonul **Instantaneu** ține minte valorile de acum. Coloana **Față de instantaneu** arată apoi ce s-a schimbat: „era 50 (−5)”. Din același buton alegi **Arată doar ce s-a schimbat** și ignori schimbările mici (0,5 %, 2 %, 10 %). Așa afli ce registru corespunde unui parametru: faci instantaneul, modifici parametrul pe aparat, te uiți ce a rămas în listă.

![Instantaneu: ce s-a schimbat de la instantaneu, plus praguri pe tensiune și curent](n19_instantaneu.png)

**Grupuri.** **Rânduri ▾ → Grupează tabelul** împarte lista după slave ID sau după un nume dat de tine (TG1, Chiller 2), pus din **Setează → Grup…**. Click pe capul grupului îl strânge sau îl desface; tot acolo vezi câte erori și depășiri are. Rândurile dintr-un grup strâns se citesc, se loghează și se exportă ca înainte, iar filtrul le găsește și acolo. Gruparea schimbă doar afișarea.

![Tabel grupat, cu mini-grafic și praguri; grupul Pompe e strâns](n23_grupuri.png)

**Evoluție.** Coloana **Evoluție** (click dreapta pe antet) desenează ultimele 60 de valori ale fiecărui rând.

**Panoul de detalii.** Butonul **Detalii** (Ctrl+I) deschide în dreapta un panou pentru rândul ales: valoarea mare, pragurile, evoluția, min / max, brutul și biții. Se închide din × sau cu același buton.

![Panoul de detalii pentru un registru de stare; rândul verde tocmai a confirmat o scriere](n24_detalii.png)

**Biți.** La registrele de stare (tipuri întregi de 16 sau 32 de biți), panoul și coloana **Biți** arată fiecare bit ca un pătrățel, cel mai mare în stânga. Bitul care tocmai s-a schimbat are un chenar negru care se stinge. **Setează → Numele biților…** le dă nume (0 = Pornit, 3 = Avarie); poți lipi o coloană din Excel. Numele se salvează în listă.

**Rânduri compacte sau aerisite.** Click dreapta → **Aspect** alege înălțimea rândurilor.

**Doar citire.** Bifa de lângă filtru oprește orice scriere: din tabel, din fereastra Scriere, comutarea coil-urilor și cadrele Modbus de scriere trimise din Terminal. Cât e bifată, titlul ferestrei arată „DOAR CITIRE”, iar starea conexiunii din dreapta navigării are un lacăt, pe orice tab. Bifa se ține minte la repornire. Tab-ul Slave nu e afectat: acolo programul răspunde, nu scrie. Din Terminal, un cadru care nu e Modbus valid (de exemplu fără CRC) pleacă oricum, fiindcă programul nu poate ști ce înseamnă.

![Doar citire: lacătul de lângă filtru și cel din starea conexiunii](n16_doar_citire.png)

**Scriere din tabel.** Pe un holding register sau un coil scrii direct în coloana **Valoare** și apeși Enter. Valoarea se codifică după tipul, ordinea și scala rândului (merge și cu virgulă zecimală), iar înainte de trimitere apare confirmarea cu exact ce se scrie: adresa, Modicon, slave-ul și registrele în hex. Cu mai multe rânduri selectate, aceeași valoare se scrie pe toate. După scriere rândurile se citesc din nou, ca să vezi ce a rămas în aparat, iar scrierea intră în jurnalul scrierilor (`scrieri.log`, vezi secțiunea 1). Bifa „Nu mai cere confirmare” ține până închizi programul. La coils scrii 1 / 0 (sau ON / OFF); click dreapta → **Comută coil** inversează starea.

![Confirmarea înainte de scriere: două valori FLOAT32 cu FC16](w15_confirmare.png)

**Confirmarea pe rând.** După o scriere din tabel sau din fereastra Scriere, rândul se colorează verde dacă aparatul arată valoarea scrisă și roșu dacă arată alta sau scrierea a eșuat. La o scriere din tabel care nu se păstrează apare și un mesaj cu valoarea din aparat. Cu citirea pornită, verificarea vine din ciclul următor, fără cereri în plus.

**Fereastra de scriere.** Dublu-click pe valoare sau **✎ Scriere…** (Ctrl+Enter) deschide fereastra de scriere, completată cu slave-ul, adresa, tipul, ordinea și scala rândului selectat. Fereastra arată exact registrele care se trimit. Se folosește FC06 / FC05 pentru un element și FC16 / FC15 pentru mai multe; bifa din fereastră forțează FC16 / FC15 și pentru unul. După trimitere, registrul se citește înapoi și fereastra arată ce a rămas în aparat (ex. „Scris 23.5 → citit 23.5 ✓”, sau un avertisment dacă aparatul a păstrat altă valoare).

**Listă de scrieri.** Pentru a pune aceleași setări în mai multe aparate: selectezi rândurile, click dreapta → **Listă de scrieri cu rândurile selectate…** și scrii valorile dorite. La **Scrie pe ID-urile** pui, de exemplu, `1-20`; gol înseamnă ID-ul din tabel. După o singură confirmare, programul citește valoarea veche, scrie și citește înapoi fiecare registru. Se oprește la prima eroare, dacă nu scoți bifa. **Pune la loc valorile dinainte** revine la ce era înaintea ultimei scrieri, cât timp fereastra e deschisă. Lista se salvează într-un fișier `.mbr` și toate scrierile intră în jurnal. Verifică întâi pe un singur aparat.

![Listă de scrieri pe ID-urile 1 și 2, verificată prin citire înapoi](n21_retete.png)

**Interpretează valoarea citită.** Când un float iese aiurea (1.21E-38 în loc de 230 V), click dreapta pe rând → **Interpretează valoarea citită**. Aceiași octeți apar citiți în toate felurile: FLOAT32, INT32, UINT32 în toate cele patru ordini (la 16 biți INT16, UINT16, HEX, BIN cu AB / BA). Variantele float cu valori plauzibile sunt îngroșate. Click pe cea bună și rândul trece pe tipul și ordinea ei; Ctrl+Z revine.

![Aceiași octeți (6666 4366): ca FLOAT32 CDAB dau 230.4 V](w16_interpretare.png)

**Găsește tipul după valoare.** Știi ce arată afișajul aparatului, dar nu și cum e codificat registrul? Click dreapta pe rând → **Găsește tipul după valoare…**, scrii valoarea (ex. 230,4) și apeși **Caută**. Programul citește registrul și vecinii lui și arată ce tip, ordine și scală dau acea valoare, cu cea mai probabilă prima. Găsește și adresele decalate cu 1 sau 2. **Aplică pe rând** schimbă rândul; Ctrl+Z anulează. Alege o valoare diferită de 0, cu cât mai multe cifre; dacă fuge repede, pune abaterea pe 5 %. Dacă apar mai multe potriviri, repetă căutarea când aparatul arată altă valoare.

![Găsește tipul după valoare: 231,7 V e FLOAT32 CDAB](n17_gaseste_tipul.png)

**Identifică aparatul (FC43).** Click dreapta pe rând → **Identifică aparatul (FC43)…** cere producătorul, codul și versiunea. La Căutare dispozitive e butonul **Identifică**. Multe contoare și PLC-uri nu suportă funcția și răspund cu excepție sau deloc; citirea nu e afectată.

**Copiere.** Click dreapta pe un rând: *Copiază brut (HEX)*, *Copiază valoarea*, *Copiază rândul*, *Copiază tot tabelul* (cu tab-uri, se lipește direct în Excel) și *Trimite brutul la Convertor HEX*. Merge și pe mai multe rânduri selectate cu Ctrl / Shift.

![Meniul de click dreapta pe un rând](w02_meniu.png)

**Coloane.** Click dreapta pe antetul tabelului sau **Rânduri ▾ → Coloane…** ascunde sau arată coloane (click stânga pe antet sortează). Implicit sunt ascunse Adresă PLC, Zecimale, Interval, Min și Max. Alegerea și lățimile rămân salvate.

**Import din Excel.** Copiezi din Excel rândurile cu registre (cu tot cu antet) și apeși Ctrl+V în tabel, sau **Import / Export ▾ → Importă din fișier CSV / TXT…**. Programul recunoaște coloanele după antet: Nume, Adresă / Registru, Modicon, Adresă PLC, Slave ID, Zonă / Tip registru, Tip data, Ordine, Scală / Observații („Trebuie impartit la 10” = 0.1), Unitate / Valori. Pentru fiecare coloană poți schimba ce înseamnă. Alegi dacă adresele sunt 0-based, 1-based (se scade 1) sau Modicon, modelul de PLC pentru adrese ca HD0, și ce se pune unde lipsește (slave, zonă, tip, ordine). Jos vezi exact ce se importă; rândurile fără adresă validă apar cu roșu și sunt sărite, iar rândurile de titlu (un singur text) sunt ignorate. Merge direct și cu un tabel „Harta registri” exportat din aplicația Xinje sau din acest program.

![Import din Excel: coloanele recunoscute după antet; „PC2” și „Alarma” fără adresă sunt sărite](w17_import.png)

**Export.** Din **Import / Export ▾**:

- **Exportă harta registrelor pentru SCADA (Excel)** – formatul „Harta registri”, același ca exportul din aplicația Xinje: Nume parametru, Registru (0-based), Tip registru (Holding / Input / Coil / Discrete), Tip data, Valori (unitatea sau stările) și Observații (scala, ex. „Trebuie impartit la 10”, și ordinea octeților). Opțional: holding registers și coils și la „Scriere”, grupare pe slave ID.
- **Exportă tabelul cu valorile citite (Excel)** – un instantaneu cu tot ce vezi: adrese, tip, valoare, unitate, min, max, brut, ora și starea, cu data și conexiunea în titlu. Bun pentru procesul-verbal de probe.

**Liste (șabloane).** **Salvează ▾ → Salvează ca șablon nou…** (Ctrl+Shift+S) cere doar un nume, de exemplu „Analizor Janitza” sau „Tablou TG1”. Lista se salvează în `%APPDATA%\BlueModbusScanner\Liste`; dacă alegi un nume existent, îl suprascrie. **Deschide listă ▾** arată toate șabloanele salvate, iar ultimul folosit e îngroșat. Din același meniu deschizi o listă dintr-un fișier `.mbl` de oriunde (**Din alt fișier…**), deschizi folderul cu șabloane (ca să le copiezi la un coleg) sau ștergi un șablon. **Salvează în alt fișier…** scrie lista unde vrei tu. Lista curentă se păstrează oricum între porniri.

**Lista deschisă și Ctrl+S.** Programul ține minte din ce șablon sau fișier vine lista. Titlul ferestrei arată numele ei, cu „&#42;” când ai schimbat ceva nesalvat, iar Ctrl+S (sau **Salvează ▾ → Salvează în „…”**) o scrie înapoi în același fișier, fără nicio întrebare.

**Conexiunea în listă.** La salvare poți bifa **Salvează și conexiunea**: lista ține minte COM-ul cu baud și paritate, sau IP-ul și portul. Când o deschizi (tu sau un coleg), programul întreabă dacă aplică acea conexiune: **Aplică și conectează**, **Doar aplică setările** sau **Nu**.

## 4. Grafic și logare

Graficul arată în timp real registrele bifate la **Grafic** în tab-ul Citire / scriere. Fiecare registru are culoarea lui. Legenda stă în dreapta graficului: nume și ultima valoare. Cu mouse-ul pe grafic apare o linie verticală, cu un punct pe fiecare serie și ora jos, pe axă, iar legenda arată valorile din acel moment. Pe o fereastră îngustă legenda trece peste grafic, în stânga sus.

![Grafic cu două axe: tensiunile în stânga, curentul în dreapta](n15_grafic.png)

- **Fereastră de timp:** de la 30 de secunde până la 12 ore. Valorile se păstrează 12 ore în memorie.
- **Mouse-ul peste grafic**: linia verticală, ora și valorile din acel moment, în legendă.
- **Pauză** îngheață imaginea ca s-o poți studia; citirea continuă în spate.
- **Arată pragurile** colorează în verde domeniul normal al registrului. Dacă seriile au praguri diferite, apar linii întrerupte în culoarea fiecăreia.
- Punctul de la capătul liniei pulsează la fiecare valoare nouă. Cu o singură serie, zona de sub linie e umplută ușor.
- **Zoom și derulare**: rotița mărește sau micșorează timpul în jurul mouse-ului, iar trasul cu mouse-ul merge înapoi (până la 12 ore, cât ține graficul). Citirea continuă; **Înapoi la live** sau dublu-click revine la momentul curent.
- Cât merge citirea, graficul live curge continuu, nu în salturi.
- Linia e rotunjită, dar trece prin fiecare valoare citită și nu depășește valorile măsurate. Biții se desenează cu linii drepte.
- **Axe după unitate** pune prima unitate (ex. V) în stânga și restul (ex. A) în dreapta, ca tensiunea și curentul să se vadă bine împreună. Click pe o serie din legendă o mută pe cealaltă axă.
- **Salvează imaginea…** și **Copiază** fac din ce vezi o imagine, cu intervalul de timp scris sus, pentru rapoarte și emailuri.
- **Golește graficul** șterge punctele, nu și lista.

![Grafic cu pragurile 210…240 V](n30_praguri.png)

**Logarea CSV** scrie valorile într-un fișier pe care îl deschizi direct în Excel.

1. **Alege fișierul…** (dacă există deja, se adaugă la sfârșit).
2. **Scrie la fiecare** N secunde; 0 = la fiecare ciclu de citire.
3. **Virgulă zecimală (Excel RO)** pune separator `;` și virgulă la zecimale, ca Excel-ul în română să recunoască numerele.
4. **Doar registrele din grafic** loghează numai ce e bifat la Grafic.
5. **● Pornește logarea.** Dacă citirea ciclică e oprită, pornește odată cu logarea.

Fișierul are coloanele Data, Ora (cu milisecunde) și câte una pe registru, cu numele, zona, adresa și slave-ul în antet. O valoare care n-a putut fi citită rămâne celulă goală. E util să lași laptopul o noapte lângă tablou: dimineața vezi în Excel cum s-a comportat instalația.

## 5. Căutare dispozitive

Tab-ul află setarea corectă a unui dispozitiv necunoscut: pe RS485 găsește baud-ul, paritatea și ID-urile care răspund, iar în rețea găsește IP-urile cu Modbus TCP. Ce apare depinde de **Tip** din bara Conexiune.

![Căutare dispozitive pe RS485: ID 1 răspunde la 19200 8E1](w05_dispozitive.png)

**Pe RS485 (Tip = Modbus RTU):**

1. Dacă același COM e deschis în bara de sus, programul întreabă dacă îl deconectează acolo (**Deconectează și continuă**); nu mai trebuie să o faci tu.
2. Bifează baud-urile, paritățile și biții de stop de încercat. Fiecare bifă în plus înmulțește timpul; textul de sub buton arată durata maximă estimată.
3. Alege intervalul de ID-uri (1–247), timeout-ul pe încercare (100 ms e de ajuns de obicei) și cererea de test (implicit FC03 la adresa 0).
4. Apasă **🔍 Caută**.

**În rețea (Tip = Modbus TCP sau RTU over TCP):** **Caută dispozitive în rețea** verifică un interval de IP-uri (maxim 4096) dacă au portul deschis și dacă răspund la o citire Modbus. **Caută ID-uri** verifică ID-urile din spatele unui gateway, pe IP-ul din bara de sus.

**Harta ID-urilor.** Fiecare pătrățel e un ID, câte 50 pe rând: gri închis = nu răspunde, verde = răspunde, cyan = răspunde cu excepție, portocaliu = răspuns stricat, cu chenar = se încearcă acum. Click pe un pătrățel găsit alege rezultatul din listă.

![Harta ID-urilor în timpul căutării](n27_harta.png)

**Aparate lente.** Dacă un aparat răspunde mai târziu decât **Timeout / încercare ms**, programul recunoaște răspunsul întârziat, mărește singur timeout-ul și reia căutarea de la acel ID. Rezultatul spune la cât a ajuns. Prin gateway-uri sau radio, pune de la început 300–500 ms: căutarea merge mai repede decât cu reluare.

**Rezultate grupate.** De la cinci ID-uri la rând cu același răspuns, lista arată un singur rând: „59–125, 67 de aparate”. Dublu-click le arată pe toate; un click pe pătrățelul din hartă alege direct ID-ul.

Cum citești rezultatele:

- **Răspunde ✓** (verde): dispozitivul există și setarea e bună.
- **Răspunde cu excepție…** (cyan închis): dispozitivul există și setarea e bună, doar adresa de test nu e mapată.
- **Răspunsuri corupte (CRC / incomplete)**: pe linie e trafic, dar baud-ul sau paritatea sunt greșite.
- **Răspunde la toate ID-urile** pe TCP: normal la multe PLC-uri TCP, care ignoră ID-ul.

Dublu-click pe un rezultat (sau **Folosește setările selectate**) copiază setarea în bara Conexiune, iar ID-ul găsit devine implicit la **+ Adaugă**. **Folosește și conectează** face același lucru și se conectează imediat, ca să treci direct la citire.

## 6. Căutare registre

Tab-ul află ce adrese există pe un dispozitiv și îți arată fiecare registru atât ca word, cât și ca float. E util la un echipament fără documentație sau când vrei să verifici harta Modbus a unui PLC. Folosește conexiunea din bara de sus, deci trebuie să fii conectat.

![Căutare registre în modul Complet, cu valorile ca word și ca float](w06_registre.png)

**Harta registrelor.** Deasupra tabelului, intervalul căutat e împărțit în pătrățele care se colorează în timpul căutării: verde = adrese găsite, gri închis = nimic. Click pe o zonă verde duce la ea în tabel.

![Harta registrelor: 0–399 există, restul nu](n29_harta_reg.png)

Cum lucrează: citește în blocuri, iar unde primește „adresă ilegală” împarte blocul în jumătăți până găsește exact registrele valide.

| Parametru | Ce face |
| --- | --- |
| Slave ID, Zonă | dispozitivul și tipul de registre (HR, IR, coils, DI) |
| De la / Până la | intervalul de adrese, 0…65535 |
| Bloc | câte adrese cere o dată; unele dispozitive acceptă sub 125 |
| Mod Complet | verifică fiecare adresă; pe zone goale mari face aproape o cerere pe adresă |
| Mod Rapid + Pas | verifică o adresă din N și cercetează complet doar în jurul celor găsite; poate rata zone mai scurte decât pasul |
| Reîncercări, Pauză | pentru linii cu zgomot sau dispozitive lente |
| Stop după timeout-uri | câte cereri fără răspuns la rând opresc căutarea; mărește-l la dispozitivele care tac la adrese inexistente în loc să dea eroare |

Ca ordin de mărime: pe un dispozitiv de test, modul Rapid cu pas 16 a găsit toate cele 3 zone din 0–65535 în circa 4.200 de cereri, față de circa 78.000 în modul Complet. Pe RS485 la 9600 baud, o căutare completă pe 10.000 de adrese durează câteva minute.

**Rezultate.** În stânga apar zonele găsite (ex. „41088 – 41100 (13) 441089”). În tabel, fiecare adresă are coloanele bifate sus: HEX, UINT16, INT16, BIN16, FLOAT în cele 4 ordini (format cu registrul următor), INT32 / UINT32. **Doar valori ≠ 0** ascunde registrele goale. Coloanele alese rămân salvate.

**Mai departe:**

- **Adaugă selecția în Citire / scriere** — alegi tipul și ordinea (ex. FLOAT32 CDAB), iar registrele selectate intră în lista de citire.
- **Recitește valorile** — citește din nou doar zonele găsite.
- **Export CSV…** — tabelul cu coloanele vizibile.
- Click dreapta → copiere sau *Trimite HEX-ul selecției la Convertor*.

Dacă citirea ciclică merge în paralel, căutarea e mai lentă; o poți opri din tab-ul Citire / scriere.

## 7. Trafic

Tab-ul arată fiecare cadru trimis (TX) și primit (RX) de conexiunea din bara de sus, în hex și cu ora la milisecundă. Cu **Decodează Modbus** bifat, sub fiecare cadru apare ce înseamnă, de exemplu „Răspuns FC03 – 29 registre de la 5…33: 50, 60, 70, …”. Răspunsul e legat de cererea lui, deci vezi la ce adresă e fiecare valoare.

![Trafic decodat pe Modbus TCP, cu statisticile jos](w07_trafic.png)

- **Înregistrează trafic** pornește sau oprește colectarea; **Pauză afișare** îngheață textul fără să piardă cadrele.
- **→ Parser** trimite textul selectat (sau tot) în tab-ul Parser Modbus, pentru detalii câmp cu câmp.
- Notele de la capătul rândului („← CRC greșit”, „← incomplet”) arată cadrele stricate.

Bara de jos are statisticile conexiunii: cereri, OK (și procentul), timeout-uri, erori CRC, excepții și alte erori. **Reset statistici** le pune pe zero. Un procent mic de OK cu multe erori CRC înseamnă de obicei zgomot pe RS485, lipsă de terminator sau baud greșit; multe timeout-uri înseamnă ID greșit, cablu A/B inversat sau timeout prea mic.

**Test de linie…** citește de multe ori același registru (implicit 200 de cereri), cât de repede se poate, și spune cât de bună e linia. Pornește de la rândul selectat în Citire / scriere și folosește conexiunea principală. Nu scrie nimic, iar citirea ciclică stă pe pauză cât durează. La final vezi câte răspunsuri s-au pierdut sau au venit stricate, timpul minim, mediu și maxim și un verdict:

- **timeout prea mic**: se pierd răspunsuri, iar cele bune ajung aproape de limită; primești și valoarea recomandată;
- **răspunsuri pierdute**, deși aparatul răspunde repede: contacte, terminator, alt master pe linie;
- **răspunsuri stricate (CRC)**: perturbații pe cablu sau, dacă aproape totul e stricat, viteză ori paritate greșită;
- **ID-ul nu răspunde deloc**: ID, viteză, paritate, A / B inversate.

O excepție (ex. 02, registru inexistent) se numără ca răspuns: linia merge. Testul se deschide și din **Statistici pe slave ID**.

![Test de linie: 200 de cereri și verdictul](n18_test_linie.png)

**Culori.** Cererile (TX) sunt cyan, răspunsurile (RX) verzi, erorile roșii, iar excepțiile portocalii. La fel arată și jurnalul din Slave.

![Trafic: cereri, răspunsuri, o excepție și un CRC greșit](n31_trafic.png)

**Schema legăturii.** Butonul **Schema legăturii…** arată drumul de la PC la aparate: adaptorul sau gateway-ul, apoi fiecare ID din lista ta. Verde = răspunde, portocaliu = răspunde cu erori, roșu = nu răspunde, gri = pe pauză sau necitit. Sus scrie concluzia, de exemplu „Linia e bună, dar ID 7 nu răspunde”. Click pe un aparat arată doar rândurile lui. Fereastra folosește citirea obișnuită și nu trimite nimic pe linie.

![Schema legăturii: ID 7 nu răspunde](n28_schema.png)

## 8. Terminal

Terminalul trimite și primește octeți bruți, ca Hercules, și decodează Modbus pe loc. Are conexiunea lui, separată de cea principală: pe acest tab ea stă sus, în bara „Terminal” (Mod, IP / port sau COM, **Conectează**). **Din conexiunea principală** copiază acolo setările conexiunii principale (COM, baud, paritate sau IP și port). Dacă deschizi în Terminal COM-ul folosit de conexiunea principală, programul se oferă să-l elibereze.

![Terminal în mod Serial (COM): cereri FC03 și FC16 trimise manual, cu decodare](w08_terminal.png)

| Mod | Ce faci |
| --- | --- |
| TCP Client | te conectezi la IP:port; butonul **Ping** verifică dacă IP-ul răspunde |
| TCP Server | aștepți conexiuni pe un port; lista din dreapta arată clienții, poți trimite la toți sau doar la cel selectat și îl poți deconecta; **Ecou** trimite înapoi tot ce primește |
| UDP | deschizi un port local și trimiți la IP:port destinație (gol = răspunde ultimului expeditor) |
| Serial (COM) | port, baud, paritate, date, stop, ca la orice terminal serial; merge și ca sniffer pe RS485 |

**Afișare.** HEX, Text sau HEX + Text; RX și TX au culori diferite. **Decodare Modbus**: Oprită, Auto, Modbus RTU sau Modbus TCP. Sub fiecare cadru apare sensul lui („↳ Cerere FC03 …”); textul obișnuit apare doar ca „nu e Modbus”. **Pauză între cadre ms** decide ce octeți formează un cadru: pe RS485 prin adaptor USB pune 20–50 ms, altfel cadrele se rup în bucăți.

**Trimitere.** Ai trei linii, fiecare cu bifa **HEX** și butonul **Trimite** (sau Enter).

- În HEX scrii doar ID-ul și PDU-ul, de exemplu `01 03 00 00 00 0A`. **Încadrare HEX** adaugă singură CRC-ul (Modbus RTU) sau antetul MBAP cu transaction ID crescător (Modbus TCP). Alege „Fără” ca să trimiți octeții exact cum sunt.
- În text poți scrie `\r`, `\n`, `\t`, `\xNN` sau `$NN` (ca în Hercules) pentru octeți speciali; **La text adaugă** pune CR, LF sau CR+LF la final.
- **Repetă linia 1 la fiecare N ms** trimite automat, de exemplu pentru un polling manual.

**Altele.** **Salvează în fișier** scrie tot ce apare într-un .txt. **→ Parser** trimite selecția în Parser Modbus. Funcțiile specifice echipamentelor HW-group din Hercules (TEA authorization, PortStore, NVT) nu sunt incluse.

## 9. Slave (simulator)

Aici programul se dă drept echipament Modbus. Masterul (SCADA, HMI, un PLC, un gateway sau alt PC cu BlueModbus Scanner) citește și scrie registrele din tabel ca la un analizor sau un PLC real. Așa testezi aplicația de la birou, fără echipament.

![Slave pe Modbus TCP: registrele unui analizor, simulate, și o scriere de la master](w11_slave.png)

**Pornire.** Conexiunea Slave-ului stă sus, în bara „Slave”, cât timp ești pe acest tab.

![Bara de sus pe tab-ul Slave: Mod, port, ID-uri și Pornește slave](n11_slave_sus.png)

1. Alege **Mod**: Modbus TCP (server), RTU over TCP (server) sau Modbus RTU (COM).
2. La TCP alegi portul (implicit 502). Masterul se conectează la IP-ul PC-ului tău, pe care îl vezi după pornire, lângă buton. La prima pornire Windows poate cere permisiune în firewall: apasă **Allow**. La RTU alegi portul COM, baud-ul și paritatea; adaptorul RS485 al PC-ului se leagă pe linie ca orice slave.
3. **ID-uri slave**: `1`, `1,2,5-7` sau `*` (orice ID). Toate ID-urile văd aceleași registre. Pe Modbus TCP răspunde și la ID 0 și 255.
4. **▶ Pornește slave.**

Poți testa și din același program: în bara Conexiune pui Modbus TCP, IP `127.0.0.1` și portul slave-ului, apoi citești din tab-ul Citire / scriere.

**Registrele.** **Din șablon ▾** încarcă un șablon salvat, de exemplu analizorul Schneider iEM3255. **Din Citire / scriere** copiază lista din primul tab, iar **+ Adaugă…** merge ca acolo. Dacă tabelul are deja registre, programul întreabă dacă le **Înlocuiește** sau le **Adaugă** la cele existente. ID-urile se completează din listă. Tipul, ordinea cuvintelor și scala sunt ca în Citire / scriere. Tabelul se ține minte între porniri.

Ca în Citire / scriere, tabelul are coloana **Modicon**, se sortează cu click pe antet, are filtru (🔍) și Ctrl+Z / Ctrl+Y. **Din conexiunea principală** preia setările conexiunii principale (COM, baud, paritate sau portul TCP). Dacă pornești slave-ul pe COM-ul folosit de conexiunea principală, programul se oferă să-l elibereze.

| Simulare | Ce face |
| --- | --- |
| Fix | păstrează valoarea din coloana Valoare; o schimbi scriind în celulă |
| Rampă | crește de la Min la Max în Perioadă secunde, apoi o ia de la capăt |
| Sinus | oscilează între Min și Max, cu perioada dată |
| Aleator | o valoare la întâmplare între Min și Max, nouă în fiecare secundă; la biți 0 sau 1, nouă la fiecare Perioadă |
| Contor | pornește de la Min și crește cu Max la fiecare Perioadă (energie: Min 49132, Max 1, Perioadă 2 s) |
| Comută | trece între Min și Max la fiecare Perioadă |

Rândurile citite de master clipesc scurt în cyan, ca să vezi ce întreabă SCADA-ul.

La biți (coil, discrete input) simularea e doar **Fix** sau **Aleator**, iar Min și Max rămân 0 și 1.

Click dreapta pe mai multe rânduri setează deodată simularea, valoarea sau Min / Max / Perioadă. La fel ca în Citire / scriere, cu mai multe rânduri selectate o celulă schimbată în Zonă, Tip, Ordine, Scală, Simulare, Min, Max sau Perioadă se aplică la toate. Ordinea arată doar variantele valabile pentru tip (AB / BA la 16 biți).

**Scrieri de la master.** Când masterul scrie (FC05, 06, 15, 16, 22, 23), coloana **Scris de master** arată ora și valoarea. Registrul scris trece pe Fix, ca simularea să nu-i suprascrie valoarea.

**Defecte simulate.** Se schimbă și cu slave-ul pornit.

- **Excepție 02 la adrese care nu sunt în tabel**: ca un echipament real. Debifat, orice adresă răspunde, cu 0 unde nu e nimic.
- **Max registre/cerere**: peste limită răspunde cu excepție 03 (unele echipamente acceptă doar 32 sau 64).
- **Întârziere răspuns ms**: ca să vezi cum se descurcă masterul cu un echipament lent.
- **Nu răspunde (timeout)**: masterul vede timeout, bun pentru alarmele de comunicație.
- **Răspunde cu**: o excepție fixă la orice cerere (01, 02, 03, 04 sau 06).

**Jurnal.** Jos vezi fiecare cerere și răspuns, decodate, și statisticile: cereri, răspunsuri, excepții, cereri fără răspuns (alt ID sau Nu răspunde), CRC greșit și câte mastere sunt conectate. **→ Parser** trimite selecția în Parser Modbus.

Funcții: 01, 02, 03, 04, 05, 06, 08 (ecou), 15, 16, 22, 23. Pe RTU, ID 0 (broadcast) execută scrierile fără să răspundă.

## 10. Parser Modbus

Lipești cadre HEX copiate din orice program (Hercules, Wireshark, log-ul unui HMI, tabul Trafic) și primești explicația fiecărui octet.

![Parser Modbus: trafic lipit din tab-ul Trafic, explicat câmp cu câmp](w09_parser.png)

**Intrarea.** Fiecare linie e un pachet separat. Merg `01 03 00 00`, `0103000A`, `0x01,0x03`, `$01 $03`, `{01}{03}`, `01h 03h`. Marcajele de timp, `[...]` și prefixele `TX`/`RX` de la începutul liniei sunt ignorate, iar `TX`/`RX` îi spun parserului și sensul cadrului. **Lipește din clipboard**, **Exemplu** și **Golește** sunt scurtături.

**Opțiuni.**

- **Protocol**: Auto, Modbus RTU sau Modbus TCP. Pe Auto se verifică CRC-ul și antetul MBAP; dacă știi protocolul, alege-l, ca să nu ghicească.
- **Direcție**: Auto, **TX = cerere** (tu ești master/client) sau **RX = cerere** (tu ești slave/server). Contează la FC03/FC16, unde cererea și răspunsul pot avea aceeași lungime.

**Rezultatul.** Pentru fiecare cadru vezi: protocolul, ID-ul, funcția (nume complet), adresa de start în zecimal, HEX și notație Modicon (40001), cantitatea, valorile registrelor, CRC-ul calculat față de cel primit, Transaction ID și lungimea MBAP la TCP, codul de excepție cu explicație (01–0B). Un răspuns e legat de cererea lui, deci la FC03 vezi direct „HR100 = 1234”. Cadrele cu CRC greșit, lungime greșită sau text obișnuit sunt marcate cu roșu. **Copiază rezultatul** pune tot textul în clipboard.

**Generează o cerere.** Alegi ID, funcție (01–06, 15, 16), adresă (zecimal sau 0x…), cantitate sau valori (ex. `100, 200, 0x0300` pentru registre, `1 0 1 1` pentru biți). Obții cadrul gata făcut în două variante, **RTU** (cu CRC) și **TCP** (cu MBAP), fiecare cu **Copiază** și **→ Terminal**. Limite: maxim 123 de registre și 1968 de biți la scriere.

## 11. Convertor HEX

Scrii octeții așa cum vin pe fir și vezi imediat ce valoare ar putea fi, în toate ordinile de octeți. Folosește-l când nu știi ce tip de dată sau ce ordine folosește un dispozitiv.

![Convertor HEX pentru 43 72 6C A6 și 242.4244 → HEX](w10_hex.png)

**HEX → valori.** Exemplu: `43 72 6C A6`. Tabelul arată:

| Rând | Ce vezi |
| --- | --- |
| ASCII + binar | textul și biții fiecărui octet, pe registre de 16 biți |
| FLOAT32, UINT32, INT32 | în 4 ordini: Big Endian (ABCD), Little Endian (DCBA), Mid-Big (BADC), Mid-Little (CDAB) |
| INT16, UINT16 | Big Endian (AB) și Little Endian (BA), pentru fiecare registru |
| FLOAT64, INT64 | în 4 ordini (ABCDEFGH, HGFEDCBA, BADCFEHG, GHEFCDAB), dacă sunt 8 octeți |

Pentru `43 72 6C A6`, FLOAT32 ABCD dă 242.4244. Pe Xinje și Delta caută rândul CDAB, pe Kinco ABCD. Dacă sunt mai mulți octeți, valorile de 32/64 biți se iau pe rând; poți alege să avanseze din 4 în 4 octeți sau din 2 în 2 (pentru când nu știi unde începe valoarea). **Float cu toate zecimalele** arată valoarea exactă salvată.

**Valoare → HEX.** Scrii un număr (de ex. 21.5) și alegi tipul. Primești octeții pe fir și registrele în zecimal pentru fiecare ordine, adică exact ce trebuie scris în registre. La FLOAT32 vezi și valoarea care se salvează de fapt (ex. 0.1 devine 0.100000001).

Click-dreapta pe tabel: **Copiază** celula sau **Copiază tot tabelul**. Din Citire/scriere ajungi aici direct cu click-dreapta pe un rând → **Trimite brutul la Convertor HEX**.

## 12. Probleme frecvente

| Simptom | Cauza probabilă | Ce faci |
| --- | --- | --- |
| Windows spune „Smart App Control blocked an app” | exe-ul nu e semnat digital | dezactivezi Smart App Control (Securitate Windows → Control aplicații și browser) sau rulezi pe alt PC; nu există excepție pe aplicație |
| Aplicația nu pornește, fără mesaj | eroare la pornire | caută BlueModbusScanner_eroare.txt lângă exe sau în %TEMP% și trimite-l |
| Timeout la toate adresele | ID greșit, baud/paritate greșite, A/B inversate, port greșit | verifică ID-ul cu Căutare dispozitive; inversează A/B; la TCP încearcă Ping din Terminal |
| Excepție 02 (adresă ilegală) | registrul nu există sau cererea trece peste o zonă goală | verifică adresa (0-based, nu 40001); micșorează blocul maxim; folosește Căutare registre |
| Excepție 03 (valoare ilegală) | prea multe registre într-o cerere | scade valoarea de la „max … reg” din ⚙ Citire sau „Bloc” din Căutare registre (unele dispozitive acceptă doar 32 sau 64) |
| Valoare float aiurea (ex. -8.2E-16) | ordinea cuvintelor e greșită | click dreapta → **Găsește tipul după valoare…**, sau Interpretează valoarea citită și alege varianta îngroșată; sau schimbă ordinea (Xinje/Delta = CDAB, Kinco = ABCD) |
| Citirea merge greu când un aparat de pe linie e oprit | fiecare cerere către el așteaptă timeout-ul | bifează „Sari peste ID-urile care nu răspund” sau pune rândurile lui pe pauză |
| Nu știu care COM e adaptorul USB | mai multe porturi în listă | numele adaptorului apare lângă COM; scoate și pune la loc adaptorul: programul îl alege singur |
| „⚠ … s-a deconectat – reîncerc automat” | adaptorul a fost scos, cablul a căzut, aparatul a repornit | nu face nimic: citirea continuă singură când legătura revine |
| Am șters sau am stricat lista din greșeală | — | Ctrl+Z (Anulează), de câte ori e nevoie; versiunea anterioară a fișierului e și în `%APPDATA%\BlueModbusScanner\Copii de rezervă` |
| Scrierea dă „Excepție 01: funcție ilegală” | aparatul nu acceptă FC06 / FC05 | bifează „Scrie mereu cu FC16 / FC15” în ⚙ Citire |
| „Nu am scris nimic: Doar citire e bifat” | modul „Doar citire” e pornit | scoate bifa de lângă filtru, în Citire / scriere |
| Un rând se actualizează rar | are un Interval setat (ex. 1 min) | arată coloana Interval și pune `auto`; F6 îl citește imediat |
| Listele sau câmpurile arată ciudat pe un laptop cu text mărit (125 %, 150 %) | scalarea Windows | **?** (Despre) → debifează „Mărește listele și câmpurile…”, apoi repornește programul |
| Am pierdut un mesaj din bara de jos | a venit altul peste el | Istoric ▾ din dreapta jos |
| Un tab lipsește din fereastră („e într-o fereastră separată”) | l-ai mutat într-o fereastră separată | **Arată fereastra** sau **Adu înapoi aici**; sau închide fereastra separată |
| Pe RS485 apar timeout-uri rare, la întâmplare | zgomot pe linie | Reîncercări la timeout = 1 în ⚙ Citire; statisticile pe slave ID arată ce aparat are probleme, iar **Test de linie…** (Trafic) spune cauza probabilă |
| La un INT16 / UINT16 nu mai apar CDAB, DCBA | un registru de 16 biți are un singur cuvânt, deci doar ordinea octeților contează | alege AB sau BA; CDAB / DCBA există doar la tipurile pe 32 și 64 de biți. Listele vechi cu INT16 CDAB se citesc la fel ca înainte (CDAB = AB) |
| Adresa e cu 1 mai mare/mică decât în manualul dispozitivului | manualul folosește notația 40001 (1-based) | scrie adresa din manual în câmpul sau coloana Modicon (40001…); la import alege „1-based” sau „Modicon” |
| CRC greșit pe RS485 / cadre rupte | pauza între cadre prea mică pe adaptor USB | mărește pauza la 20–50 ms și timeout-ul la 500–1000 ms |
| Răspunsuri care vin de la alt ID | mai mulți master pe aceeași linie sau ID-uri duplicate | un singur master pe RS485; ID-uri unice |
| „Nu pot căuta versiuni noi” sau actualizarea nu pornește | fără internet, GitHub blocat de firewall sau proxy, ori folderul programului nu se poate modifica | descarcă versiunea nouă din browser și instaleaz-o peste cea veche |
| COM-ul nu apare în listă | driver adaptor lipsă sau portul e ocupat | apasă ⟳ după ce conectezi adaptorul; închide alte programe care țin portul deschis |
| Masterul nu se conectează la Slave (simulator) | firewall-ul Windows, IP greșit sau port ocupat | permite programul în firewall; folosește IP-ul afișat lângă buton; dacă portul 502 e ocupat, alege altul (ex. 5020) |
| Masterul vede timeout de la simulator | ID greșit sau „Nu răspunde” bifat | verifică ID-uri slave (sau pune `*`); debifează „Nu răspunde” |
