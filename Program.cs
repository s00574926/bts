using InTheHand.Net;
using InTheHand.Net.Bluetooth;
using InTheHand.Net.Sockets;

namespace BtSend;

internal static class Program
{
    private const int Success = 0;
    private const int UsageError = 2;
    private const int DeviceNotFound = 3;
    private const int AmbiguousDevice = 4;
    private const int TransferFailed = 5;

    private static int Main(string[] args)
    {
        try
        {
            return Run(args);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"bt-send: {ex.Message}");
            return TransferFailed;
        }
    }

    private static int Run(string[] args)
    {
        if (args.Length == 0 || HasOption(args, "-h", "--help", "/?"))
        {
            PrintUsage();
            return args.Length == 0 ? UsageError : Success;
        }

        if (args.Length == 1 && IsOption(args[0], "--list", "list"))
        {
            return ListDevices();
        }

        var timeoutMs = 60_000;
        var positional = new List<string>();

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (IsOption(arg, "--timeout"))
            {
                if (i + 1 >= args.Length || !int.TryParse(args[++i], out var seconds) || seconds <= 0)
                {
                    Console.Error.WriteLine("bt-send: --timeout requires a positive number of seconds.");
                    return UsageError;
                }

                timeoutMs = checked(seconds * 1000);
                continue;
            }

            positional.Add(arg);
        }

        if (positional.Count != 2)
        {
            PrintUsage();
            return UsageError;
        }

        var filePath = Path.GetFullPath(positional[0]);
        var target = positional[1].Trim();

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

        using var client = new BluetoothClient();
        var deviceResult = FindDevice(client, target);
        if (deviceResult.ExitCode != Success)
        {
            return deviceResult.ExitCode;
        }

        var device = deviceResult.Device!;
        var remoteName = Path.GetFileName(filePath);

        Console.WriteLine($"Sending \"{filePath}\" to \"{device.DeviceName}\" ({FormatAddress(device.DeviceAddress)})...");

        var request = new ObexWebRequest(device.DeviceAddress, remoteName)
        {
            Timeout = timeoutMs
        };
        request.ReadFile(filePath);

        using var response = (ObexWebResponse)request.GetResponse();
        Console.WriteLine($"Transfer completed: {response.StatusCode}");
        return Success;
    }

    private static int ListDevices()
    {
        using var client = new BluetoothClient();
        var devices = Discover(client);

        if (devices.Count == 0)
        {
            Console.WriteLine("No remembered, authenticated, or discoverable Bluetooth devices found.");
            return Success;
        }

        foreach (var device in devices.OrderBy(d => d.DeviceName, StringComparer.OrdinalIgnoreCase))
        {
            var flags = new List<string>();
            if (device.Authenticated)
            {
                flags.Add("paired");
            }

            if (device.Connected)
            {
                flags.Add("connected");
            }

            var suffix = flags.Count == 0 ? string.Empty : $" [{string.Join(", ", flags)}]";
            Console.WriteLine($"{device.DeviceName}\t{FormatAddress(device.DeviceAddress)}{suffix}");
        }

        return Success;
    }

    private static DeviceLookup FindDevice(BluetoothClient client, string target)
    {
        var devices = Discover(client);

        var addressTarget = NormalizeAddress(target);
        var matches = devices
            .Where(d => MatchesDevice(d, target, addressTarget))
            .GroupBy(d => d.DeviceAddress)
            .Select(g => g.First())
            .ToList();

        if (matches.Count == 0)
        {
            Console.Error.WriteLine($"bt-send: Bluetooth device not found: {target}");
            Console.Error.WriteLine("Run `bt-send --list` to see visible devices. The target may need to be paired or discoverable.");
            return new DeviceLookup(null, DeviceNotFound);
        }

        if (matches.Count > 1)
        {
            Console.Error.WriteLine($"bt-send: multiple Bluetooth devices match: {target}");
            foreach (var match in matches)
            {
                Console.Error.WriteLine($"  {match.DeviceName}\t{FormatAddress(match.DeviceAddress)}");
            }

            Console.Error.WriteLine("Use the full device name or Bluetooth address.");
            return new DeviceLookup(null, AmbiguousDevice);
        }

        return new DeviceLookup(matches[0], Success);
    }

    private static IReadOnlyCollection<BluetoothDeviceInfo> Discover(BluetoothClient client)
    {
        const int maxDevices = 255;
        return client.DiscoverDevices(maxDevices);
    }

    private static bool MatchesDevice(BluetoothDeviceInfo device, string target, string? normalizedAddress)
    {
        if (normalizedAddress is not null && NormalizeAddress(device.DeviceAddress.ToString()) == normalizedAddress)
        {
            return true;
        }

        return string.Equals(device.DeviceName, target, StringComparison.OrdinalIgnoreCase);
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

    private static bool HasOption(IEnumerable<string> args, params string[] names)
    {
        return args.Any(arg => IsOption(arg, names));
    }

    private static bool IsOption(string arg, params string[] names)
    {
        return names.Any(name => string.Equals(arg, name, StringComparison.OrdinalIgnoreCase));
    }

    private static void PrintUsage()
    {
        Console.Error.WriteLine("Usage:");
        Console.Error.WriteLine("  bt-send --list");
        Console.Error.WriteLine("  bt-send [--timeout <seconds>] <file> <device-name-or-address>");
        Console.Error.WriteLine();
        Console.Error.WriteLine("Examples:");
        Console.Error.WriteLine("  bt-send --list");
        Console.Error.WriteLine("  bt-send C:\\Temp\\photo.jpg \"Pixel 9\"");
        Console.Error.WriteLine("  bt-send --timeout 120 C:\\Temp\\photo.jpg 00:11:22:33:44:55");
    }

    private sealed record DeviceLookup(BluetoothDeviceInfo? Device, int ExitCode);
}
