using System;
using System.Drawing;
using System.IO;
using MixGui.Settings;
using MixGui.Utils;
using MixLib;
using MixLib.Device;
using MixLib.Device.Settings;
using MixLib.Modules.Settings;
using MixLib.Settings;
using Xunit;

namespace MixEmul.Tests;

[CollectionDefinition("Runtime settings", DisableParallelization = true)]
public class RuntimeSettingsCollection { }

[Collection("Runtime settings")]
public class RuntimeSettingsTests : IDisposable
{
	private readonly string defaultDirectory = DeviceSettings.DefaultDeviceFilesDirectory;
	private readonly bool showSource = GuiSettings.ShowSourceInline;

	public void Dispose()
		=> RuntimeSettings.Initialize(new Configuration { ShowSourceInline = showSource }, defaultDirectory);

	[Fact]
	public void AppliedCollectionsStayIndependentUntilPreferencesAreAccepted()
	{
		var config = new Configuration { LoaderCards = ["FIRST"] };
		config.Colors[GuiSettings.ErrorText] = Color.Blue;
		config.TickCounts[DeviceSettings.TeletypeInitialization] = 3;
		RuntimeSettings.Initialize(config, defaultDirectory);
		using var machine = Mix.CreateSynchronous();

		config.Colors[GuiSettings.ErrorText] = Color.Green;
		config.TickCounts[DeviceSettings.TeletypeInitialization] = 7;
		config.LoaderCards[0] = "SECOND";
		Assert.Equal(Color.Blue, GuiSettings.GetColor(GuiSettings.ErrorText));
		Assert.Equal(3, DeviceSettings.GetTickCount(DeviceSettings.TeletypeInitialization));
		Assert.Equal("FIRST", CardDeckExporter.LoaderCards[0]);
		int originalTicks = OutputTicks(machine);

		RuntimeSettings.UpdatePreferences(config, machine.Devices);
		Assert.Equal(Color.Green, GuiSettings.GetColor(GuiSettings.ErrorText));
		Assert.Equal("SECOND", CardDeckExporter.LoaderCards[0]);
		Assert.Equal(originalTicks + 4, OutputTicks(machine));
	}

	[Fact]
	public void TraceContinuityDependsOnDeviceTimingAndPathsButNotAppearance()
	{
		var config = new Configuration();
		RuntimeSettings.Initialize(config, defaultDirectory);
		using var machine = Mix.CreateSynchronous();
		config.Colors[GuiSettings.ErrorText] = Color.Blue;
		Assert.False(RuntimeSettings.ChangesDeviceExecution(config, machine.Devices));
		config.TickCounts[DeviceSettings.PrinterInitialization] = 123;
		Assert.True(RuntimeSettings.ChangesDeviceExecution(config, machine.Devices));
		config.TickCounts.Clear();
		config.DeviceFilesDirectory = Path.Combine(defaultDirectory, "other");
		Assert.True(RuntimeSettings.ChangesDeviceExecution(config, machine.Devices));
	}

	[Fact]
	public void RemovingDeviceOverridesRestoresDefaults()
	{
		var config = new Configuration { DeviceReloadInterval = 750 };
		config.DeviceFilePaths[16] = "input.mixdev";
		string directory = Path.GetTempPath();
		RuntimeSettings.Initialize(config, directory);
		using var machine = Mix.CreateSynchronous();
		RuntimeSettings.ApplyDevicePaths(config, machine.Devices);
		var reader = Assert.IsType<CardReaderDevice>(machine.Devices[16]);
		Assert.Equal(Path.Combine(directory, "input.mixdev"), reader.FilePath);
		Assert.Equal(750, DeviceSettings.DeviceReloadInterval);

		RuntimeSettings.UpdatePreferences(new Configuration(), machine.Devices);
		Assert.Equal(Path.Combine(directory, reader.DefaultFileName), reader.FilePath);
		Assert.Equal(DeviceSettings.DefaultDeviceReloadInterval, DeviceSettings.DeviceReloadInterval);
	}

	[Fact]
	public void MemorySizeChangesOnlyAtStartup()
	{
		var config = new Configuration { ExtensionMemoryWordCount = 300 };
		RuntimeSettings.Initialize(config, defaultDirectory);
		using var machine = Mix.CreateSynchronous();
		Assert.Equal(300, machine.ExtensionModule.Memory.WordCount);

		config.ExtensionMemoryWordCount = null;
		RuntimeSettings.UpdatePreferences(config, machine.Devices);
		Assert.Equal(300, ModuleSettings.ExtensionMemoryWordCount);
		RuntimeSettings.Initialize(config, defaultDirectory);
		Assert.False(ModuleSettings.ExtensionMemoryWordCountDefined);
		Assert.Equal(ModuleSettings.ExtensionMemoryWordCountDefault, ModuleSettings.ExtensionMemoryWordCount);
	}

	[Fact]
	public void InvalidPreferencesUseTheSameDefaultsAtStartupAndDuringUpdates()
	{
		var config = new Configuration { ExtensionMemoryWordCount = -1, DeviceReloadInterval = 0 };
		config.TickCounts[DeviceSettings.TeletypeInitialization] = -1;
		RuntimeSettings.Initialize(config, defaultDirectory);
		using var machine = Mix.CreateSynchronous();
		Assert.Equal(ModuleSettings.ExtensionMemoryWordCountDefault, machine.ExtensionModule.Memory.WordCount);
		Assert.Equal(DeviceSettings.DefaultDeviceReloadInterval, DeviceSettings.DeviceReloadInterval);
		int ticks = OutputTicks(machine);
		config.TickCounts[DeviceSettings.TeletypeInitialization] = 3;
		RuntimeSettings.UpdatePreferences(config, machine.Devices);
		Assert.NotEqual(ticks, OutputTicks(machine));
		config.TickCounts[DeviceSettings.TeletypeInitialization] = 0;
		config.DeviceReloadInterval = -10;
		RuntimeSettings.UpdatePreferences(config, machine.Devices);
		Assert.Equal(ticks, OutputTicks(machine));
		Assert.Equal(DeviceSettings.DefaultDeviceReloadInterval, DeviceSettings.DeviceReloadInterval);
	}

	[Fact]
	public void DisplayOptionsCanChangeWithoutApplyingDevicePreferences()
	{
		RuntimeSettings.Initialize(new Configuration(), defaultDirectory);
		var config = new Configuration
		{
			ProfilingEnabled = true,
			ShowProfilingInfo = GuiSettings.ProfilingInfoType.Tick,
			ShowSourceInline = false,
			DeviceReloadInterval = 750
		};
		RuntimeSettings.ApplyDisplayOptions(config);

		Assert.True(ExecutionSettings.ProfilingEnabled);
		Assert.Equal(GuiSettings.ProfilingInfoType.Tick, GuiSettings.ShowProfilingInfo);
		Assert.False(GuiSettings.ShowSourceInline);
		Assert.Equal(DeviceSettings.DefaultDeviceReloadInterval, DeviceSettings.DeviceReloadInterval);
	}

	private static int OutputTicks(Mix machine)
	{
		var terminal = machine.Devices.Teletype;
		terminal.StartOutput(machine.Memory, 0, 0, null);
		int ticks = 0;
		while (terminal.Busy && ticks < 1000)
		{
			terminal.Tick();
			ticks++;
		}
		Assert.False(terminal.Busy);
		return ticks;
	}
}
