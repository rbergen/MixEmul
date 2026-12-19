using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MixGui.Components;
using MixLib.Device;
using MixLib.Device.Step;
using Xunit;

namespace MixEmul.Tests;

public sealed class TextDeviceSaveTests : IDisposable
{
	private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory();

	public void Dispose() => directory.Delete(recursive: true);

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public Task ExternalChangePreservesDataAndPendingEdits(bool existing) => UiThread.Run(() =>
	{
		string path = Path.Combine(directory.FullName, "cards.mixdev");
		if (existing)
			File.WriteAllText(path, "ORIGINAL");

		using var editor = new TextFileDeviceEditor();
		editor.Initialize(CardReaderDevice.BytesPerRecord, FileBasedDevice.OpenStream, TextReadStep.ReadBytes, TextWriteStep.WriteBytes);
		Assert.True(editor.SetDevice(new CardReaderDevice(16) { FilePath = path }));
		var append = Assert.IsType<Button>(Assert.Single(editor.Controls.Find("mAppendButton", true)));
		append.PerformClick();
		File.WriteAllText(path, "EXTERNAL");

		Assert.False(editor.TryWriteRecords(out var error));
		Assert.IsAssignableFrom<IOException>(error);
		Assert.Equal("EXTERNAL", File.ReadAllText(path));
		Assert.Single(directory.GetFiles());

		if (existing)
			File.WriteAllText(path, "ORIGINAL");
		else
			File.Delete(path);
		Assert.True(editor.TryWriteRecords(out _));
		append.PerformClick();
		Assert.True(editor.TryWriteRecords(out _));
		Assert.Equal(new[] { existing ? "ORIGINAL" : "", "", "" }, File.ReadAllLines(path));
	});

	[Fact]
	public Task ExternalReplacementCannotDisplaceTheVerifiedFileDuringStaging() => UiThread.Run(() =>
	{
		string path = Path.Combine(directory.FullName, "cards.mixdev");
		string other = Path.Combine(directory.FullName, "other.mixdev");
		File.WriteAllText(path, "ORIGINAL");
		File.WriteAllText(other, "EXTERNAL");
		Exception conflict = null;
		FileStream Open(string name, FileMode mode, FileAccess access, FileShare share)
		{
			if (mode == FileMode.CreateNew)
				conflict = Record.Exception(() => File.Replace(other, path, null));
			return FileBasedDevice.OpenStream(name, mode, access, share);
		}

		using var editor = new TextFileDeviceEditor();
		editor.Initialize(CardReaderDevice.BytesPerRecord, Open, TextReadStep.ReadBytes, TextWriteStep.WriteBytes);
		Assert.True(editor.SetDevice(new CardReaderDevice(16) { FilePath = path }));
		Assert.IsType<Button>(Assert.Single(editor.Controls.Find("mAppendButton", true))).PerformClick();

		Assert.True(editor.TryWriteRecords(out var error), error?.Message);
		Assert.True(conflict is IOException or UnauthorizedAccessException);
		Assert.Equal("EXTERNAL", File.ReadAllText(other));
		Assert.Equal(new[] { "ORIGINAL", "" }, File.ReadAllLines(path));
	});

	[Theory]
	[InlineData(16)]
	[InlineData(20)]
	public Task InputStartingDuringPublicationWaitsForTheNewDeck(int unit) => UiThread.Run(() =>
	{
		using var completed = new ManualResetEventSlim();
		using var machine = new MixLib.Mix { RunDetached = true };
		var program = MixAssembler.Assembler.Assemble([$" IN 100({unit})", " HLT", " END 0"]);
		Assert.True(machine.LoadInstructionInstances(program.Instances, program.Symbols));
		machine.StepPerformed += (_, _) => completed.Set();
		var reader = (CardReaderDevice)machine.Devices[16];
		reader.FilePath = Path.Combine(directory.FullName, "cards.mixdev");
		((FileBasedDevice)machine.Devices[unit]).FilePath = reader.FilePath;
		bool overlapped = false;
		FileStream Open(string path, FileMode mode, FileAccess access, FileShare share)
		{
			if (mode == FileMode.CreateNew)
			{
				// Start IN after the idle check, but before the new deck is published.
				machine.StartRun();
				overlapped = completed.Wait(TimeSpan.FromMilliseconds(200));
			}
			return FileBasedDevice.OpenStream(path, mode, access, share);
		}

		using var editor = new TextFileDeviceEditor();
		editor.Initialize(CardReaderDevice.BytesPerRecord, Open, TextReadStep.ReadBytes,
			(stream, _, _) => stream.Write("NEW"u8));
		Assert.True(editor.SetDevice(reader));
		Assert.IsType<Button>(Assert.Single(editor.Controls.Find("mAppendButton", true))).PerformClick();

		Assert.True(editor.TryWriteRecords(out var error), error?.Message);
		Assert.True(completed.Wait(TimeSpan.FromSeconds(5)));
		Assert.False(overlapped);
		Assert.False(machine.Devices[unit].Busy);
		Assert.Equal('N', (char)machine.Memory[100][0]);
		Assert.Equal("NEW", File.ReadAllText(reader.FilePath));
	});

