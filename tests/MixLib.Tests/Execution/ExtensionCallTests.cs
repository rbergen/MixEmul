using System;
using System.Collections;
using MixAssembler;
using MixLib.Instruction;
using MixLib.Misc;
using MixLib.Modules;
using MixLib.Type;
using static MixLib.ExtensionResource;
using static MixLib.Modules.ModuleBase;

namespace MixLib.Tests.Execution;

public class ExtensionCallTests
{
	private static Mix Create(ExtensionResource inputs, ExtensionResource outputs, string operand, params string[] body)
	{
		var set = InstructionSet.CreateMain([], [new("TEST", 5, 8, 3, inputs, outputs)]);
		var machine = Mix.CreateSynchronous(set);
		machine.SetFloatingPointModuleEnabled(true);
		machine.LoadInstruction($"TEST {operand}");
		var module = machine.FloatingPointModule;
		var program = Assembler.Assemble(["TEST EQU *", .. body, "EXIT HLT 0", " END 0"], module.Memory.Instructions);
		program.Findings.ContainsErrors.Should().BeFalse();
		module.LoadInstructionInstances(program.Instances, program.Symbols).Should().BeTrue();
		return machine;
	}

	[Fact]
	public void EntrySnapshotsSignedOperandsBeforeClearingUndeclaredRegisters()
	{
		using var machine = Create(I | V | X | I6 | J | OV, A | X | I3 | CI, "-7,2",
			" LDA [V]", " LDX [I](0:2)", " LD3 [I](3:3)", " CMPA [V]", " JMP EXIT");
		var r = machine.Registers;
		r.RA.LongValue = 15;
		r.RX.LongValue = -50;
		r.RI2.LongValue = 27;
		r.RI6.LongValue = -6;
		r.RJ.LongValue = 80;
		r.OverflowIndicator = true;
		r.CompareIndicator = Registers.CompValues.Greater;
		machine.Memory[20].Sign = Word.Signs.Negative;
		machine.FloatingPointModule.BreakpointManager = new EntryBreakpoint();

		machine.StepInstruction().Should().Be(RunStatus.BreakpointReached);
		machine.Mode.Should().Be(RunMode.Module);
		r.RA.LongValue.Should().Be(0);
		r.RI2.LongValue.Should().Be(0);
		r.RX.LongValue.Should().Be(-50);
		r.RI6.LongValue.Should().Be(-6);
		r.RJ.LongValue.Should().Be(80);
		r.OverflowIndicator.Should().BeTrue();
		r.CompareIndicator.Should().Be(Registers.CompValues.Equal);
		machine.Memory[20].LongValue = 77;

		machine.StepInstruction().Should().Be(RunStatus.Stepping);
		machine.Mode.Should().Be(RunMode.Normal);
		machine.ProgramCounter.Should().Be(1);
		machine.TickCounter.Should().Be(3);
		r.RA.LongValue.Should().Be(0);
		r.RA.Sign.Should().Be(Word.Signs.Negative);
		r.RX.LongValue.Should().Be(-7);
		r.RI2.LongValue.Should().Be(27);
		r.RI3.LongValue.Should().Be(2);
		r.RJ.LongValue.Should().Be(80);
		r.CompareIndicator.Should().Be(Registers.CompValues.Equal);
		machine.Memory[20].LongValue.Should().Be(77);
	}

	[Fact]
	public void NoValueInputSkipsAddressLookupAndReturnsOnlyDeclaredResults()
	{
		using var machine = Create(I, J | OV, "-10", " ENTA 99", " JMP EXIT");
		var r = machine.Registers;
		r.RA.LongValue = -3;
		r.OverflowIndicator = true;
		r.CompareIndicator = Registers.CompValues.Less;
		machine.StepInstruction().Should().Be(RunStatus.Stepping);
		r.RA.LongValue.Should().Be(-3);
		r.RJ.LongValue.Should().Be(2);
		r.OverflowIndicator.Should().BeFalse();
		r.CompareIndicator.Should().Be(Registers.CompValues.Less);
	}

	[Fact]
	public void MoveReadsControlOperandAndRestoresControlMode()
	{
		using var machine = Create(V, A, "-1", " ENT1 20", " MOVE [V](1)", " LDA 20");
		machine.Mode = RunMode.Control;
		machine.Memory[-1].LongValue = -49;
		machine.StepInstruction().Should().Be(RunStatus.Stepping);
		machine.Registers.RA.LongValue.Should().Be(-49);
		machine.Registers.RI1.LongValue.Should().Be(0);
		machine.Mode.Should().Be(RunMode.Control);
	}

