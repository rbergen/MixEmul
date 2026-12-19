using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MixGui.Components;
using MixLib;
using MixLib.Device;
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
		using (monitor.Pause())
			File.WriteAllText(second, "C");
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
