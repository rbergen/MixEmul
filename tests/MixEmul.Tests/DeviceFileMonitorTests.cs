using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MixGui.Components;
using MixLib;
using MixLib.Device;
using MixLib.Device.Step;
using MixLib.Misc;
using Xunit;

namespace MixEmul.Tests;

public sealed class DeviceFileMonitorTests : IDisposable
{
	private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory();

	public void Dispose() => directory.Delete(recursive: true);

	[Fact]
	public Task FailedReloadRetriesOnTheUiThreadAndStopsAfterFiveRetries() => UiThread.Run(() =>
	{
		using var owner = new Control();
		_ = owner.Handle;
		int thread = Environment.CurrentManagedThreadId;
		int attempts = 0;
		int callbackThread = 0;
		using var monitor = new DeviceFileMonitor(owner, () =>
		{
			callbackThread = Environment.CurrentManagedThreadId;
			attempts++;
			return false;
		});
		string path = Path.Combine(directory.FullName, "test.mixdev");
		monitor.Watch(path, 30);
		File.WriteAllText(path, "A");
		PumpUntil(() => attempts >= 6);
		PumpFor(150);
		Assert.Equal(6, attempts);
		Assert.Equal(thread, callbackThread);

		File.AppendAllText(path, "B");
		PumpUntil(() => attempts >= 12);
		PumpFor(100);
		Assert.Equal(12, attempts);
	});

	[Fact]
	public Task PersistentReadFailureLogsOnceAndLaterChangesRecover() => UiThread.Run(() =>
	{
		using var owner = new Control();
		_ = owner.Handle;
		string path = Path.Combine(directory.FullName, "locked.mixdev");
		var log = new System.Collections.Generic.List<LogLine>();
		int attempts = 0;
		using var monitor = new DeviceFileMonitor(owner, () =>
		{
			if (++attempts <= 6)
				throw new IOException("Sharing conflict");
			return true;
		}) { Log = log.Add };
		monitor.Watch(path, 30);
		File.WriteAllText(path, "A");
		PumpUntil(() => log.Count > 0);
		var warning = Assert.Single(log);
		Assert.Equal(Severity.Warning, warning.Severity);
		Assert.Contains(path, warning.Message);
		Assert.Contains("Sharing conflict", warning.Message);
		Assert.Equal(6, attempts);
		File.AppendAllText(path, "B");
		PumpUntil(() => attempts > 6);
		PumpFor(100);
		Assert.Single(log);
	});

	[Fact]
	public Task UnreadableCardFileKeepsLastGoodViewAndReportsThePath() => UiThread.Run(() =>
	{
		string path = Path.Combine(directory.FullName, "cards.mixdev");
		File.WriteAllLines(path, ["FIRST", "SECOND"]);
		using var editor = new TextFileDeviceEditor();
		editor.Initialize(CardReaderDevice.BytesPerRecord, FileBasedDevice.OpenStream, TextReadStep.ReadBytes, TextWriteStep.WriteBytes);
		_ = editor.Handle;
		Assert.True(editor.SetDevice(new CardReaderDevice(16) { FilePath = path }));
		var log = new System.Collections.Generic.List<LogLine>();
		editor.Monitor.Log = log.Add;
		editor.Monitor.Watch(path, 30);
		File.WriteAllBytes(path, [0xff]);
		PumpUntil(() => log.Count > 0);
		Assert.Contains(path, Assert.Single(log).Message);
		Assert.Equal(2, editor.DeviceRecordCount);
		File.WriteAllLines(path, ["RECOVERED"]);
		PumpUntil(() => editor.DeviceRecordCount == 1);
		Assert.Single(log);
	});

	[Fact]
	public Task SwitchingFilesCancelsRetriesAndIgnoresOldNotifications() => UiThread.Run(() =>
	{
		using var owner = new Control();
		int attempts = 0;
		using var monitor = new DeviceFileMonitor(owner, () => ++attempts > 1);
		string first = Path.Combine(directory.FullName, "first.mixdev");
		string second = Path.Combine(directory.FullName, "second.mixdev");
		monitor.Watch(first, 50);
		_ = owner.Handle;
		File.WriteAllText(first, "A");
		PumpUntil(() => attempts == 1);
		monitor.Watch(second, 50);
		File.AppendAllText(first, "B");
		PumpFor(200);
		Assert.Equal(1, attempts);
		File.AppendAllText(second, "D");
		PumpUntil(() => attempts == 2);
		monitor.Dispose();
		File.AppendAllText(second, "E");
		PumpFor(150);
		Assert.Equal(2, attempts);
	});

	[Fact]
	public Task HandleCreationReconcilesMissedChangesWithoutSpendingRetriesOnDrafts() => UiThread.Run(() =>
	{
		using var owner = new Control();
		string path = Path.Combine(directory.FullName, "test.mixdev");
		bool editing = true;
		int attempts = 0;
		using var monitor = new DeviceFileMonitor(owner, () => ++attempts == 6, () => editing);
		monitor.Watch(path, 30);
		File.WriteAllText(path, "CHANGED");
		_ = owner.Handle;
		PumpFor(300);
		Assert.Equal(0, attempts);
		editing = false;
		PumpUntil(() => attempts == 6);
		PumpFor(100);
		Assert.Equal(6, attempts);
	});

