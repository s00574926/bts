# bt-send

Command-line Bluetooth OBEX sender and receiver for Windows.

This project uses a private, hardcoded RFCOMM endpoint rather than the standard
Bluetooth File Transfer/Object Push service:

- Service UUID: `7b7e4f5a-4f1a-4c7f-9f6d-3d9d0d7c2b61`
- RFCOMM channel: `17`

## Usage

```powershell
bt-send <file> <target-device-name-or-address>
bt-receive
```

Examples:

```powershell
bt-send C:\Temp\photo.jpg "Pixel 9"
bt-send C:\Temp\photo.jpg 00:11:22:33:44:55
bt-receive
```

`bt-receive` continuously waits for files and saves them in its current working
directory. Press Ctrl+C to stop either CLI. Both endpoints must run these
applications, and the devices must be paired.
Standard Bluetooth file-transfer applications will not use this private service.

## Build

```powershell
dotnet restore
dotnet publish -c Release -r win-x64
dotnet publish BtReceive\BtReceive.csproj -c Release -r win-x64
```

The single-file executable is written under:

```text
bin\Release\net9.0-windows10.0.19041\win-x64\publish\bt-send.exe
BtReceive\bin\Release\net9.0-windows10.0.19041\win-x64\publish\bt-receive.exe
```
