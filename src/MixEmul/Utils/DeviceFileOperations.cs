using System;
using System.IO;
using MixLib.Device;

namespace MixGui.Utils;

internal static class DeviceFileOperations
{
	internal static System.Threading.Lock.Scope BeginReplacement(FileBasedDevice device, bool readOnly, bool changesPending)
	{
		if (readOnly)
			throw new InvalidOperationException("The device is read-only.");
		if (changesPending)
			throw new InvalidOperationException("Save or revert pending edits before replacing or deleting the file.");

		return device.BeginFileEdit();
	}

	internal static void Delete(FileBasedDevice device, bool readOnly, bool changesPending)
	{
		// Output-only devices have a permanently read-only viewer but can be cleared.
		using var edit = BeginReplacement(device, readOnly && device.SupportsInput, changesPending);
		File.Delete(device.FilePath);
		device.Reset();
	}
}
