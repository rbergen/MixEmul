using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MixGui.Components;
using MixLib;
using Xunit;

namespace MixEmul.Tests;

public class TeletypeFormTests
{
	[Fact]
	public Task WorkerOutputReachesTheUiThread() => RunOnUiThread(() =>
	{
		using var machine = Mix.CreateSynchronous();
		var device = machine.Devices.Teletype;
		using var form = new TeletypeForm(device);
		_ = form.Handle;
		var output = Assert.IsType<TextBox>(form.Controls["mOutputTextBox"]);
		int uiThread = Environment.CurrentManagedThreadId;
		int? changedOn = null;
		output.TextChanged += (_, _) => changedOn = Environment.CurrentManagedThreadId;
		machine.Memory[100][0] = 'Z';

		var transfer = Task.Run(() =>
		{
			device.StartOutput(machine.Memory, 100, 0, null);
			for (int i = 0; device.Busy && i < 10000; i++)
				device.Tick();
		});
		while (!transfer.IsCompleted)
		{
			Application.DoEvents();
			Thread.Sleep(1);
		}

		Assert.Null(transfer.Exception);
		Assert.Equal(uiThread, changedOn);
		Assert.Equal("Z", output.Text);
	});

	[Fact]
	public Task DisposedFormNoLongerConsumesOutput() => RunOnUiThread(() =>
	{
		using var machine = Mix.CreateSynchronous();
		var device = machine.Devices.Teletype;
		using var form = new TeletypeForm(device);
		form.Dispose();
		machine.Memory[100][0] = 'A';
		device.StartOutput(machine.Memory, 100, 0, null);
		for (int i = 0; device.Busy && i < 10000; i++)
			device.Tick();
		Assert.Equal("A", device.GetOutputLine());
	});

	[Theory]
	[InlineData("", "123456789012", "456789012")]
	[InlineData("ABC", "123456789", "123456789")]
	[InlineData("12345", "67890", "67890")]
	[InlineData("ABC", "DEFG", "ABC\r\nDEFG")]
	[InlineData("A\r\nBB", "CCCC", "BB\r\nCCCC")]
	public Task HistoryRetainsTheNewestCompleteLines(string first, string second, string expected) => RunOnUiThread(() =>
	{
		using var form = new TeletypeForm(null);
		var output = Assert.IsType<TextBox>(form.Controls["mOutputTextBox"]);
		output.MaxLength = 9;
		form.AddOutputText(first);
		form.AddOutputText(second);
		Assert.Equal(expected, output.Text);
	});

	private static Task RunOnUiThread(Action test)
	{
		var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var thread = new Thread(() =>
		{
			try
			{
				test();
				completion.SetResult();
			}
			catch (Exception exception)
			{
				completion.SetException(exception);
			}
		}) { IsBackground = true };
		thread.SetApartmentState(ApartmentState.STA);
		thread.Start();
		return completion.Task.WaitAsync(TimeSpan.FromSeconds(10));
	}
}
