# bt-send

Command-line Bluetooth OBEX Object Push sender for Windows.

## Usage

```powershell
bt-send --list
bt-send [--timeout <seconds>] <file> <device-name-or-address>
```

Examples:

```powershell
bt-send --list
bt-send C:\Temp\photo.jpg "Pixel 9"
bt-send --timeout 120 C:\Temp\photo.jpg 00:11:22:33:44:55
```

The target device must support Bluetooth OBEX Object Push and may still prompt
the user to accept the file.

## Build

```powershell
dotnet restore
dotnet publish -c Release -r win-x64
```

The single-file executable is written under:

```text
bin\Release\net9.0-windows10.0.19041\win-x64\publish\bt-send.exe
```