	[Theory]
	[InlineData("HLT 7")]
	[InlineData("LDA [I]")]
	[InlineData("STA -1")]
	[InlineData("STX 0,1")]
	[InlineData("MOVE 5(1)")]
	[InlineData("MOVE [I](2)")]
	public void FaultDiscardsOutputsAndRestoresControlCaller(string operation)
	{
		using var machine = Create(V, A | X | I1 | CI | OV, "10", " ENTA 90", " ENN1 1", $" {operation}");
		machine.Mode = RunMode.Control;
		machine.Registers.RA.LongValue = -33;
		machine.Registers.OverflowIndicator = true;
		machine.StepInstruction().Should().Be(RunStatus.RuntimeError);
		machine.Mode.Should().Be(RunMode.Control);
		machine.ProgramCounter.Should().Be(0);
		machine.Registers.RA.LongValue.Should().Be(-33);
		machine.Registers.RI1.LongValue.Should().Be(0);
		machine.Registers.OverflowIndicator.Should().BeTrue();
	}

	[Fact]
	public void DisablingPausedModuleDiscardsWorkingRegisters()
	{
		using var machine = Create(None, A, "0", " ENTA 8");
		machine.Registers.RA.LongValue = -20;
		machine.FloatingPointModule.BreakpointManager = new EntryBreakpoint();
		machine.StepInstruction().Should().Be(RunStatus.BreakpointReached);
		machine.SetFloatingPointModuleEnabled(false);
		machine.Mode.Should().Be(RunMode.Normal);
		machine.Registers.RA.LongValue.Should().Be(-20);
		machine.ProgramCounter.Should().Be(0);
	}

	[Theory]
	[InlineData("STA [V]")]
	[InlineData("JMP [I]")]
	[InlineData("ENTA [V]")]
	[InlineData("LDA [I],1")]
	[InlineData("LDA [V]+1")]
	public void RejectInvalidModuleOperands(string source)
	{
		Assembler.AssembleInstruction(source, 0, null, InstructionSet.ExtensionModule).Instance.Should().BeNull();
		Assembler.AssembleInstruction("LDA [V]", 0).Instance.Should().BeNull();
	}

	[Fact]
	public void CustomDefinitionsCannotReplaceExistingInstructionsOrWriteParameters()
	{
		var valid = new ExtensionDefinition("TEST", 5, 8, 3, None, A);
		foreach (var invalid in new[] { valid with { Outputs = I }, valid with { Outputs = V },
			valid with { Mnemonic = "ADD" }, valid with { Mnemonic = "FIX" }, valid with { Field = 5 },
			valid with { Opcode = 1 }, valid with { Ticks = 0 }, valid with { Field = 64 } })
			Assert.Throws<ArgumentException>(() => InstructionSet.CreateMain([], [invalid]));
	}

	[Theory]
	[InlineData("OTHER NOP", "EXIT HLT 0")]
	[InlineData("TEST NOP", "OTHER HLT 0")]
	[InlineData("TEST EQU *", "EXIT HLT 0")]
	[InlineData("TEST EQU -1", "EXIT HLT 0")]
	public void FailedReloadPreservesBoundImage(string first, string second)
	{
		using var machine = Create(None, A, "0", "OFLO ENTA 42");
		var module = machine.FloatingPointModule;
		var candidate = Assembler.Assemble([first, second, " END 0"], module.Memory.Instructions);
		candidate.Findings.ContainsErrors.Should().BeFalse();
		module.LoadInstructionInstances(candidate.Instances, candidate.Symbols).Should().BeFalse();
		machine.StepInstruction().Should().Be(RunStatus.Stepping);
		machine.Registers.RA.LongValue.Should().Be(42);
	}

	[Theory]
	[InlineData("LDA [I](0:2)")]
	[InlineData("MOVE [V]")]
	[InlineData("[NAND] [V]")]
	public void ModuleInputSurvivesDisassembly(string source)
	{
		var result = Assembler.AssembleInstruction(source, 0, null, InstructionSet.ExtensionModule);
		new InstructionText((MixInstruction.Instance)result.Instance)
			.InstanceText.Should().Be(source);
	}

	[Fact]
	public void MoveChecksEveryInputBeforeCopyingIt()
	{
		using var machine = Create(I, A, "0", " ENT1 20", " MOVE [I](2)");
		machine.StepInstruction().Should().Be(RunStatus.RuntimeError);
		machine.FloatingPointModule.Memory[20].LongValue.Should().Be(machine.Memory[0].LongValue);
		machine.FloatingPointModule.Memory[21].LongValue.Should().Be(0);
		machine.Registers.RI1.LongValue.Should().Be(0);
	}

	[Fact]
	public void InvalidValueAddressFailsBeforeEntry()
	{
		using var machine = Create(V, A, "-1", " ENTA 42");
		machine.Registers.RA.LongValue = 15;
		machine.StepInstruction().Should().Be(RunStatus.RuntimeError);
		machine.Registers.RA.LongValue.Should().Be(15);
		machine.Mode.Should().Be(RunMode.Normal);
		machine.ProgramCounter.Should().Be(0);
	}

	private sealed class EntryBreakpoint : IBreakpointManager
	{
		public ICollection Breakpoints => new[] { 0 };
		public bool IsBreakpointSet(int address) => address == 0;
	}
}
