using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MixGui.Components;
using MixGui.Settings;
using MixGui.Utils;
using MixLib;
using MixLib.Device;
using MixLib.Device.Step;
using Xunit;

namespace MixEmul.Tests;

public sealed class PendingDeviceEditTests : IDisposable
{
	private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory();

	public void Dispose() => directory.Delete(recursive: true);

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task TextDraftSurvivesRefreshAndSavesToOriginalRow(bool scroll) => UiThread.Run(() =>
	{
		string path = Path.Combine(directory.FullName, "cards.mixdev");
		File.WriteAllLines(path, Enumerable.Repeat("CARD", 100));
		using var editor = new TextFileDeviceEditor();
		editor.Initialize(CardReaderDevice.BytesPerRecord, FileBasedDevice.OpenStream, TextReadStep.ReadBytes, TextWriteStep.WriteBytes);
		Assert.True(editor.SetDevice(new CardReaderDevice(16) { FilePath = path }));
		var list = editor.Controls.OfType<MixByteCollectionEditorList>().Single();
		var field = (TextBox)list[0].EditorControl.Controls["mCharTextBox"];
		field.Text = "EDIT";
		editor.UpdateSettings();
		Assert.Equal("EDIT", field.Text);
		if (scroll)
		{
			var first = (LongValueTextBox)editor.Controls["mFirstRecordTextBox"];
			first.Text = "99";
			first.Text = "99";
			Assert.Equal(100 - list.VisibleEditorCount, first.LongValue);
			Assert.False(editor.Controls["mReadOnlyCheckBox"].Enabled);
		}
		Assert.True(editor.TryWriteRecords(out var error), error?.Message);
		Assert.True(editor.Controls["mReadOnlyCheckBox"].Enabled);
		Assert.Equal("EDIT", File.ReadLines(path).First());
		Assert.Equal("CARD", File.ReadLines(path).Last());
	});

	[Theory]
	[InlineData("LongValueTextBox")]
	[InlineData("MixByteEditor4")]
	public Task SaveCommitsNumericInputBeforeFocusLeaves(string fieldName) => UiThread.Run(() =>
	{
		string path = Path.Combine(directory.FullName, "tape.mixdev");
		using var editor = new BinaryFileDeviceEditor();
		editor.Initialize(TapeDevice.CalculateRecordCount, TapeDevice.WordsPerRecord, FileBasedDevice.OpenStream,
			TapeDevice.CalculateBytePosition, BinaryReadStep.ReadWords, BinaryWriteStep.WriteWords);
		Assert.True(editor.SetDevice(new TapeDevice(0) { FilePath = path }));
		var row = editor.Controls.OfType<WordEditorList>().Single()[0].EditorControl;
		var input = (TextBox)Assert.Single(row.Controls.Find(fieldName, true));
		input.SelectAll();
		input.SelectedText = "42";
		Assert.True(editor.SaveCurrentSector());
		using var stream = File.OpenRead(path);
		Assert.Equal(42, BinaryReadStep.ReadWords(stream, 1)[0].LongValue);
	});

	[Fact]
	public Task TapeDraftSurvivesScrollingAndExtraRows() => UiThread.Run(() =>
	{
		string path = Path.Combine(directory.FullName, "tape.mixdev");
		using var editor = new BinaryFileDeviceEditor();
		editor.Initialize(TapeDevice.CalculateRecordCount, TapeDevice.WordsPerRecord, FileBasedDevice.OpenStream,
			TapeDevice.CalculateBytePosition, BinaryReadStep.ReadWords, BinaryWriteStep.WriteWords);
		Assert.True(editor.SetDevice(new TapeDevice(0) { FilePath = path }));
		var list = editor.Controls.OfType<WordEditorList>().Single();
		var field = (TextBox)Assert.Single(list[0].EditorControl.Controls.Find("mWordCharTextBox", true));
		field.Text = "HELLO";
		var first = (LongValueTextBox)editor.Controls["mFirstWordTextBox"];
		first.Text = (TapeDevice.WordsPerRecord - 1).ToString();
		first.Text = (TapeDevice.WordsPerRecord - 1).ToString();
		Assert.Equal(TapeDevice.WordsPerRecord - list.VisibleEditorCount, first.LongValue);
		Assert.True(editor.SaveCurrentSector());
		using var stream = File.OpenRead(path);
		Assert.Equal("HELLO", BinaryReadStep.ReadWords(stream, 1)[0].ToString(true));
		list.Height = list[0].EditorControl.Height * (TapeDevice.WordsPerRecord + 1);
		Assert.Equal(0, first.LongValue);
	});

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
