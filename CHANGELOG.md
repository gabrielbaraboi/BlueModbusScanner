# Changelog

## 1.21.1 – 23 December 2026

- “Device library…” has its own button in Read / write, next to “Open list”, and on the empty list.

## 1.21.0 – 23 December 2026

- Terminal → “Line summary…”: listens to a line where a master already talks and shows which IDs it asks, who answers, who does not, how fast, and which registers are read. It sends nothing.
- Device library: ready-made register lists, kept in this repository. Open list → “Device library…”, choose the device and the slave ID. It also works without internet after the first use.
- “Share a device…” makes a library file from your list, without the connection, slave ID and group.
- The chart keeps its history after the application is closed: the last 7 days, up to 50,000 values for each register. New time windows: 1 day and 7 days.
- “Clear chart” also clears the saved history.
- Link diagram: devices are drawn in parallel on the bus, so one that does not respond no longer seems to cut off the ones after it.

## 1.20.0 – 23 December 2026

- Interface in English and Romanian: “?” (About) → Language / Limba, or Ctrl+K. New users get the language of their Windows; existing users stay on Romanian.
- The installer follows the Windows language too.
- Ctrl+1…9 opens a tab directly, in the order on screen.
- What is new in an update is shown in the language of the interface.
- Source code, comments and repository files are now in English. The PDF manual is still in Romanian.

## 1.19.2 – 22 December 2026

- Test version for updating from the application. It works the same as 1.19.1.

## 1.19.1 – 22 December 2026

- Updates are looked up in the BlueModbusScanner GitHub repository.
- 1.19.0 looked at another address, so it cannot update itself: install 1.19.1 over it.

## 1.19.0 – 22 December 2026

- Once a day the application checks GitHub for a new version and announces it at the bottom right.
- “Install and restart”: downloads, verifies the files, closes, updates and starts again. The list and settings are kept.
- Works for the portable variant too.
- Check on demand from “?” (About) or Ctrl+K; the daily check can be turned off in About.
- The portable zip no longer contains the source code.

## 1.18.0 – 22 December 2026

- Link diagram: PC, adapter or gateway, devices, with the state of each and a written conclusion.
- Limits on the chart: the normal range in green.
- Chart: the scale settles smoothly, the end of the line pulses at every value, light fill for a single series.
- Coloured Traffic and Slave log: TX cyan, RX green, errors red.
- Register map in Find registers.
- Grouped results in Find devices: consecutive IDs with the same response share one row.
- Bits: the one that just changed has a border.
- Slave: rows read by the master blink briefly.
- Fewer decimals in the chart legend and in Details; the table still shows the full value.
- The Registers and Slave tables fill the width; the Stop icon is a solid red square.

## 1.17.1 – 22 December 2026

- The chart line is rounded. It passes through every value read and never exceeds the measured values.
- Slave: for bits, the simulation is only Fixed or Random, with Min 0 and Max 1.
- The type list depends on the area: only BOOL for coils and discrete inputs, no BOOL for registers (3x, 4x).
- Fixed: Find devices missed devices that respond slower than the timeout. It now recognizes the late response, raises the timeout and resumes.
- Fixed: buttons and lists cut at the panel edge in Chart, Registers and Parser.
- Fixed: the number on the Read / write tab (values outside the limits) was not visible, and the tab name moved when it appeared.
- Fixed: doubled × on the button that clears the filter.

## 1.17.0 – 22 December 2026

- Pulse on change: a changed value turns cyan and fades in 0.6 seconds.
- TX / RX next to the connection state, and a cycle bar until the next read.
- Write confirmation on the row: green if the device kept the value, red if not.
- Chart that flows smoothly while reading.
- ID map in the device search.
- Details panel on the right of the table (Ctrl+I).
- Bits: a column of squares and a name for each bit, saved in the list.
- Range bar under the value, for rows with limits.
- Gauges on the Large display.
- Compact, normal or spacious rows.
- Ctrl+K: finds any command or register.
- Animations can be turned off from Appearance and stop automatically over Remote Desktop.
- Fixed: the coloured bar on the left could stay after the value was back to normal.
- Fixed: at 150 % scaling the Find devices list went past the window.

## 1.16.0 – 22 December 2026

Covers stages 1.13 – 1.16, released together.

- Why doesn't it work?: the probable causes of an error, with buttons that check them.
- Snapshot: remembers the values and shows what changed since.
- Limits per row: leaving and returning to the range goes to History, with the time.
- Chart: wheel zoom, mouse scrolling, second axis, saving and copying as an image.
- Trend: a mini chart on every row, column hidden by default.
- Write list: a set of values for one or more IDs, with verification and restore.
- Device identification (FC43): vendor, model and version, for devices that support it.
- Connection assistant: at the first start and from Recent ▾.
- Collapsible groups in the table, by slave ID or by name, off by default.
- Fixed: “Duplicate for other IDs” lost the scale range, the decimals and the interval.
- Fixed: a row with a name starting with # disappeared from the list after a restart.

## 1.12.1 – 21 December 2026

- Fixed: with the “⚙ Reading” options open, a click on the main window sent the whole application behind other windows.

## 1.12.0 – 21 December 2026

- “Read only”: no write leaves the application, not from the table, the Write window or Modbus write frames in the Terminal.
- “Find the type from the value…”: enter what the device display shows and get the matching type, order, scale and address.
- “Line test…”: hundreds of reads in a row, errors, times and the probable cause.
- F1 opens the manual at the section of the open tab.
- Application icon in the BlueNote colours.

## 1.11.0 – 20 December 2026

