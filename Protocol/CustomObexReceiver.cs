using System.Buffers.Binary;
using System.Text;

namespace BtSend.Protocol;

internal static class CustomObexReceiver
{
    private const byte Connect = 0x80;
    private const byte Disconnect = 0x81;
    private const byte Put = 0x02;
    private const byte PutFinal = 0x82;
    private const byte Success = 0xA0;
    private const byte Continue = 0x90;
    private const byte BadRequest = 0xC0;
    private const int MaxPacketLength = 0xFFFE;
    private const long MaxFileLength = 4L * 1024 * 1024 * 1024 - 1;

    internal static string Receive(Stream stream, string outputDirectory)
    {
        if (stream.CanTimeout)
        {
            stream.ReadTimeout = 60_000;
            stream.WriteTimeout = 60_000;
        }

        var connect = ReadPacket(stream);
        if (connect.Opcode != Connect || connect.Bytes.Length < 7)
        {
            SendResponse(stream, BadRequest);
            throw new InvalidDataException("The client did not start with an OBEX CONNECT request.");
        }

        SendConnectResponse(stream);

        Directory.CreateDirectory(outputDirectory);
        var tempPath = Path.Combine(outputDirectory, $".bt-receive-{Guid.NewGuid():N}.tmp");
        string? requestedName = null;
        long? declaredLength = null;
        long receivedLength = 0;

        try
        {
            using (var output = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                while (true)
                {
                    var packet = ReadPacket(stream);
                    if (packet.Opcode == Disconnect)
                    {
                        SendResponse(stream, Success);
                        throw new InvalidDataException("The client disconnected before completing the file.");
                    }

                    if (packet.Opcode is not Put and not PutFinal)
                    {
                        SendResponse(stream, BadRequest);
                        throw new InvalidDataException($"Unsupported OBEX opcode 0x{packet.Opcode:X2}.");
                    }

                    ParseHeaders(packet.Bytes.AsSpan(3), ref requestedName, ref declaredLength, output, ref receivedLength);
                    var final = packet.Opcode == PutFinal || HasEndOfBody(packet.Bytes.AsSpan(3));
                    if (!final)
                    {
                        SendResponse(stream, Continue);
                        continue;
                    }

                    if (declaredLength is not null && declaredLength.Value != receivedLength)
                    {
                        SendResponse(stream, BadRequest);
                        throw new InvalidDataException($"OBEX length mismatch: declared {declaredLength.Value}, received {receivedLength}.");
                    }

                    output.Flush(flushToDisk: true);
                    SendResponse(stream, Success);
                    break;
                }
            }

            var safeName = MakeSafeFileName(requestedName);
            var destination = GetUniqueDestination(outputDirectory, safeName);
            File.Move(tempPath, destination);
            return destination;
        }
        catch
        {
            TryDelete(tempPath);
            throw;
        }
    }

    private static void ParseHeaders(
        ReadOnlySpan<byte> headers,
        ref string? requestedName,
        ref long? declaredLength,
        FileStream output,
        ref long receivedLength)
    {
        var offset = 0;
        while (offset < headers.Length)
        {
            var id = headers[offset++];
            var kind = id & 0xC0;
            if (kind is 0x00 or 0x40)
            {
                if (offset + 2 > headers.Length)
                {
                    throw new InvalidDataException("Truncated OBEX byte-sequence header.");
                }

                var length = BinaryPrimitives.ReadUInt16BigEndian(headers.Slice(offset, 2));
                offset += 2;
                if (length < 3 || offset + length - 3 > headers.Length)
                {
                    throw new InvalidDataException("Invalid OBEX header length.");
                }

                var value = headers.Slice(offset, length - 3);
                if (id == 0x01)
                {
                    requestedName = DecodeObexUnicode(value);
                }

                if (id is 0x48 or 0x49)
                {
                    WriteBody(value, output, ref receivedLength);
                }

                offset += length - 3;
                continue;
            }

            if (kind == 0x80)
            {
                if (offset >= headers.Length)
                {
                    throw new InvalidDataException("Truncated OBEX byte header.");
                }

                offset++;
                continue;
            }

            if (kind == 0xC0)
            {
                if (offset + 4 > headers.Length)
                {
                    throw new InvalidDataException("Truncated OBEX four-byte header.");
                }

                var value = BinaryPrimitives.ReadUInt32BigEndian(headers.Slice(offset, 4));
                if (id == 0xC3)
                {
                    if (value > MaxFileLength)
                    {
                        throw new InvalidDataException("The requested file is too large.");
                    }

                    declaredLength = value;
                }

                offset += 4;
                continue;
            }

            throw new InvalidDataException($"Unsupported OBEX header 0x{id:X2}.");
        }
    }

