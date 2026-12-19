using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace MixLib.Device;

// Windows file IDs are comparable while the original handle stays open.
public readonly record struct DeviceFileIdentity(uint Volume, ulong Index)
{
	public static DeviceFileIdentity Read(SafeFileHandle handle, out uint links)
	{
		if (!GetFileInformationByHandle(handle, out var info))
			throw new IOException("Cannot identify the device file.", new Win32Exception());

		if (info.High == 0 && info.Low == 0)
			throw new IOException("The filesystem did not provide a usable file identifier.");

		links = info.Links;
		return new(info.Volume, ((ulong)info.High << 32) | info.Low);
	}

	// Check and remove the same directory entry without a second path lookup.
	public void DeleteVerifiedBackup(string path)
	{
		const uint deleteAccess = 0x10000;
		const uint openReparsePoint = 0x00200000;
		using var backup = CreateFileW(path, deleteAccess, FileShare.Read, IntPtr.Zero,
			FileMode.Open, openReparsePoint, IntPtr.Zero);
		if (backup.IsInvalid)
			throw new IOException("Cannot open the displaced file.", new Win32Exception());

		if (Read(backup, out _) != this)
			throw new IOException("Another file replaced the original during publication.");

		const int fileDispositionInfo = 4;
		byte delete = 1;
		if (!SetFileInformationByHandle(backup, fileDispositionInfo, ref delete, sizeof(byte)))
			throw new IOException("Cannot remove the verified backup.", new Win32Exception());
	}

	internal static string CoordinationKey(string path)
	{
		// Metadata access works even when an active device has the file open for writing.
		using var file = OpenMetadata(path);
		if (!file.IsInvalid && GetFileInformationByHandle(file, out var info))
		{
			if (info.Links > 1)
				return $"id:{info.Volume}:{info.High}:{info.Low}";

			if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
				path = File.ResolveLinkTarget(path, true)?.FullName ?? path;
		}

		// Parent identity stays stable across creation and replacement, including junctions.
		string parent = Path.GetDirectoryName(path);
		if (string.IsNullOrEmpty(parent))
			return path;

		using var directory = OpenMetadata(parent);
		return !directory.IsInvalid && GetFileInformationByHandle(directory, out var folder)
			? $"dir:{folder.Volume}:{folder.High}:{folder.Low}:{Path.GetFileName(path)}"
			: path;
	}

	private static SafeFileHandle OpenMetadata(string path)
		=> CreateFileW(path, 0, FileShare.ReadWrite | FileShare.Delete, IntPtr.Zero,
			FileMode.Open, 0x02000000 /* FILE_FLAG_BACKUP_SEMANTICS for directories */, IntPtr.Zero);

	[StructLayout(LayoutKind.Sequential)]
	private struct FileInformation
	{
		public uint Attributes;
		public System.Runtime.InteropServices.ComTypes.FILETIME Created, Accessed, Written;
		public uint Volume, SizeHigh, SizeLow, Links, High, Low;
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
	private static extern SafeFileHandle CreateFileW(string path, uint access, FileShare share,
		IntPtr security, FileMode mode, uint flags, IntPtr template);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool SetFileInformationByHandle(SafeFileHandle handle, int type, ref byte value, uint size);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileInformation information);
}
