BlueModbus Scanner v1.8 - cod sursa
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

COMPILARE PE WINDOWS (fara Visual Studio)
  1. Dublu-click pe src\build.bat -> creeaza src\BlueModbusScanner.exe
     (foloseste csc.exe din .NET Framework 4, care exista in orice Windows 10/11)
  2. Optional, installer: instaleaza NSIS 3, apoi dublu-click pe installer\build_installer.bat
     -> creeaza installer\BlueModbusScanner_Setup_1.8.0.exe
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
  Dialogs.cs              ferestrele Adauga / Scriere / Despre + helperi de interfata
  MainForm.cs             fereastra principala, conexiunea, tab-ul Citire / scriere, setari
  MainForm.*.cs           cate un fisier pe tab (Chart, Discovery, Traffic, Terminal, Slave, Parser,
                          HexConv, RegScan), meniurile tabelului (GridMenu), sabloanele (Templates)

ATENTIE: unealta de test si diagnoza pentru uz intern, fara garantii.
