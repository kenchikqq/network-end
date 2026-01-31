using System;
using System.IO;
using System.Text;

namespace networ1._1;

public static class MessageHelper
{
    private const int MaxMessageSize = 1024 * 1024;

    public static void SendMessage(Stream stream, string message)
    {
        if (string.IsNullOrEmpty(message)) return;

        byte[] data = Encoding.UTF8.GetBytes(message);
        byte[] lengthBytes = BitConverter.GetBytes(data.Length);

        stream.Write(lengthBytes, 0, 4);
        stream.Write(data, 0, data.Length);
        stream.Flush();
    }

    public static string? ReceiveMessage(Stream stream)
    {
        byte[] lengthBytes = new byte[4];
        int read = 0;
        while (read < 4)
        {
            int n = stream.Read(lengthBytes, read, 4 - read);
            if (n == 0) return null;
            read += n;
        }

        int length = BitConverter.ToInt32(lengthBytes, 0);
        if (length <= 0 || length > MaxMessageSize)
            throw new InvalidOperationException($"Некорректная длина: {length}");

        byte[] data = new byte[length];
        read = 0;
        while (read < length)
        {
            int n = stream.Read(data, read, length - read);
            if (n == 0) return null;
            read += n;
        }

        return Encoding.UTF8.GetString(data);
    }
}
