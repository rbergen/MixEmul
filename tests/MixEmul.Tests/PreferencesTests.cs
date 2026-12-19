using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using MixGui.Components;
using MixGui.Settings;
using MixLib;
using MixLib.Device.Settings;
using Xunit;

namespace MixEmul.Tests;

public sealed class PreferencesTests : IDisposable
{
	private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory();

	public void Dispose() => directory.Delete(recursive: true);

	[Fact]
	public void DiscardingEditsKeepsActiveCollectionsIntact()
	{
		var active = new Configuration { LoaderCards = ["FIRST"] };
		active.Colors["text"] = Color.Red;
		active.TickCounts["disk"] = 42;
		active.DeviceFilePaths[1] = "original";

		var pending = active.CopyForEditing();
		pending.Colors.Clear();
		pending.TickCounts.Clear();
		pending.DeviceFilePaths.Clear();
		pending.LoaderCards[0] = "SECOND";

		Assert.Equal(Color.Red, active.Colors["text"]);
		Assert.Equal(42, active.TickCounts["disk"]);
		Assert.Equal("original", active.DeviceFilePaths[1]);
		Assert.Equal("FIRST", active.LoaderCards[0]);
	}

	[Theory]
	[InlineData(DeviceSettings.UnsetDeviceReloadInterval)]
	[InlineData(750)]
	public Task OpeningAndAcceptingPreferencesPreservesReloadInterval(int interval) => UiThread.Run(() =>
	{
		using var machine = Mix.CreateSynchronous();
		var settings = new Configuration { DeviceReloadInterval = interval, TeletypeEchoInput = false };
		using var dialog = new PreferencesForm(settings.CopyForEditing(), machine.Devices, directory.FullName);
		dialog.LoadPreferences();
		dialog.SavePreferences();

		var saved = Configuration.Load(directory.FullName);
		Assert.Equal(interval, saved.DeviceReloadInterval);
		Assert.False(saved.TeletypeEchoInput);
		Assert.Null(saved.LoaderCards);
		Assert.Null(saved.FloatingPointMemoryWordCount);
	});

	[Fact]
	public void FailedReplacementLeavesOldFileIntactAndCanBeRetried()
	{
		var settings = new Configuration { DeviceReloadInterval = 750 };
		settings.Save(directory.FullName);
		string path = Path.Combine(directory.FullName, "config.json");
		settings.DeviceReloadInterval = 1000;
		using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
			Assert.True(Record.Exception(() => settings.Save(directory.FullName)) is IOException or UnauthorizedAccessException);

		Assert.Single(directory.GetFiles());
		Assert.Equal(750, Configuration.Load(directory.FullName).DeviceReloadInterval);
		settings.Save(directory.FullName);
		Assert.Equal(1000, Configuration.Load(directory.FullName).DeviceReloadInterval);
	}
}