    private static void WriteBody(ReadOnlySpan<byte> body, FileStream output, ref long receivedLength)
    {
        receivedLength = checked(receivedLength + body.Length);
        if (receivedLength > MaxFileLength)
        {
            throw new InvalidDataException("The received file is too large.");
        }

        output.Write(body);
    }

    private static bool HasEndOfBody(ReadOnlySpan<byte> headers)
    {
        var offset = 0;
        while (offset < headers.Length)
        {
            var id = headers[offset++];
            var kind = id & 0xC0;
            if (kind is 0x00 or 0x40)
            {
                if (offset + 2 > headers.Length)
                {
                    return false;
                }

                var length = BinaryPrimitives.ReadUInt16BigEndian(headers.Slice(offset, 2));
                if (length < 3 || offset + length - 1 > headers.Length)
                {
                    return false;
                }

                if (id == 0x49)
                {
                    return true;
                }

                offset += length - 1;
            }
            else if (kind == 0x80)
            {
                offset++;
            }
            else if (kind == 0xC0)
            {
                offset += 4;
            }
            else
            {
                return false;
            }
        }

        return false;
    }

    private static string DecodeObexUnicode(ReadOnlySpan<byte> value)
    {
        var text = Encoding.BigEndianUnicode.GetString(value);
        return text.TrimEnd('\0');
    }

    private static string MakeSafeFileName(string? requestedName)
    {
        var name = string.IsNullOrWhiteSpace(requestedName) ? "received.bin" : Path.GetFileName(requestedName);
        if (name.Length == 0 || name is "." or ".." || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            return "received.bin";
        }

        return name;
    }

    private static string GetUniqueDestination(string outputDirectory, string fileName)
    {
        var destination = Path.Combine(outputDirectory, fileName);
        if (!File.Exists(destination))
        {
            return destination;
        }

        var stem = Path.GetFileNameWithoutExtension(fileName);
        var extension = Path.GetExtension(fileName);
        for (var index = 1; ; index++)
        {
            destination = Path.Combine(outputDirectory, $"{stem} ({index}){extension}");
            if (!File.Exists(destination))
            {
                return destination;
            }
        }
    }

    private static ObexPacket ReadPacket(Stream stream)
    {
        var prefix = new byte[3];
        ReadExactly(stream, prefix);
        var length = BinaryPrimitives.ReadUInt16BigEndian(prefix.AsSpan(1, 2));
        if (length < 3 || length > MaxPacketLength)
        {
            throw new InvalidDataException($"Invalid OBEX packet length {length}.");
        }

        var packet = new byte[length];
        prefix.CopyTo(packet, 0);
        ReadExactly(stream, packet.AsSpan(3));
        return new ObexPacket(packet[0], packet);
    }

    private static void SendConnectResponse(Stream stream)
    {
        var response = new byte[] { Success, 0x00, 0x07, 0x10, 0x00, 0xFF, 0xFE };
        stream.Write(response);
        stream.Flush();
    }

    private static void SendResponse(Stream stream, byte opcode)
    {
        stream.Write(new byte[] { opcode, 0x00, 0x03 });
        stream.Flush();
    }

    private static void ReadExactly(Stream stream, Span<byte> buffer)
    {
        while (!buffer.IsEmpty)
        {
            var read = stream.Read(buffer);
            if (read == 0)
            {
                throw new EndOfStreamException("The Bluetooth connection closed unexpectedly.");
            }

            buffer = buffer[read..];
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch
        {
            // Preserve the original transfer error.
        }
    }

    private readonly record struct ObexPacket(byte Opcode, byte[] Bytes);
}
