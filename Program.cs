using BtSend.Protocol;
using InTheHand.Net;
using InTheHand.Net.Bluetooth;
using InTheHand.Net.Sockets;

namespace BtSend;

internal static class Program
{
    private const int Success = 0;
    private const int UsageError = 2;
    private const int TransferFailed = 5;
    private const int TransferTimeoutMs = 60_000;

    private static int Main(string[] args)
    {
        if (args.Length == 1 && IsOption(args[0], "-h", "--help", "/?"))
        {
            PrintUsage();
            return Success;
        }

        if (args.Length != 2)
        {
            PrintUsage();
            return UsageError;
        }

        var filePath = Path.GetFullPath(args[0]);
        var target = args[1].Trim();
        if (!File.Exists(filePath))
        {
            Console.Error.WriteLine($"bt-send: file not found: {filePath}");
            return UsageError;
        }

        if (target.Length == 0)
        {
            Console.Error.WriteLine("bt-send: target device name/address cannot be empty.");
            return UsageError;
        }

        using var stop = new CancellationTokenSource();
        BluetoothClient? activeClient = null;
        ConsoleCancelEventHandler cancelHandler = (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            stop.Cancel();
            activeClient?.Close();
        };
        Console.CancelKeyPress += cancelHandler;

        try
        {
            return SendToReceiver(filePath, target, stop.Token, client => activeClient = client);
        }
        catch (OperationCanceledException)
        {
            Console.Error.WriteLine("bt-send: cancelled.");
            return TransferFailed;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"bt-send: {ex.Message}");
            return TransferFailed;
        }
        finally
        {
            Console.CancelKeyPress -= cancelHandler;
        }
    }

    private static int SendToReceiver(
        string filePath,
        string target,
        CancellationToken cancellationToken,
        Action<BluetoothClient?> setActiveClient)
    {
        using var discoveryClient = new BluetoothClient();
        var devices = discoveryClient.DiscoverDevices(255);
        var normalizedAddress = NormalizeAddress(target);
        var matches = devices
            .Where(device => MatchesDevice(device, target, normalizedAddress))
            .GroupBy(device => device.DeviceAddress)
            .Select(group => group.First())
            .ToList();

        if (matches.Count == 0)
        {
            Console.Error.WriteLine($"bt-send: Bluetooth device not found: {target}");
            return TransferFailed;
        }

        if (matches.Count > 1)
        {
            Console.Error.WriteLine($"bt-send: multiple Bluetooth devices match: {target}");
            return TransferFailed;
        }

        var device = matches[0];
        using var client = new BluetoothClient();
        setActiveClient(client);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var endpoint = new BluetoothEndPoint(
                device.DeviceAddress,
                CustomBluetooth.ServiceUuid,
                CustomBluetooth.RfcommChannel);
            client.Connect(endpoint);

            using var stream = client.GetStream();
            var request = new ObexWebRequest(
                new Uri($"obex:///{Uri.EscapeDataString(Path.GetFileName(filePath))}"),
                stream)
            {
                Timeout = TransferTimeoutMs
            };
            request.ReadFile(filePath);

            Console.WriteLine($"Sending \"{filePath}\" to \"{device.DeviceName}\" ({FormatAddress(device.DeviceAddress)})...");
            using var response = (ObexWebResponse)request.GetResponse();
            cancellationToken.ThrowIfCancellationRequested();
            Console.WriteLine($"Transfer completed: {response.StatusCode}");
            return Success;
        }
        finally
        {
            setActiveClient(null);
        }
    }

    private static bool MatchesDevice(BluetoothDeviceInfo device, string target, string? normalizedAddress)
    {
        return (normalizedAddress is not null && NormalizeAddress(device.DeviceAddress.ToString()) == normalizedAddress)
            || string.Equals(device.DeviceName, target, StringComparison.OrdinalIgnoreCase);
    }

    private static string? NormalizeAddress(string value)
    {
        var compact = new string(value.Where(Uri.IsHexDigit).ToArray()).ToUpperInvariant();
        return compact.Length == 12 ? compact : null;
    }

    private static string FormatAddress(BluetoothAddress address)
    {
        var compact = NormalizeAddress(address.ToString()) ?? address.ToString();
        return compact.Length == 12
            ? string.Join(':', Enumerable.Range(0, 6).Select(i => compact.Substring(i * 2, 2)))
            : compact;
    }

    private static bool IsOption(string arg, params string[] names)
    {
        return names.Any(name => string.Equals(arg, name, StringComparison.OrdinalIgnoreCase));
    }

    private static void PrintUsage()
    {
        Console.Error.WriteLine("Usage:");
        Console.Error.WriteLine("  bt-send <file> <target-device-name-or-address>");
    }
}
