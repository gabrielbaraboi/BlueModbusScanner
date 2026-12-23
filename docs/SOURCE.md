# Source code

| Folder | Contents |
| --- | --- |
| `src/` | the application; `build.bat` compiles it with the C# compiler included in Windows |
| `installer/` | NSIS script (English and Romanian) and the Romanian news shown in the update window |
| `docs/` | the files that go into the installer, screenshots, this page |
| `manual/` | text and images of the Romanian manual; `build.py`, then `pdf.js` make the PDF |
| `devices/` | the device library; `index.txt` is written by the “Device library index” workflow |
| `tools/` | `devices.py` checks the library and writes its index; `release.sh` builds and packages a version; `release.py` writes `actualizare.txt` |

The code targets C# 5 and .NET Framework 4.0, so the compiler that comes with Windows is enough.

## Main files

| File | Role |
| --- | --- |
| `Modbus.cs` | transports (serial, TCP, RTU over TCP), client, data types |
| `ModbusDecoder.cs` | frame decoder used by Traffic, Terminal and Parser |
| `Tags.cs` | the register list, its file format and the reading thread |
| `Slave.cs` | the simulated slave |
| `RegScan.cs` | register search |
| `Plc.cs` | PLC addresses (Xinje, Delta, Kinco) |
| `MainForm*.cs` | the window, one file per tab or feature |
| `ChartPanel.cs` | the chart |
| `BusWatch.cs` | line summary: pairs the requests and answers heard by Terminal |
| `ChartHistory.cs` | the chart history file |
| `DeviceLib.cs` | the device library: index, download, sharing |
| `Updater.cs` | update check, download and replacement |
| `Lang.cs`, `Lang.Ro.cs` | interface language |

## Interface texts

The code holds the English text: `Lang.T("Connect")`. The Romanian one is in `Lang.Ro.cs`, with the English text as key. When two Romanian texts share the same English one, the key gets a suffix that is not displayed: `"Write##2"`. A missing translation falls back to English.

Some file names and keys stay in Romanian (`setari.txt`, `lista_curenta.mbl`, `actualizare.txt`, `Dezinstalare.exe`), because installed versions and existing lists use them. The SCADA register map export keeps its Romanian column names for the same reason.

## Releasing a version

1. Change the number in `src/Program.cs`, `installer/BlueModbusScanner.nsi` and `docs/README.txt`.
2. Add the news to `CHANGELOG.md` (English) and `installer/news.ro.txt` (Romanian). They appear in the update window.
3. Push, then **Actions → Publish version → Run workflow**. It builds everything and publishes the release as **Latest**; installed applications find it within a day.

`tools/release.sh` does the same on Linux without publishing; the result is in `out/`.

## History

Commits up to 1.19.1 were rebuilt from the archives delivered with each version, with their original dates. The sources of 1.0 – 1.2 and 1.3 – 1.5 were not kept; 1.13 – 1.15 were released only as part of 1.16. The automated tests used during development were in `test/` up to 1.19.2.
