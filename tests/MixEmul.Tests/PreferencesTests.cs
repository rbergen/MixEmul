using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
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

	[Theory]
	[InlineData(null, false)]
	[InlineData(64, true)]
	[InlineData(2048, false)]
	public Task TraceBudgetDistinguishesInheritedAndExplicitDefaults(int? limit, bool explicitlySet) => UiThread.Run(() =>
	{
		using var machine = Mix.CreateSynchronous();
		var settings = new Configuration { TraceMemoryMiB = limit };
		using var dialog = new PreferencesForm(settings, machine.Devices, directory.FullName);
		dialog.Opacity = 0;
		dialog.Show();
		var reset = (Button)Assert.Single(dialog.Controls.Find("traceMemoryDefault", true));
		var budget = (NumericUpDown)Assert.Single(dialog.Controls.Find("traceMemoryMiB", true));
		Assert.Equal(64, budget.Value);
		Assert.Equal(explicitlySet, reset.Enabled);
		dialog.SavePreferences();
		Assert.Equal(explicitlySet ? 64 : (int?)null, Configuration.Load(directory.FullName).TraceMemoryMiB);
		budget.Value = 128;
		budget.Value = 64;
		Assert.True(reset.Enabled);
		dialog.SavePreferences();
		Assert.Equal(64, Configuration.Load(directory.FullName).TraceMemoryMiB);
		reset.PerformClick();
		Assert.False(reset.Enabled);
		dialog.SavePreferences();
		Assert.Null(Configuration.Load(directory.FullName).TraceMemoryMiB);
	});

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
		Assert.Null(saved.ExtensionMemoryWordCount);
	});

	[Theory]
	[InlineData("""{"FloatingPointMemoryWordCount":340}""", 340)]
	[InlineData("""{"FloatingPointMemoryWordCount":340,"ExtensionMemoryWordCount":null}""", null)]
	[InlineData("""{"ExtensionMemoryWordCount":540,"FloatingPointMemoryWordCount":340}""", 540)]
	[InlineData("""{"FloatingPointMemoryWordCount":-1}""", null)]
	public void ModuleSizeMigratesOnceAndHonorsExplicitDefaults(string json, int? expected)
	{
		string path = Path.Combine(directory.FullName, "config.json");
		File.WriteAllText(path, json);
		var configuration = Configuration.Load(directory.FullName);
		Assert.Null(configuration.LoadError);
		Assert.Equal(expected, configuration.ExtensionMemoryWordCount);
		configuration.Save(directory.FullName);
		string saved = File.ReadAllText(path);
		Assert.DoesNotContain("FloatingPointMemoryWordCount", saved);
		Assert.Contains("ExtensionMemoryWordCount", saved);
		Assert.Equal(expected, Configuration.Load(directory.FullName).ExtensionMemoryWordCount);
	}

	[Fact]
	public void InvalidOverridesFallBackIndividually()
	{
		File.WriteAllText(Path.Combine(directory.FullName, "config.json"), """
			{
			  "Colors": null, "DeviceReloadInterval": 0, "ExtensionMemoryWordCount": 2147483647,
			  "TickCounts": {"DiskInitialization": -1, "CardReaderInitialization": 75, "DiskSectorSeek": 100000},
			  "DeviceFilePaths": {"0": "", "1": "tape.mixdev", "2": "bad\u0000path"},
			  "ShowProfilingInfo": 99, "MainWindowState": 42, "MainWindowSize": {"Width": -1, "Height": 600},
			  "TeletypeEchoInput": false
			}
			""");
		var saved = Configuration.Load(directory.FullName);
		Assert.False(saved.TeletypeEchoInput);
		Assert.Empty(saved.Colors);
		Assert.Equal(DeviceSettings.UnsetDeviceReloadInterval, saved.DeviceReloadInterval);
		Assert.Null(saved.ExtensionMemoryWordCount);
		Assert.Equal(75, Assert.Single(saved.TickCounts).Value);
		Assert.Equal("tape.mixdev", Assert.Single(saved.DeviceFilePaths).Value);
		Assert.Equal(GuiSettings.ProfilingInfoType.Execution, saved.ShowProfilingInfo);
		Assert.Equal(FormWindowState.Normal, saved.MainWindowState);
		Assert.Equal(Size.Empty, saved.MainWindowSize);
	}

	[Theory]
	[InlineData(625)]
	[InlineData(3125)]
	public Task CustomIntervalsAndDefaultDirectoryMatchTheSavedSettings(int interval) => UiThread.Run(() =>
	{
		using var machine = Mix.CreateSynchronous();
		var settings = new Configuration { DeviceReloadInterval = interval };
		using var dialog = new PreferencesForm(settings, machine.Devices, directory.FullName);
		dialog.LoadPreferences();
		var combo = (ComboBox)Assert.Single(dialog.Controls.Find("mDeviceReloadIntervalComboBox", true));
		Assert.Equal(interval < 1000 ? "625 ms" : $"{3.125m:0.###} s", combo.SelectedItem?.ToString());
		Assert.Equal(directory.FullName, Assert.Single(dialog.Controls.Find("mDeviceDirectoryBox", true)).Text);
		Assert.True(dialog.SavePreferences());
		Assert.Equal(interval, Configuration.Load(directory.FullName).DeviceReloadInterval);
	});

	[Fact]
	public Task AcceptingPreferencesCommitsFocusedLoaderCard() => UiThread.Run(() =>
	{
		using var machine = Mix.CreateSynchronous();
		using var dialog = new PreferencesForm(new Configuration(), machine.Devices, directory.FullName);
		dialog.LoadPreferences();
		var card = Assert.Single(dialog.Controls.Find("mLoaderCard1TextBox", true));
		card.Text = "NEW";
		Assert.True(dialog.SavePreferences());
		Assert.Equal("NEW", Configuration.Load(directory.FullName).LoaderCards?[0]);
	});

	[Theory]
	[InlineData("{")]
	[InlineData("null")]
	[InlineData("""{"DeviceReloadInterval":"invalid"}""")]
	public void AutomaticSavePreservesUnreadableSettingsUntilExplicitSave(string json)
	{
		string path = Path.Combine(directory.FullName, "config.json");
		File.WriteAllText(path, json);
		var settings = Configuration.Load(directory.FullName);
		Assert.NotNull(settings.LoadError);
		settings.SaveOnExit(directory.FullName);
		Assert.Equal(json, File.ReadAllText(path));
		settings.Save(directory.FullName);
		Assert.Null(settings.LoadError);
		settings.DeviceReloadInterval = 625;
		settings.SaveOnExit(directory.FullName);
		Assert.Equal(625, Configuration.Load(directory.FullName).DeviceReloadInterval);
	}

	[Fact]
	public Task AcceptingUnrelatedPreferencesPreservesLoaderCardsAndOfflineDirectory() => UiThread.Run(() =>
	{
		string offline = Path.Combine(directory.FullName, "offline");
		using var machine = Mix.CreateSynchronous();
		var settings = new Configuration { LoaderCards = ["CUSTOM  "], DeviceFilesDirectory = offline };
		using var dialog = new PreferencesForm(settings, machine.Devices, directory.FullName);
		dialog.LoadPreferences();
		Assert.True(dialog.SavePreferences());
		var saved = Configuration.Load(directory.FullName);
		Assert.Equal(offline, saved.DeviceFilesDirectory);
		Assert.Equal("CUSTOM  ", Assert.Single(saved.LoaderCards));
	});

	[Fact]
	public Task EditingOneLoaderCardPreservesOtherCardsExactly() => UiThread.Run(() =>
	{
		using var machine = Mix.CreateSynchronous();
		var settings = new Configuration { LoaderCards = ["FIRST", "SECOND  ", "THIRD", "FOURTH"] };
		using var dialog = new PreferencesForm(settings, machine.Devices, directory.FullName);
		dialog.LoadPreferences();
		Assert.Single(dialog.Controls.Find("mLoaderCard1TextBox", true)).Text = "NEW";
		Assert.True(dialog.SavePreferences());
		Assert.Equal(new[] { "NEW", "SECOND  ", "THIRD", "FOURTH" }, Configuration.Load(directory.FullName).LoaderCards);
	});

	[Fact]
	public void LaunchDirectoryFallbackLeavesWritableAndConfiguredLocationsAlone()
	{
		string app = directory.CreateSubdirectory("app").FullName;
		string working = Path.Combine(directory.FullName, "working");
		Assert.Equal(app, Configuration.ResolveDirectory(working, app));
		Directory.CreateDirectory(working);
		Assert.Equal(working, Configuration.ResolveDirectory(working, app));
		Assert.Empty(Directory.GetFiles(working));
		string config = Path.Combine(working, "config.json");
		File.WriteAllText(config, "{");
		Assert.Equal(working, Configuration.ResolveDirectory(working, app));
		Assert.Equal("{", File.ReadAllText(config));
	}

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
