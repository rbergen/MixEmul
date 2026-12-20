using MixLib.Device;

namespace MixLib.Tests;

public class TeletypeTests
{
	[Fact]
	public void SettingsPreserveQueuedInputInOrder()
	{
		using var machine = Mix.CreateSynchronous();
		var tty = machine.Devices.Teletype;
		tty.AddInputLine("A");
		tty.AddInputLine("B");
		machine.Devices.UpdateSettings();

		foreach (char expected in "AB")
		{
			tty.StartInput(machine.Memory, 100, 0, null);
			Finish(tty);
			((char)machine.Memory[100][0]).Should().Be(expected);
			machine.Memory[101].LongValue.Should().Be(0);
		}
	}

	[Fact]
	public void SettingsPreserveUnreadOutput()
	{
		using var machine = Mix.CreateSynchronous();
		var tty = machine.Devices.Teletype;
		int notifications = 0;
		tty.OutputAdded += (_, _) => notifications++;
		machine.Memory[100][0] = 'A';
		tty.StartOutput(machine.Memory, 100, 0, null);
		Finish(tty);
		machine.Devices.UpdateSettings();

		notifications.Should().Be(1);
		tty.GetOutputLine().Should().Be("A");
		tty.GetOutputLine().Should().BeNull();
	}

	[Fact]
	public void PendingReadCanReceiveInputAfterSettingsChange()
	{
		using var machine = Mix.CreateSynchronous();
		var tty = machine.Devices.Teletype;
		int requests = 0;
		tty.InputRequired += (_, _) =>
		{
			if (++requests == 1)
			{
				machine.Devices.UpdateSettings();
				tty.AddInputLine("Δ");
			}
		};

		tty.StartInput(machine.Memory, 100, 0, null);
		Finish(tty);

		requests.Should().Be(1);
		((char)machine.Memory[100][0]).Should().Be('Δ');
	}

	private static void Finish(TeletypeDevice tty)
	{
		for (int tick = 0; tty.Busy && tick < 10000; tick++)
			tty.Tick();
		tty.Busy.Should().BeFalse();
	}
}