	[Fact]
	public Task BusyReaderKeepsEditsPendingUntilTransferFinishes() => UiThread.Run(() =>
	{
		using var machine = MixLib.Mix.CreateSynchronous();
		var reader = (CardReaderDevice)machine.Devices[16];
		reader.FilePath = Path.Combine(directory.FullName, "cards.mixdev");
		File.WriteAllText(reader.FilePath, "ORIGINAL");
		using var editor = new TextFileDeviceEditor();
		editor.Initialize(CardReaderDevice.BytesPerRecord, FileBasedDevice.OpenStream, TextReadStep.ReadBytes, TextWriteStep.WriteBytes);
		Assert.True(editor.SetDevice(reader));
		Assert.IsType<Button>(Assert.Single(editor.Controls.Find("mAppendButton", true))).PerformClick();

		reader.StartInput(machine.Memory, 100, 0, null);
		Assert.False(editor.TryWriteRecords(out var error));
		Assert.IsType<InvalidOperationException>(error);
		Assert.Equal("ORIGINAL", File.ReadAllText(reader.FilePath));

		for (int i = 0; reader.Busy && i < 100000; i++)
			reader.Tick();
		Assert.False(reader.Busy);
		Assert.Equal('O', (char)machine.Memory[100][0]);
		Assert.True(editor.TryWriteRecords(out _));
		Assert.Equal(new[] { "ORIGINAL", "" }, File.ReadAllLines(reader.FilePath));
	});

	[Fact]
	public Task LockedDestinationKeepsEditsPendingUntilRetry() => UiThread.Run(() =>
	{
		string path = Path.Combine(directory.FullName, "cards.mixdev");
		File.WriteAllText(path, "ORIGINAL");
		using var editor = new TextFileDeviceEditor();
		editor.Initialize(CardReaderDevice.BytesPerRecord, FileBasedDevice.OpenStream, TextReadStep.ReadBytes, TextWriteStep.WriteBytes);
		Assert.True(editor.SetDevice(new CardReaderDevice(16) { FilePath = path }));
		Assert.IsType<Button>(Assert.Single(editor.Controls.Find("mAppendButton", true))).PerformClick();

		using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
		{
			Assert.False(editor.TryWriteRecords(out var error));
			Assert.True(error is IOException or UnauthorizedAccessException);
		}

		Assert.Equal("ORIGINAL", File.ReadAllText(path));
		Assert.Single(directory.GetFiles());
		Assert.True(editor.Save());
		Assert.Equal(new[] { "ORIGINAL", "" }, File.ReadAllLines(path));
	});

	[Fact]
	public Task UndecodableImportLeavesOriginalDeckInPlace() => UiThread.Run(() =>
	{
		string path = Path.Combine(directory.FullName, "cards.mixdev");
		string source = Path.Combine(directory.FullName, "deck.txt");
		File.WriteAllText(path, "ORIGINAL");
		File.WriteAllBytes(source, [65, 10, 0xFF]);
		using var editor = new TextFileDeviceEditor();
		editor.Initialize(CardReaderDevice.BytesPerRecord, FileBasedDevice.OpenStream, TextReadStep.ReadBytes, TextWriteStep.WriteBytes);
		Assert.True(editor.SetDevice(new CardReaderDevice(16) { FilePath = path }));

		Assert.Throws<System.Text.DecoderFallbackException>(() => editor.LoadDeviceFile(source));

		Assert.Equal("ORIGINAL", File.ReadAllText(path));
		Assert.Equal(1, editor.DeviceRecordCount);
		Assert.Equal(2, directory.GetFiles().Length);
	});