	[Fact]
	public Task PausedBurstRefreshesOnceAfterOutermostOperation() => UiThread.Run(() =>
	{
		using var owner = new Control();
		_ = owner.Handle;
		string path = Path.Combine(directory.FullName, "test.mixdev");
		int calls = 0;
		using var monitor = new DeviceFileMonitor(owner, () => { calls++; return true; });
		monitor.Watch(path, 40);
		using (monitor.Pause())
		{
			using (monitor.Pause())
				File.WriteAllText(path, "A");
			for (int i = 0; i < 10; i++)
				File.AppendAllText(path, "B");
			PumpFor(180);
			Assert.Equal(0, calls);
		}
		PumpUntil(() => calls > 0);
		PumpFor(120);
		Assert.Equal(1, calls);
	});

	[Fact]
	public Task MissingDirectoryRecoversAndWatchesLaterChanges() => UiThread.Run(() =>
	{
		using var owner = new Control();
		_ = owner.Handle;
		string folder = Path.Combine(directory.FullName, "later");
		string path = Path.Combine(folder, "test.mixdev");
		int calls = 0;
		using var monitor = new DeviceFileMonitor(owner, () => { calls++; return true; });
		monitor.Watch(path, 40);
		Directory.CreateDirectory(folder);
		File.WriteAllText(path, "A");
		PumpUntil(() => calls > 0);
		File.AppendAllText(path, "B");
		PumpUntil(() => calls > 1);
	});

	[Fact]
	public Task TapeDeletionClearsTheViewWithoutRecreatingTheFile() => UiThread.Run(() =>
	{
		string path = Path.Combine(directory.FullName, "tape.mixdev");
		File.WriteAllBytes(path, new byte[TapeDevice.CalculateBytePosition(2)]);
		using var editor = new BinaryFileDeviceEditor();
		editor.Initialize(TapeDevice.CalculateRecordCount, TapeDevice.WordsPerRecord, FileBasedDevice.OpenStream,
			TapeDevice.CalculateBytePosition, BinaryReadStep.ReadWords, BinaryWriteStep.WriteWords);
		_ = editor.Handle;
		Assert.True(editor.SetDevice(new TapeDevice(0) { FilePath = path }));
		Assert.Equal(2, editor.DeviceRecordCount);
		File.Delete(path);
		PumpUntil(() => editor.DeviceRecordCount == 1);
		Assert.False(File.Exists(path));
		File.WriteAllBytes(path, new byte[TapeDevice.CalculateBytePosition(3)]);
		PumpUntil(() => editor.DeviceRecordCount == 3);
	});

	[Fact]
	public Task ExternalReplacementWaitsForRevertAfterConflictingSave() => UiThread.Run(() =>
	{
		string path = Path.Combine(directory.FullName, "cards.mixdev");
		File.WriteAllLines(path, ["ORIGINAL"]);
		using var editor = new TextFileDeviceEditor();
		editor.Initialize(CardReaderDevice.BytesPerRecord, FileBasedDevice.OpenStream, TextReadStep.ReadBytes, TextWriteStep.WriteBytes);
		Assert.True(editor.SetDevice(new CardReaderDevice(16) { FilePath = path }));
		_ = editor.Handle;
		((Button)editor.Controls["mAppendButton"]).PerformClick();
		string replacement = Path.Combine(directory.FullName, "new");
		File.WriteAllLines(replacement, ["NEW", "SECOND", "THIRD"]);
		File.Move(replacement, path, overwrite: true);
		PumpFor(750);
		Assert.Equal(2, editor.DeviceRecordCount);
		Assert.False(editor.TryWriteRecords(out var error));
		Assert.IsAssignableFrom<IOException>(error);
		Assert.Equal(3, File.ReadAllLines(path).Length);
		((Button)editor.Controls["mRevertButton"]).PerformClick();
		PumpUntil(() => editor.DeviceRecordCount == 3);
	});

	[Fact]
	public Task DeviceEditorConstructsAndDisposesAllEditors() => UiThread.Run(() =>
	{
		using var machine = Mix.CreateSynchronous();
		foreach (MixDevice device in machine.Devices)
			if (device is FileBasedDevice file)
				file.FilePath = Path.Combine(directory.FullName, file.DefaultFileName);

		using var form = new DeviceEditorForm(machine.Devices);
		foreach (int index in new[] { 0, 8, 16, 17, 18, 20 })
			form.ShowDevice(machine.Devices[index]);
	});

	private static void PumpFor(int milliseconds)
	{
		var elapsed = Stopwatch.StartNew();
		PumpUntil(() => elapsed.ElapsedMilliseconds >= milliseconds);
	}

	private static void PumpUntil(Func<bool> done)
	{
		var elapsed = Stopwatch.StartNew();
		while (!done() && elapsed.ElapsedMilliseconds < 3000)
		{
			Application.DoEvents();
			Thread.Sleep(5);
		}
		Assert.True(done(), "Timed out waiting for the device editor.");
	}
}
