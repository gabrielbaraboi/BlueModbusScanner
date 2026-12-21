BlueModbus Scanner v1.19.0 - cod sursa
Autor: Gabriel Baraboi

STRUCTURA
  src\        codul programului (C# 5, WinForms, .NET Framework 4) + app.ico + build.bat
  installer\  scriptul NSIS pentru installer + build_installer.bat
  docs\       manualul PDF si CITESTE.txt (intra in installer)
  test\       SlaveTest.cs = test pentru simulatorul slave (client Modbus contra slave, TCP si RTU over TCP)
              SlaveHook.cs = automatizare folosita la capturi de ecran (nu intra in program)
              ErgoHook.cs = teste pentru editarea pe mai multe randuri, ordine AB/BA, sortare, duplicare
              V18Hook.cs = teste 1.8: Modicon, adrese PLC, Anuleaza/Refa, filtru, import/export, scriere din tabel,
                           ID-uri sarite, reconectare (cu simulatorul slave din program)
              E1Hook.cs = teste 1.8.1 (etapa 1): scriere sigura, salvare automata, fereastra 1 / 2,
                          Slave Inlocuieste / Adauga, avertismente Slave ID
              E2Hook.cs = teste 1.8.2 (etapa 2): niveluri de mesaje, istoric, jurnalul scrierilor,
                          Port deschis / Comunica / niciun raspuns (cu simulatorul slave)
              E3Hook.cs = teste 1.8.3 (etapa 3): Ctrl+S si *, Adauga, Enter, tabel gol, Foloseste si
                          conecteaza, citire inapoi la scriere, logare, port COM ocupat
              E4Hook.cs = teste 1.8.4 (etapa 4): Zecimale, aliniere, validari, bara stransa, Din Conexiune,
                          Randuri, ID-uri care nu raspund, optiuni de citire, pictograme, tabelul Slave
              E5Hook.cs = teste 1.8.5 (etapa 5): domeniu, FC16, statistici pe slave, reincercari,
                          conexiuni recente, conexiunea in sablon (cu simulatorul slave)
              E6Hook.cs = teste 1.9.0 (etapa 6): interval de citire pe rand, afisaj mare,
                          navigarea grupata pe LUCRU / CAUTARE / DIAGNOZA
              E7Hook.cs = teste 1.9.1 - 1.9.3: asezarea - fara spatii goale, aceleasi pozitii pe toate
                          tab-urile, fereastra ingusta / lata (WrapFlow din Dialogs.cs); bara de sus a
                          Terminalului / Slave-ului, grupul SIMULARE, Ctrl+Tab in ordinea navigarii,
                          casetele grupurilor, tab-ul ales fara ingrosare
              E8Hook.cs = teste 1.9.4: navigarea - UNELTE, starea conexiunii, semne de activitate,
                          erori, grupul activ, pictograme, tab-uri in fereastra separata, "?"
              E9Hook.cs = teste 1.10: aspectul - tabelul, starea randului, butoanele, separatoarele,
                          fundalul alb, tema inchisa scoasa (1.10.2), culorile BlueNote (1.11), scalarea (BMS_DPI=1.5 XE9=dpi), graficul

COMPILARE PE WINDOWS (fara Visual Studio)
  1. Dublu-click pe src\build.bat -> creeaza src\BlueModbusScanner.exe
     (foloseste csc.exe din .NET Framework 4, care exista in orice Windows 10/11)
  2. Optional, installer: instaleaza NSIS 3, apoi dublu-click pe installer\build_installer.bat
     -> creeaza installer\BlueModbusScanner_Setup_1.19.0.exe
  La o versiune noua schimba numarul in Program.cs (AssemblyVersion) si in installer\BlueModbusScanner.nsi.

FISIERELE DIN src\
  Program.cs              pornire, folderul de setari (%APPDATA%\BlueModbusScanner), raport de erori
  Modbus.cs               transport RTU / TCP / RTU over TCP, CRC, client Modbus, tipuri de date si ordini
  ModbusDecoder.cs        decodorul de cadre (tab-urile Trafic, Terminal, Slave, Parser)
  Terminal.cs             legaturile terminalului: TCP client/server, UDP, serial
  RegScan.cs              algoritmul de cautare registre
  Slave.cs                simulatorul de slave: server TCP / RTU over TCP / serial, functiile Modbus
  Tags.cs                 registrele din lista, citirea ciclica (poller), fisierele .mbl
  ChartPanel.cs           graficul
  Dialogs.cs              ferestrele Adauga / Scriere / Despre + helperi de interfata (Ui.Ask = intrebare cu butoane,
                          WrapFlow = bara de butoane care trece pe randul urmator, masurata corect)
  SafeFile.cs             scrierea sigura a fisierelor (.tmp + inlocuire + copie in "Copii de rezerva")
  SingleInstance.cs       fereastra principala: fisierele deschise cu dublu-click merg in ea
  WriteLog.cs             jurnalul scrierilor (scrieri.log)
  Glyphs.cs               pictogramele din fontul Windows (Segoe MDL2 / Fluent)
  Scaling.cs              scala unui rand: factor sau domeniu (0...27648 -> 0...10)
  MainForm.Assist.cs      1.12: doar citire, gaseste tipul dupa valoare, F1 = manualul la sectiune
  MainForm.LineTest.cs    1.12: testul de linie
  MainForm.Diagnose.cs    1.13: "De ce nu merge?"
  MainForm.Watch.cs       1.13: praguri si instantaneu (Limits.cs: citirea pragurilor)
  MainForm.ChartTools.cs  1.14: axe, imagine, mini-grafic
  MainForm.Recipe.cs      1.15: lista de scrieri
  MainForm.Identify.cs    1.15: identificarea FC43
  MainForm.Wizard.cs      1.15: asistentul de conectare
  MainForm.Groups.cs      1.16: grupuri pliabile
  MainForm.Anim.cs        1.17: puls, TX/RX, bara ciclului, confirmarea scrierii
  MainForm.Detail.cs      1.17: panoul de detalii, meniul Aspect, bara de domeniu
  Bits.cs                 1.17: bitii si numele lor
  IdMap.cs                1.17: harta ID-urilor
  MainForm.Dials.cs       1.17: cadrane pe afisajul mare
  MainForm.Palette.cs     1.17: Ctrl+K
  Curve.cs                1.17.1: linia rotunjita a graficului
  LogBox.cs               1.18: jurnal de cadre colorat
  RegMap.cs               1.18: harta registrelor
  MainForm.LinkMap.cs     1.18: schema legaturii
  Updater.cs              1.19: cautarea, descarcarea si verificarea versiunilor noi (actualizare.txt din release)
  MainForm.Update.cs      1.19: anuntul din bara de jos si fereastra de actualizare
  ManualPages.cs          pagina din PDF a fiecarei sectiuni (pentru F1)
  Theme.cs                aspectul: culorile BlueNote (1.11), tabele, butoane, scalarea Windows (tema inchisa scoasa in 1.10.2),
                          AppForm = baza tuturor ferestrelor (primesc tema si scalarea la deschidere)
  MainForm.cs             fereastra principala, conexiunea, tab-ul Citire / scriere, setari
  MainForm.*.cs           cate un fisier pe tab (Chart, Discovery, Traffic, Terminal, Slave, Parser,
                          HexConv, RegScan), meniurile tabelului (GridMenu), sabloanele (Templates),
                          salvarea automata si semnalul "lista s-a schimbat" (Persist),
                          bara de stare, istoricul si starea legaturii (Status),
                          Foloseste si conecteaza / Enter / tabel gol / port ocupat /
                          bara de sus a fiecarui tab (Flow),
                          navigarea: grupuri, semne, starea conexiunii, ferestre separate (Nav),
                          aspectul ferestrei principale: tabel, separatoare (Look),
                          FC16, statistici, conexiuni recente, conexiunea in sablon (Links),
                          afisajul mare pentru valori (BigDisplay)

ATENTIE: unealta de test si diagnoza pentru uz intern, fara garantii.