	[Theory]
	[InlineData("pending")]
	[InlineData("busy")]
	[InlineData("read-only")]
	public Task ImportRespectsEditorAndReaderState(string state) => UiThread.Run(() =>
	{
		string path = Path.Combine(directory.FullName, "cards.mixdev");
		string source = Path.Combine(directory.FullName, "deck.txt");
		File.WriteAllText(path, "ORIGINAL");
		File.WriteAllText(source, "NEW");
		using var machine = MixLib.Mix.CreateSynchronous();
		var reader = new CardReaderDevice(16) { FilePath = path };
		using var editor = new TextFileDeviceEditor();
		editor.Initialize(CardReaderDevice.BytesPerRecord, FileBasedDevice.OpenStream, TextReadStep.ReadBytes, TextWriteStep.WriteBytes);
		Assert.True(editor.SetDevice(reader));
		if (state == "pending")
			Assert.IsType<Button>(Assert.Single(editor.Controls.Find("mAppendButton", true))).PerformClick();
		else if (state == "busy")
			reader.StartInput(machine.Memory, 100, 0, null);
		else
			editor.ReadOnly = true;

		Assert.Throws<InvalidOperationException>(() => editor.LoadDeviceFile(source));
		Assert.Equal("ORIGINAL", File.ReadAllText(path));
		Assert.Equal(state == "busy", reader.Busy);
		if (state == "pending")
		{
			Assert.True(editor.TryWriteRecords(out _));
			Assert.Equal(new[] { "ORIGINAL", "" }, File.ReadAllLines(path));
		}
	});

	[Fact]
	public Task ImportCopiesOriginalBytesAndRefreshesTheEditor() => UiThread.Run(() =>
	{
		string path = Path.Combine(directory.FullName, "cards.mixdev");
		string source = Path.Combine(directory.FullName, "deck.txt");
		File.WriteAllText(path, "ORIGINAL");
		File.WriteAllText(source, "FIRST\nSECOND\n");
		using var editor = new TextFileDeviceEditor();
		editor.Initialize(CardReaderDevice.BytesPerRecord, FileBasedDevice.OpenStream, TextReadStep.ReadBytes, TextWriteStep.WriteBytes);
		Assert.True(editor.SetDevice(new CardReaderDevice(16) { FilePath = path }));

		editor.LoadDeviceFile(source);

		Assert.Equal(2, editor.DeviceRecordCount);
		Assert.Equal(File.ReadAllBytes(source), File.ReadAllBytes(path));
		Assert.Equal(2, directory.GetFiles().Length);
	});

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public Task PartialWriteLeavesDestinationUnchangedAndCanBeRetried(bool existing) => UiThread.Run(() =>
	{
		string path = Path.Combine(directory.FullName, "cards.mixdev");
		if (existing)
			File.WriteAllText(path, "ORIGINAL");

		bool fail = true;
		using var editor = new TextFileDeviceEditor();
		editor.Initialize(CardReaderDevice.BytesPerRecord, FileBasedDevice.OpenStream, TextReadStep.ReadBytes,
			(stream, width, records) =>
			{
				if (fail)
				{
					stream.Write("PARTIAL"u8);
					throw new IOException("Simulated write failure");
				}
				TextWriteStep.WriteBytes(stream, width, records);
			});
		Assert.True(editor.SetDevice(new CardReaderDevice(16) { FilePath = path }));
		var append = Assert.IsType<Button>(Assert.Single(editor.Controls.Find("mAppendButton", true)));
		append.PerformClick();
		Assert.Equal(2, editor.DeviceRecordCount);

		Assert.False(editor.TryWriteRecords(out var error));
		Assert.IsType<IOException>(error);
		if (existing)
			Assert.Equal("ORIGINAL", File.ReadAllText(path));
		else
			Assert.False(File.Exists(path));
		Assert.Equal(existing ? 1 : 0, directory.GetFiles().Length);

		fail = false;
		Assert.True(editor.Save());
		Assert.Equal(new[] { existing ? "ORIGINAL" : "", "" }, File.ReadAllLines(path));
		Assert.Single(directory.GetFiles());
	});
}
