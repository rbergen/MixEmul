using MixAssembler;
using MixLib.Modules;

namespace MixLib.Tests.Execution;

public class IOInstructionTests
{
	[Theory]
	[InlineData(3986, "ABCDE")]
	[InlineData(3999, "HELLO")]
	public void TeletypeRoundTripIncludesLastMemoryWord(int address, string lastWord)
	{
		using var machine = Mix.CreateSynchronous();
		Load(machine, $" IN {address}(19)", $" OUT {address}(19)", " HLT");
		string input = "HELLO".PadRight(65) + "ABCDE";
		machine.Devices.Teletype.AddInputLine(input);
		machine.StepInstruction();
		machine.Devices.Teletype.Busy.Should().BeTrue();
		machine.StepInstruction();
		machine.StepInstruction().Should().Be(ModuleBase.RunStatus.Idle);

		for (int i = 0; i < lastWord.Length; i++)
			((char)machine.Memory[3999][i]).Should().Be(lastWord[i]);

		machine.Devices.Teletype.GetOutputLine().Should().Be(address == 3986 ? input : "HELLO");
	}

	[Theory]
	[InlineData("JBUS", true, true)]
	[InlineData("JBUS", false, false)]
	[InlineData("JRED", true, false)]
	[InlineData("JRED", false, true)]
	public void DeviceJumpUsesBusyState(string mnemonic, bool busy, bool taken)
	{
		using var machine = Mix.CreateSynchronous();
		Load(machine, $" {mnemonic} 10,1(19)");
		machine.Registers.RI1.LongValue = 2;
		if (busy)
			machine.Devices.Teletype.StartOutput(machine.Memory, 100, 0, null);

		machine.StepInstruction().Should().Be(ModuleBase.RunStatus.Stepping);
		machine.ProgramCounter.Should().Be(taken ? 12 : 1);
		machine.Registers.RJ.LongValue.Should().Be(taken ? 1 : 0);
	}

	[Theory]
	[InlineData(" IN -20(19)")]
	[InlineData(" OUT -20(19)")]
	[InlineData(" IN 0(18)")]
	[InlineData(" OUT 0(16)")]
	[InlineData(" IN 3999,1(19)")]
	[InlineData(" OUT 3999,1(19)")]
	public void InvalidTransferStopsBeforeStartingDevice(string instruction)
	{
		using var machine = Mix.CreateSynchronous();
		Load(machine, instruction);
		machine.Registers.RI1.LongValue = 1;
		machine.StepInstruction().Should().Be(ModuleBase.RunStatus.RuntimeError);
		machine.ProgramCounter.Should().Be(0);
		machine.Devices.IsAnyBusy.Should().BeFalse();
	}

	[Fact]
	public void ControlTransferFinishesAfterReturnToNormalMode()
	{
		using var machine = Mix.CreateSynchronous();
		Load(machine, " IN -20(19)", " HLT");
		machine.Mode = ModuleBase.RunMode.Control;
		machine.Devices.Teletype.AddInputLine("HELLO");
		machine.StepInstruction();
		machine.Devices.Teletype.Busy.Should().BeTrue();

		machine.Mode = ModuleBase.RunMode.Normal;
		machine.StepInstruction().Should().Be(ModuleBase.RunStatus.Idle);
		for (int i = 0; i < 5; i++)
			((char)machine.FullMemory[-20][i]).Should().Be("HELLO"[i]);
	}

	private static void Load(Mix machine, params string[] instructions)
	{
		var result = Assembler.Assemble([.. instructions, " END 0"]);
		result.Findings.ContainsErrors.Should().BeFalse();
		machine.LoadInstructionInstances(result.Instances, result.Symbols).Should().BeTrue();
	}
}
