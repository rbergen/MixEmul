using System;
using System.IO;
using MixLib.Device;

namespace MixGui.Utils;

internal static class DeviceFileOperations
{
	internal static void EnsureIdle(FileBasedDevice device)
	{
		if (device.Busy)
			throw new InvalidOperationException("Wait for the current device transfer to finish.");
	}

	internal static void EnsureReplaceable(FileBasedDevice device, bool readOnly, bool changesPending)
	{
		if (readOnly)
			throw new InvalidOperationException("The device is read-only.");
		if (changesPending)
			throw new InvalidOperationException("Save or revert pending edits before replacing or deleting the file.");

		EnsureIdle(device);
	}

	internal static void Delete(FileBasedDevice device, bool readOnly, bool changesPending)
	{
		// Output-only devices have a permanently read-only viewer but can be cleared.
		EnsureReplaceable(device, readOnly && device.SupportsInput, changesPending);
		File.Delete(device.FilePath);
		device.Reset();
	}
}
