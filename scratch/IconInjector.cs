using System;
using System.IO;
using System.Runtime.InteropServices;

public class IconInjector
{
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr BeginUpdateResource(string pFileName, bool bDeleteExistingResources);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool UpdateResource(IntPtr hUpdate, IntPtr lpType, IntPtr lpName, ushort wLanguage, byte[] lpData, uint cbData);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool EndUpdateResource(IntPtr hUpdate, bool fDiscard);

    private static readonly IntPtr RT_ICON = (IntPtr)3;
    private static readonly IntPtr RT_GROUP_ICON = (IntPtr)14;

    public static void Main(string[] args)
    {
        string exePath = @"e:\github\filebrowser-master\filebrowser.exe";
        string icoPath = @"e:\github\filebrowser-master\app.ico";

        if (!File.Exists(exePath) || !File.Exists(icoPath))
        {
            Console.WriteLine("File not found.");
            return;
        }

        byte[] icoBytes = File.ReadAllBytes(icoPath);
        if (icoBytes.Length < 6) return;

        ushort reserved = BitConverter.ToUInt16(icoBytes, 0);
        ushort type = BitConverter.ToUInt16(icoBytes, 2);
        ushort count = BitConverter.ToUInt16(icoBytes, 4);

        if (type != 1 || count == 0) return;

        IntPtr hUpdate = BeginUpdateResource(exePath, false);
        if (hUpdate == IntPtr.Zero)
        {
            Console.WriteLine("BeginUpdateResource failed.");
            return;
        }

        int dirHeaderSize = 6 + count * 14;
        int groupHeaderSize = 6 + count * 14;
        byte[] groupIconData = new byte[groupHeaderSize];

        Array.Copy(icoBytes, 0, groupIconData, 0, 6);

        int icoOffset = 6;
        int groupOffset = 6;

        for (ushort i = 0; i < count; i++)
        {
            byte width = icoBytes[icoOffset];
            byte height = icoBytes[icoOffset + 1];
            byte colorCount = icoBytes[icoOffset + 2];
            byte reservedByte = icoBytes[icoOffset + 3];
            ushort planes = BitConverter.ToUInt16(icoBytes, icoOffset + 4);
            ushort bitCount = BitConverter.ToUInt16(icoBytes, icoOffset + 6);
            uint bytesInRes = BitConverter.ToUInt32(icoBytes, icoOffset + 8);
            uint imageOffset = BitConverter.ToUInt32(icoBytes, icoOffset + 12);

            ushort iconId = (ushort)(i + 1);

            groupIconData[groupOffset] = width;
            groupIconData[groupOffset + 1] = height;
            groupIconData[groupOffset + 2] = colorCount;
            groupIconData[groupOffset + 3] = reservedByte;
            Array.Copy(BitConverter.GetBytes(planes), 0, groupIconData, groupOffset + 4, 2);
            Array.Copy(BitConverter.GetBytes(bitCount), 0, groupIconData, groupOffset + 6, 2);
            Array.Copy(BitConverter.GetBytes(bytesInRes), 0, groupIconData, groupOffset + 8, 4);
            Array.Copy(BitConverter.GetBytes(iconId), 0, groupIconData, groupOffset + 12, 2);

            byte[] iconImageData = new byte[bytesInRes];
            Array.Copy(icoBytes, (int)imageOffset, iconImageData, 0, (int)bytesInRes);

            UpdateResource(hUpdate, RT_ICON, (IntPtr)iconId, 0, iconImageData, bytesInRes);

            icoOffset += 16;
            groupOffset += 14;
        }

        UpdateResource(hUpdate, RT_GROUP_ICON, (IntPtr)1, 0, groupIconData, (uint)groupHeaderSize);
        bool success = EndUpdateResource(hUpdate, false);

        if (success)
        {
            Console.WriteLine("Successfully injected icon into filebrowser.exe!");
        }
        else
        {
            Console.WriteLine("EndUpdateResource failed.");
        }
    }
}
