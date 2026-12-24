using System.Collections.Generic;
using System.IO;
using System.Linq;
using MixGui.Utils;
using MixLib;
using MixLib.Device;
using MixLib.Device.Settings;
using MixLib.Modules.Settings;
using MixLib.Settings;

namespace MixGui.Settings;

internal static class RuntimeSettings
{
	// Controls and devices read their settings during construction.
	public static void Initialize(Configuration configuration, string defaultDirectory)
	{
		configuration.Normalize();
		DeviceSettings.DefaultDeviceFilesDirectory = defaultDirectory;
		if (configuration.ExtensionMemoryWordCount is int count)
			ModuleSettings.ExtensionMemoryWordCount = count;
		else
			ModuleSettings.ExtensionMemoryWordCountDefined = false;

		ApplyDisplayOptions(configuration);
		ApplyPreferences(configuration);
	}

	public static void ApplyDisplayOptions(Configuration configuration)
	{
		ExecutionSettings.ProfilingEnabled = configuration.ProfilingEnabled;
		GuiSettings.ShowProfilingInfo = configuration.ShowProfilingInfo;
		GuiSettings.ShowSourceInline = configuration.ShowSourceInline;
	}

	internal static bool ChangesDeviceExecution(Configuration pending, Devices devices)
		=> DeviceSettings.KnownTickCountNames.Any(name =>
			pending.TickCounts.GetValueOrDefault(name, DeviceSettings.GetDefaultTickCount(name)) != DeviceSettings.GetTickCount(name))
			|| devices.OfType<FileBasedDevice>().Any(device => DevicePathChanged(pending, device));

	public static void UpdatePreferences(Configuration configuration, Devices devices)
	{
		configuration.Normalize();
		ApplyPreferences(configuration);
		devices.UpdateSettings();
		ApplyDevicePaths(configuration, devices);
	}

	private static void ApplyPreferences(Configuration configuration)
	{
		GuiSettings.Colors = new(configuration.Colors);
		GuiSettings.ColorProfilingCounts = configuration.ColorProfilingCounts;
		CardDeckExporter.LoaderCards = configuration.LoaderCards is null ? null : [.. configuration.LoaderCards];
		DeviceSettings.DeviceFilesDirectory = configuration.DeviceFilesDirectory;
		DeviceSettings.TickCounts = new(configuration.TickCounts);
		DeviceSettings.DeviceReloadInterval = configuration.DeviceReloadInterval;
	}

	public static bool DevicePathChanged(Configuration configuration, FileBasedDevice device)
	{
		string directory = configuration.DeviceFilesDirectory ?? DeviceSettings.DefaultDeviceFilesDirectory;
		string file = configuration.DeviceFilePaths.GetValueOrDefault(device.Id);
		return Path.Combine(directory, file ?? device.DefaultFileName) != device.FilePath;
	}

	public static void ApplyDevicePaths(Configuration configuration, Devices devices)
	{
		foreach (var device in devices.OfType<FileBasedDevice>())
			device.FilePath = configuration.DeviceFilePaths.GetValueOrDefault(device.Id);
	}
}
