<img src="docs/img/icon.png" width="72" align="left" alt="">

# BlueModbus Scanner

Find, read, write, chart and decode Modbus RTU, Modbus TCP and RTU over TCP from a single Windows application. It also has a slave simulator, a serial / TCP / UDP terminal, a frame parser and a HEX converter.

**[Download the latest version](../../releases/latest)** · Windows 10 / 11 · English and Romanian · [What's new](CHANGELOG.md)

![Read / write: grouped registers, limits, details panel](docs/img/read-write.png)

## What it does

### Read and write

- Holding and input registers, coils and discrete inputs, in one table, from any number of slave IDs.
- INT16, UINT16, INT32, UINT32, INT64, UINT64, FLOAT32, FLOAT64, HEX, BIN and BOOL, with every byte order.
- Addresses the way you have them: 0-based, hex, Modicon (`40001`) or PLC names (`HD0`, `D100`, `M10.3`) for Xinje, Delta and Kinco.
- Nearby registers are grouped into a single request; IDs that do not respond are skipped for a while, so the rest stays fast.
- Write straight from the table, with confirmation and read-back. **Read only** blocks every write.
- Scale by factor or range (`0…27648 → 0…10`), units, states (`0=Off, 1=On, 2=Fault`), named bits, normal limits.
- Write lists: a set of values for one or more devices, verified after each write, with a restore of the previous values.
- **Device library**: ready-made register lists for energy meters; choose the device and the slave ID. [Add yours](devices/README.md).
- Import from Excel or CSV, export the register map and the values read.

### Find devices and registers

- Searches slave IDs over every combination of baud rate and parity, or on an IP, or a whole network for open Modbus ports.
- Finds which registers exist on a device and shows them in several data types at once.
- **Find the type from the value**: enter what the device display shows and get the matching type, byte order and scale.
- Reads the vendor, model and version from devices that support it (FC43).

![Device library: meters and their registers](docs/img/device-library.png)

![Find devices: ID map and results](docs/img/find-devices.png)

### Chart and logging

Live chart with two axes, zoom, limits and export as an image. The last 7 days stay on the chart after the application is closed. CSV logging of all registers or only those on the chart.

![Chart with two axes and the normal range](docs/img/chart.png)

### See what is wrong

- **Why doesn't it work?** lists the probable causes of an error, with buttons that check them.
- **Link diagram** shows where the link breaks: PC, gateway or a single device.
- **Line test** reads the same register hundreds of times and tells how good the line is.
- Statistics for each slave ID: timeouts, CRC errors, exceptions, response times.
- **Line summary** listens to a line where a PLC or SCADA already talks: which IDs it asks, who answers, who does not and how fast.
- Every frame, coloured and decoded field by field.

![Link diagram: ID 7 does not respond](docs/img/link-diagram.png)

![Line summary: what the master asks and who answers](docs/img/line-summary.png)

### Simulate a slave

Turn the PC into a Modbus device on TCP, RTU over TCP or a COM port, to test a SCADA, an HMI or a PLC without the real equipment. Values can be fixed or simulated (ramp, sine, random, counter, toggle), and you can simulate faults: no response, delay, exceptions.

### Large display

Up to 12 values in large digits or gauges, readable from a distance during commissioning.

![Large display with gauges](docs/img/large-display.png)

## Install

| File | For |
| --- | --- |
| `BlueModbusScanner_Setup_….exe` | Normal installation, only for your user, no administrator rights |
| `BlueModbusScanner_v…_portabil.zip` | Portable: unzip and start the exe |

It needs only .NET Framework 4, which is already part of Windows. The application is not digitally signed, so Windows may show “Windows protected your PC”: choose **More info → Run anyway**.

The application checks for a new version once a day and can update itself; nothing is installed without you.

## First steps

1. Choose the connection in the top bar (COM port or IP) and press **Connect**. If you do not know the settings, use **Recent → Connection assistant**.
2. Add registers with **+ Add…**, or paste them from Excel with Ctrl+V.
3. Press **F5** to start reading.

| Keys | |
| --- | --- |
| Ctrl+K | Find any command or register |
| Ctrl+1 … Ctrl+9 | Go to a tab |
| F5 / F6 | Read continuously / once |
| Ctrl+Enter | Write to the selected register |
| Ctrl+I | Details panel |
| F11 | Large display |
| Ctrl+Z / Ctrl+Y | Undo / redo |

The interface language is in **?** (About). The PDF manual is in Romanian for now; an English one is planned.

> [!WARNING]
> This is a test and diagnostics tool, not a professional product. It is not certified and has no warranty. Do not use it to control or permanently monitor an installation, and check the address and the value before every write: registers are changed directly in the device.

## Source code

C# WinForms on .NET Framework 4, without external libraries. `src/build.bat` compiles it on any Windows, without Visual Studio. More in [docs/SOURCE.md](docs/SOURCE.md).

Author: Gabriel Baraboi
