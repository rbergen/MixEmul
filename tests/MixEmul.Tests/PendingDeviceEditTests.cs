using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using MixGui.Components;
using MixGui.Settings;
using MixGui.Utils;
using MixLib;
using MixLib.Device;
using Xunit;

namespace MixEmul.Tests;

public sealed class PendingDeviceEditTests : IDisposable
{
	private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory();

	public void Dispose() => directory.Delete(recursive: true);

	[Theory]
	[InlineData("mCardReaderEditor", 16)]
	[InlineData("mPaperTapeEditor", 20)]
	public Task PathChangeSavesOnlyToOriginalDevice(string name, int id) => UiThread.Run(() =>
	{
		using var machine = Mix.CreateSynchronous();
		var config = new Configuration();
		foreach (MixDevice device in machine.Devices)
		{
			if (device is FileBasedDevice file)
				config.DeviceFilePaths[file.Id] = Path.Combine(directory.FullName, file.DefaultFileName);
		}
		RuntimeSettings.ApplyDevicePaths(config, machine.Devices);
		string original = config.DeviceFilePaths[id];
		string replacement = Path.Combine(directory.FullName, "replacement.mixdev");
		File.WriteAllLines(original, ["ORIGINAL"]);
		File.WriteAllLines(replacement, ["REPLACEMENT"]);

		using var form = new DeviceEditorForm(machine.Devices);
		using var editor = Assert.IsType<TextFileDeviceEditor>(Assert.Single(form.Controls.Find(name, true)));
		// Exercise the real editor without showing a top-level window.
		editor.Parent = null;
		editor.UpdateSettings();
		var append = Assert.IsType<Button>(Assert.Single(editor.Controls.Find("mAppendButton", true)));
		append.PerformClick();
		Assert.Equal(2, editor.DeviceRecordCount);

		config.ColorProfilingCounts = false;
		Assert.True(form.SavePendingChanges(config));
		Assert.Single(File.ReadAllLines(original));

		config.DeviceFilePaths[id] = replacement;
		Assert.True(form.SavePendingChanges(config));
		Assert.Equal(new[] { "ORIGINAL", "" }, File.ReadAllLines(original));
		RuntimeSettings.ApplyDevicePaths(config, machine.Devices);
		Assert.True(form.SavePendingChanges());
		Assert.Equal("REPLACEMENT", Assert.Single(File.ReadAllLines(replacement)));

		editor.UpdateSettings();
		append.PerformClick();
		Assert.True(form.SavePendingChanges());
		Assert.Equal(new[] { "REPLACEMENT", "" }, File.ReadAllLines(replacement));
	});

	[Theory]
	[InlineData(0)]
	[InlineData(16)]
	public void DeleteProtectsPendingEditsReadOnlyFilesAndActiveTransfers(int unit)
	{
		using var machine = Mix.CreateSynchronous();
		var device = (FileBasedDevice)machine.Devices[unit];
		device.FilePath = Path.Combine(directory.FullName, device.DefaultFileName);
		File.WriteAllText(device.FilePath, "ORIGINAL");

		Assert.Throws<InvalidOperationException>(() => DeviceFileOperations.Delete(device, readOnly: false, changesPending: true));
		Assert.Throws<InvalidOperationException>(() => DeviceFileOperations.Delete(device, readOnly: true, changesPending: false));
		device.StartInput(machine.Memory, 100, 0, null);
		Assert.Throws<InvalidOperationException>(() => DeviceFileOperations.Delete(device, readOnly: false, changesPending: false));
		Assert.True(device.Busy);
		Assert.Equal("ORIGINAL", File.ReadAllText(device.FilePath));
	}

	[Theory]
	[InlineData(17)]
	[InlineData(18)]
	public void IdleOutputCanStillBeCleared(int unit)
	{
		using var machine = Mix.CreateSynchronous();
		var device = (FileBasedDevice)machine.Devices[unit];
		device.FilePath = Path.Combine(directory.FullName, device.DefaultFileName);
		File.WriteAllText(device.FilePath, "OUTPUT");

		DeviceFileOperations.Delete(device, readOnly: true, changesPending: false);

		Assert.False(File.Exists(device.FilePath));
	}

	[Fact]
	public void DirectoryChangeRedirectsRelativePathsButKeepsAbsoluteOverrides()
	{
		var device = new CardReaderDevice(16) { FilePath = "cards.mixdev" };
		var config = new Configuration { DeviceFilesDirectory = directory.FullName };
		config.DeviceFilePaths[16] = "cards.mixdev";
		Assert.True(RuntimeSettings.DevicePathChanged(config, device));

		string absolute = Path.Combine(directory.FullName, "cards.mixdev");
		device.FilePath = absolute;
		config.DeviceFilePaths[16] = absolute;
		Assert.False(RuntimeSettings.DevicePathChanged(config, device));
	}

	[Fact]
	public Task RejectedDeviceSaveLeavesPreferencesUncommitted() => UiThread.Run(() =>
	{
		using var machine = Mix.CreateSynchronous();
		var config = new Configuration { DeviceReloadInterval = 750 };
		config.Save(directory.FullName);
		config.DeviceReloadInterval = 1000;
		bool allowSave = false;
		using var dialog = new PreferencesForm(config, machine.Devices, directory.FullName)
		{
			BeforeSave = _ => allowSave
		};
		dialog.LoadPreferences();
		Assert.False(dialog.SavePreferences());
		Assert.Equal(750, Configuration.Load(directory.FullName).DeviceReloadInterval);
		allowSave = true;
		Assert.True(dialog.SavePreferences());
		Assert.Equal(1000, Configuration.Load(directory.FullName).DeviceReloadInterval);
	});
}