- BlueNote colours: cyan #00b6ed, green #95c11e, red #e30413 and black.
- Black text on solid buttons, darker variants for coloured text on white, so everything stays readable.

## 1.10.2 – 20 December 2026

- The dark theme was removed: some Windows parts stayed white. The Large display (F11) keeps its own dark theme.

## 1.10.1 – 18 December 2026

- Fixed: after the dark theme and back, some columns kept a dark background.

## 1.10.0 – 18 December 2026

- Table: normal text, monospaced digits, larger bold value, unit in grey, thin lines, flat header.
- Row state: a dot in the Status column and a bar on the left, instead of pink rows.
- Flat buttons; the main action is solid.
- Windows scaling 125–150 %: lists, fields and columns grow with the text.
- Chart: subtle grid, legend on the right, vertical line under the mouse with a dot on each series.

## 1.9.5 – 18 December 2026

- Shorter, centred connection state on the right of the navigation.

## 1.9.4 – 18 December 2026

- TOOLS group (Parser, HEX) on the right; the main connection state is visible on any tab.
- Activity marks on tabs: errors, logging, search percent, Terminal connected, Slave started.
- Any tab except Read / write can be moved to a separate window.

## 1.9.3 – 18 December 2026

- Each navigation group in a bordered box; neighbouring tabs no longer move when one is selected.

## 1.9.2 – 18 December 2026

- The top bar always shows the connection of the open tab; Terminal and Slave have their own.
- Slave has its own group, SIMULATION.
- Fixed: when started on Terminal / Slave, the navigation showed Read / write.

## 1.9.1 – 18 December 2026

- Fixed: large empty space under the Connection bar and above the table.
- The top bar has the same height on all tabs.

## 1.9.0 – 18 December 2026

- Reading interval per row, saved in the .mbl file.
- Large display (F11): 1–12 large values, for a second monitor or a panel screen.
- Tabs grouped by workflow.

## 1.8.5 – 18 December 2026

- “Always write with FC16 / FC15”, for devices that do not accept FC06 / FC05.
- Retries on timeout (0…3), for noisy RS485 lines.
- Link summary and statistics for each slave ID: requests, timeouts, CRC, exceptions, response times.
- Range scale: 0…27648 → 0…10 or 4000;20000;0;100, for reading and writing.
- “Recent”: the last 8 successful connections, with names.
- A template can remember its connection.

## 1.8.4 – 18 December 2026

- Decimals column (auto or 0…6); values aligned to the right.
- Tooltips on fields and validation messages that tell what is right.
- “Rows ▾” button with “Columns…”.
- Click on “ID 3 does not respond”: show its rows, retry now, pause; id:3 in the filter.
- Reading options in a small window (⚙ Reading).
- The same Windows icons for the same actions.
- Slave table: Modicon, sorting, filter, Ctrl+Z / Ctrl+Y.

## 1.8.3 – 18 December 2026

- Ctrl+S saves to the open list, “*” in the title when changed; Ctrl+Shift+S = new template.
- Find devices: “Use and connect”.
- “+ Add” suggests the next address and remembers the type and order.
- Enter in IP, Port, COM or Baud connects.
- The empty table shows the first steps.
- The Write window reads back and shows what stayed in the device.

## 1.8.2 – 18 December 2026

- Status bar with time and colour by level; “History” with the last 200 events.
- Real link state: Port open / Communicating / no response.
- Write log (scrieri.log).

## 1.8.1 – 18 December 2026

- The list is saved automatically 2 seconds after any change.
- Safe file writing, with backup copies.
- A .mbl list opened by double-click goes to the existing window; an extra window keeps its own settings.
- Warning for slave ID 0 and 248…255.

## 1.8 – 17 December 2026

- The address can be written as Modicon (40001…) or as a PLC address (Xinje, Delta, Kinco).
- Writing straight from the table, on one or more rows; “Toggle coil”.
- “Interpret the value read”: the same bytes in all types and orders.
- Ctrl+Z / Ctrl+Y, filter (Ctrl+F), Unit column and lists of states.
- Import from Excel / CSV, export for SCADA and export of the values.
- Changed value in yellow, Min / Max, dead IDs skipped for 10 s, pause per row, “Read once” (F6).
- Automatic reconnection; port list with the adapter's name.

## 1.7 – 17 December 2026

- Editing several rows at once (Slave ID, Area, Type, Order, Scale, Chart).
- Byte order by type (AB / BA, ABCD / CDAB / BADC / DCBA, 8 letters for 64 bits).
- “Duplicate for other slave IDs” (Ctrl+D), sorting by clicking the header, keyboard shortcuts.
- The window remembers its position, size and last tab.

## 1.6 – 17 December 2026

- Slave simulator: Modbus TCP, RTU over TCP or RTU on COM, on one or more IDs.
- Simulation: Fixed, Ramp, Sine, Random, Counter, Toggle.
- The master's writes are visible; simulated faults (timeout, delay, exceptions).
- Log with decoded requests; functions 01–06, 08, 15, 16, 22, 23.

## 1.5

- “Save list” only asks for a name: lists become templates.

## 1.4

- The application is called BlueModbus Scanner; settings of the old Modbus Scanner are taken over.

## 1.3

- Windows installer; About window.

## 1.2.1

- Column widths follow Windows scaling and are remembered.

## 1.2

- Copying from the table; choosing columns.
- New tabs: Find registers and HEX converter.

## 1.0 – 1.1

- First version, as Modbus Scanner: an alternative to CAS Modbus Scanner, with Modbus RTU and TCP reading and writing and device discovery.
