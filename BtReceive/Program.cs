using BtSend.Protocol;
using InTheHand.Net.Sockets;

namespace BtReceive;

internal static class Program
{
    private const int Success = 0;
    private const int UsageError = 2;
    private const int ReceiveFailed = 5;

    private static int Main(string[] args)
    {
        if (args.Length == 1 && (args[0] is "-h" or "--help" or "/?"))
        {
            PrintUsage();
            return Success;
        }

        if (args.Length != 0)
        {
            PrintUsage();
            return UsageError;
        }

        var outputDirectory = Environment.CurrentDirectory;

        try
        {
            using var listener = new BluetoothListener(
                CustomBluetooth.ServiceUuid,
                CustomBluetooth.CreateServiceRecord());
            listener.Start();
            using var stop = new CancellationTokenSource();
            Console.CancelKeyPress += (_, eventArgs) =>
            {
                eventArgs.Cancel = true;
                if (stop.IsCancellationRequested)
                {
                    return;
                }

                stop.Cancel();
                listener.Stop();
            };

            Console.WriteLine($"Listening for {CustomBluetooth.ServiceName}.");
            Console.WriteLine($"Service UUID: {CustomBluetooth.ServiceUuid}");
            Console.WriteLine($"RFCOMM channel: {CustomBluetooth.RfcommChannel}");
            Console.WriteLine($"Output directory: {outputDirectory}");
            Console.WriteLine("Press Ctrl+C to stop.");

            while (!stop.IsCancellationRequested)
            {
                try
                {
                    using var client = listener.AcceptBluetoothClient();
                    using var stream = client.GetStream();
                    var destination = CustomObexReceiver.Receive(stream, outputDirectory);
                    Console.WriteLine($"Received: {destination}");
                }
                catch (Exception) when (stop.IsCancellationRequested)
                {
                    break;
                }
            }

            Console.WriteLine("Stopped.");
            return Success;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"bt-receive: {ex.Message}");
            return ReceiveFailed;
        }
    }

    private static void PrintUsage()
    {
        Console.Error.WriteLine("Usage:");
        Console.Error.WriteLine("  bt-receive");
    }
}
