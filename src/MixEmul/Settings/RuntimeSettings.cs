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
		DeviceSettings.DefaultDeviceFilesDirectory = defaultDirectory;
		if (configuration.FloatingPointMemoryWordCount is int count)
			ModuleSettings.FloatingPointMemoryWordCount = count;
		else
			ModuleSettings.FloatingPointMemoryWordCountDefined = false;

		ApplyDisplayOptions(configuration);
		ApplyPreferences(configuration);
	}

	public static void ApplyDisplayOptions(Configuration configuration)
	{
		ExecutionSettings.ProfilingEnabled = configuration.ProfilingEnabled;
		GuiSettings.ShowProfilingInfo = configuration.ShowProfilingInfo;
		GuiSettings.ShowSourceInline = configuration.ShowSourceInline;
	}

	public static void UpdatePreferences(Configuration configuration, Devices devices)
	{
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

	public static void ApplyDevicePaths(Configuration configuration, Devices devices)
	{
		foreach (var device in devices.OfType<FileBasedDevice>())
			device.FilePath = configuration.DeviceFilePaths.TryGetValue(device.Id, out var path) ? path : null;
	}
}
