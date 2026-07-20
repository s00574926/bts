using InTheHand.Net.Bluetooth;
using InTheHand.Net.Bluetooth.Sdp;

namespace BtSend.Protocol;

internal static class CustomBluetooth
{
    // This UUID and channel are part of the wire contract. Keep them identical
    // in the sender and receiver.
    internal static readonly Guid ServiceUuid = new("7b7e4f5a-4f1a-4c7f-9f6d-3d9d0d7c2b61");
    internal const int RfcommChannel = 17;
    internal const string ServiceName = "bt-send private OBEX";

    internal static ServiceRecord CreateServiceRecord()
    {
        var builder = new ServiceRecordBuilder
        {
            ProtocolType = BluetoothProtocolDescriptorType.Rfcomm,
            ServiceName = ServiceName,
            ProviderName = "bt-send",
            ServiceDescription = "Private OBEX file receiver"
        };
        builder.AddServiceClass(ServiceUuid);

        var record = builder.ServiceRecord;
        ServiceRecordHelper.SetRfcommChannelNumber(record, checked((byte)RfcommChannel));
        return record;
    }
}
