# Device library

Ready-made register lists for BlueModbus Scanner. The application shows them in **Open list → Device library…** and keeps a copy on the PC, so they work without internet afterwards.

The files here were made from the vendors' documents (the link is in each file, on the `#Source` line). They have not all been tried on a real device, so compare a value or two with the device's display before relying on them.

## Add a device

1. In BlueModbus Scanner, put the device's registers in the list and select them.
2. **Open list → Device library… → Share a device…** asks for the vendor and model and writes the file. It leaves out the connection, the slave ID and the group.
3. Check that no register name contains a client or site name: this library is public.
4. [Upload the file here](https://github.com/gabrielbaraboi/BlueModbusScanner/upload/main/devices). Without write access, GitHub turns it into a pull request.

`index.txt` is written by itself after the upload (Actions → Device library index). The application sees the new device at the next **Refresh**, usually within a few minutes.

## File format

Text, separated by tabs, the same as a list saved from the application, plus these lines at the top:

| Line | Meaning |
| --- | --- |
| `#Vendor`, `#Model` | what the application shows |
| `#Settings` | factory serial settings, e.g. `9600 8N1` |
| `#Source` | web address of the document it was made from |

Addresses are 0-based. The area is 1 = coil, 2 = discrete input, 3 = holding register, 4 = input register.
