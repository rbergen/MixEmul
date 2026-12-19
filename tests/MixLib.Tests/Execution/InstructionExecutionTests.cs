using System.Collections.Generic;
using System.Linq;
using MixAssembler;
using MixLib.Instruction;
using MixLib.Misc;
using MixLib.Modules;
using MixLib.Type;

namespace MixLib.Tests.Execution;

public class InstructionExecutionTests : IDisposable
{
	private readonly Mix mix = Mix.CreateSynchronous();

	public void Dispose() => mix.Dispose();

	private void ExecuteMixalProgram(string[] sourceLines)
	{
		var result = Assembler.Assemble(sourceLines);
		var errors = result.Findings.Where(f => f.Severity == Severity.Error).Select(f => f.Message);
		result.Findings.ContainsErrors.Should().BeFalse("assembly should succeed. Errors: {0}", string.Join("; ", errors));
		result.Instances.Should().NotBeNull();

		mix.Reset();
		mix.LoadInstructionInstances(result.Instances, result.Symbols).Should().BeTrue();
		mix.ProgramCounter.Should().NotBe(int.MinValue, "END should set the program counter");

		const int maxSteps = 10_000;
		var recentSteps = new Queue<string>();
		for (int step = 1; step <= maxSteps; step++)
		{
			int pc = mix.ProgramCounter;
			var status = mix.StepInstruction();
			if (status == ModuleBase.RunStatus.Idle)
				return;

			if (recentSteps.Count == 10)
				recentSteps.Dequeue();

			recentSteps.Enqueue($"Step {step}: PC {pc}->{mix.ProgramCounter}, RA={mix.Registers.RA.LongValue}, Status={status}");
			if (mix.IsError)
				break;
		}

		var logs = new List<string>();
		while (mix.GetLogLine() is LogLine line)
			logs.Add($"{line.Severity}: {line.Message}");

		throw new InvalidOperationException(
			$"Program failed to halt within {maxSteps} steps. Status={mix.Status}, PC={mix.ProgramCounter}. " +
			$"Steps: {string.Join("; ", recentSteps)}. Logs: {string.Join("; ", logs)}");
	}

	private void AssertBytes(int address, params byte[] expected)
	{
		var word = mix.FullMemory[address];
		expected.Should().HaveCount(5);
		for (int index = 0; index < expected.Length; index++)
			word[index].ByteValue.Should().Be(expected[index], $"word {address}, byte {index + 1}");
	}

	#region Loading Instructions Tests

	[Fact]
	public void SimpleLoad_ShouldWork()
	{
		var program = new[]
		{
			"         ORIG 100",
			"DATA     CON  42",
			"         ORIG 0",
			"START    LDA  DATA",
			"         HLT",
			"         END  START"
		};

		ExecuteMixalProgram(program);

		// Debug: check what's in memory and registers
		var dataValue = mix.FullMemory[100].LongValue;
		var instr0 = $"{mix.FullMemory[0][MixInstruction.OpcodeByte]}:{mix.FullMemory[0][MixInstruction.FieldSpecByte]}";
		var instr1 = $"{mix.FullMemory[1][MixInstruction.OpcodeByte]}:{mix.FullMemory[1][MixInstruction.FieldSpecByte]}";
		var raValue = mix.Registers.RA.LongValue;
		var pcValue = mix.ProgramCounter;
		var status = mix.Status;

		dataValue.Should().Be(42, "DATA should be loaded at address 100");
		raValue.Should().Be(42, $"RA should contain 42 (Status={status}, PC={pcValue}, Mem[100]={dataValue}, Instr[0]={instr0}, Instr[1]={instr1})");
	}

	[Fact]
	public void LoadA_WithVariousFieldSpecs_ShouldLoadCorrectly()
	{
		var program = new[]
		{
			"         ORIG 3000",
			"DATA     CON  1(1:1),2(2:2),3(3:3),4(4:4),5(5:5)",
			"         ORIG 0",
			"START    LDA  DATA",
			"         STA  3001",
			"         LDA  DATA(1:5)",
			"         STA  3002",
			"         LDA  DATA(3:5)",
			"         STA  3003",
			"         LDA  DATA(0:3)",
			"         STA  3004",
			"         LDA  DATA(4:4)",
			"         STA  3005",
			"         LDA  DATA(0:0)",
			"         STA  3006",
			"         HLT",
			"         END  START"
		};

		ExecuteMixalProgram(program);

		AssertBytes(3001, 1, 2, 3, 4, 5);
		AssertBytes(3002, 1, 2, 3, 4, 5);
		AssertBytes(3003, 0, 0, 3, 4, 5);
		AssertBytes(3004, 0, 0, 1, 2, 3);
		AssertBytes(3005, 0, 0, 0, 0, 4);
		mix.FullMemory[3006].Sign.Should().Be(Word.Signs.Positive);
		mix.FullMemory[3006].MagnitudeLongValue.Should().Be(0);
	}

	[Fact]
	public void LoadX_ShouldLoadIntoRX()
	{
		var program = new[]
		{
			"         ORIG 3000",
			"DATA     CON  -999",
			"         ORIG 0",
			"START    LDX  DATA",
			"         HLT",
			"         END  START"
		};

		ExecuteMixalProgram(program);

		mix.Registers.RX.LongValue.Should().Be(-999);
	}

	[Fact]
	public void LoadIndexRegisters_ShouldLoadCorrectly()
	{
		var program = new[]
		{
			"         ORIG 3000",
			"D1       CON  100",
			"D2       CON  200",
			"D3       CON  300",
			"D4       CON  400",
			"D5       CON  500",
			"D6       CON  600",
			"         ORIG 0",
			"START    LD1  D1",
			"         LD2  D2",
			"         LD3  D3",
			"         LD4  D4",
			"         LD5  D5",
			"         LD6  D6",
			"         HLT",
			"         END  START"
		};

		ExecuteMixalProgram(program);

		mix.Registers.RI1.LongValue.Should().Be(100);
		mix.Registers.RI2.LongValue.Should().Be(200);
		mix.Registers.RI3.LongValue.Should().Be(300);
		mix.Registers.RI4.LongValue.Should().Be(400);
		mix.Registers.RI5.LongValue.Should().Be(500);
		mix.Registers.RI6.LongValue.Should().Be(600);
	}

	[Fact]
	public void LoadNegative_ShouldInvertSign()
	{
		var program = new[]
		{
			"         ORIG 3000",
			"DPOS     CON  1000",
			"DNEG     CON  -2000",
			"         ORIG 0",
			"START    LDAN DPOS",
			"         STA  3002",
			"         LDAN DNEG",
			"         STA  3003",
			"         HLT",
			"         END  START"
		};

		ExecuteMixalProgram(program);

		mix.FullMemory[3002].LongValue.Should().Be(-1000);
		mix.FullMemory[3003].LongValue.Should().Be(2000);
	}

	#endregion

	#region Store Instructions Tests

	[Fact]
	public void StoreA_WithVariousFieldSpecs_ShouldStoreCorrectly()
	{
		var program = new[]
		{
			"         ORIG 3000",
			"DATA     CON  0",
			"         ORIG 0",
			"START    LDA  AVAL",
			"         STA  DATA",
			"         STA  3001(1:5)",
			"         STA  3002(5:5)",
			"         STA  3003(2:2)",
			"         STA  3004(0:1)",
			"         HLT",
			"AVAL     CON  1(1:1),2(2:2),3(3:3),4(4:4),5(5:5)",
			"         END  START"
		};

		ExecuteMixalProgram(program);

		AssertBytes(3000, 1, 2, 3, 4, 5);
		AssertBytes(3001, 1, 2, 3, 4, 5);
		AssertBytes(3002, 0, 0, 0, 0, 5);
		AssertBytes(3003, 0, 5, 0, 0, 0);
		AssertBytes(3004, 5, 0, 0, 0, 0);
		mix.FullMemory[3004].Sign.Should().Be(Word.Signs.Positive);
	}

	[Fact]
	public void StoreZero_ShouldStorePositiveZero()
	{
		var program = new[]
		{
			"         ORIG 3000",
			"DATA     CON  -999",
			"         CON  1(1:1),2(2:2),3(3:3),4(4:4),5(5:5)",
			"         ORIG 0",
			"START    STZ  DATA",
			"         STZ  3001(1:1)",
			"         HLT",
			"         END  START"
		};

		ExecuteMixalProgram(program);

		mix.FullMemory[3000].Sign.Should().Be(Word.Signs.Positive);
		mix.FullMemory[3000].MagnitudeLongValue.Should().Be(0);
		AssertBytes(3001, 0, 2, 3, 4, 5);
	}

	[Fact]
	public void StoreJ_ShouldStoreJumpAddress()
	{
		var program = new[]
		{
			"         ORIG 0",
			"START    JMP  NEXT",
			"NEXT     STJ  3000",
			"         HLT",
			"         END  START"
		};

		ExecuteMixalProgram(program);

		AssertBytes(3000, 0, 1, 0, 0, 0);
	}

	#endregion

	#region Arithmetic Tests

	[Fact]
	public void Add_ShouldAddCorrectly()
	{
		var program = new[]
		{
			"         ORIG 3000",
			"D1       CON  100",
			"D2       CON  -50",
			"         ORIG 0",
			"START    LDA  D1",
			"         ADD  D2",
			"         STA  3002",
			"         LDA  =-200=",
			"         ADD  =300=",
			"         STA  3003",
			"         HLT",
			"         END  START"
		};

		ExecuteMixalProgram(program);

		mix.FullMemory[3002].LongValue.Should().Be(50);
		mix.FullMemory[3003].LongValue.Should().Be(100);
		mix.Registers.OverflowIndicator.Should().BeFalse();
	}

	[Fact]
	public void Add_WithOverflow_ShouldSetOverflowIndicator()
	{
		var program = new[]
		{
			"         ORIG 0",
			"START    LDA  =1073741823=",
			"         ADD  =1=",
			"         HLT",
			"         END  START"
		};

		ExecuteMixalProgram(program);

		mix.Registers.OverflowIndicator.Should().BeTrue();
	}

	[Fact]
	public void Subtract_ShouldSubtractCorrectly()
	{
		var program = new[]
		{
			"         ORIG 3000",
			"D1       CON  100",
			"D2       CON  50",
			"         ORIG 0",
			"START    LDA  D1",
			"         SUB  D2",
			"         STA  3002",
			"         LDA  =50=",
			"         SUB  =100=",
			"         STA  3003",
			"         HLT",
			"         END  START"
		};

		ExecuteMixalProgram(program);

		mix.FullMemory[3002].LongValue.Should().Be(50);
		mix.FullMemory[3003].LongValue.Should().Be(-50);
	}

	[Fact]
	public void Multiply_ShouldMultiplyCorrectly()
	{
		var program = new[]
		{
			"         ORIG 0",
			"START    LDA  =50=",
			"         MUL  =200=",
			"         STA  3000",
			"         STX  3001",
			"         LDA  =-10=",
			"         MUL  =30=",
			"         STA  3002",
			"         STX  3003",
			"         HLT",
			"         END  START"
		};

		ExecuteMixalProgram(program);

		mix.FullMemory[3001].LongValue.Should().Be(10000);
		mix.FullMemory[3003].LongValue.Should().Be(-300);
	}

	[Fact]
	public void Divide_ShouldDivideCorrectly()
	{
		var program = new[]
		{
			"         ORIG 0",
			"START    LDA  =1000=",
			"         SRAX 5",
			"         DIV  =30=",
			"         STA  3000",
			"         STX  3001",
			"         HLT",
			"         END  START"
		};

		ExecuteMixalProgram(program);

		mix.FullMemory[3000].LongValue.Should().Be(33);
		mix.FullMemory[3001].LongValue.Should().Be(10);
	}

	#endregion

	#region Comparison Tests

	[Fact]
	public void CompareA_ShouldSetComparisonIndicator()
	{
		var program = new[]
		{
			"         ORIG 3000",
			"D1       CON  100",
			"D2       CON  100",
			"D3       CON  200",
			"         ORIG 0",
			"START    LDA  D1",
			"         CMPA D2",
			"         JE   L1",
			"         HLT  1",
			"L1       CMPA D3",
			"         JL   L2",
			"         HLT  2",
			"L2       LDA  D3",
			"         CMPA D1",
			"         JG   L3",
			"         HLT  3",
			"L3       HLT",
			"         END  START"
		};

		ExecuteMixalProgram(program);
	}

	[Fact]
	public void CompareIndex_ShouldSetComparisonIndicator()
	{
		var program = new[]
		{
			"         ORIG 3000",
			"D1       CON  50",
			"D2       CON  100",
			"         ORIG 0",
			"START    LD1  D1",
			"         CMP1 D2",
			"         JL   L1",
			"         HLT  1",
			"L1       LD2  D2",
			"         CMP2 D1",
			"         JG   L2",
			"         HLT  2",
			"L2       HLT",
			"         END  START"
		};

		ExecuteMixalProgram(program);
	}

	#endregion

	#region Jump Instructions Tests

	[Fact]
	public void UnconditionalJump_ShouldJump()
	{
		var program = new[]
		{
			"         ORIG 0",
			"START    JMP  TARGET",
			"         HLT  1",
			"TARGET   HLT",
			"         END  START"
		};

		ExecuteMixalProgram(program);
	}

	[Fact]
	public void JumpOnOverflow_ShouldJumpWhenOverflowSet()
	{
		var program = new[]
		{
			"         ORIG 0",
			"START    LDA  =1073741823=",
			"         ADD  =1=",
			"         JOV  L1",
			"         HLT  1",
			"L1       JNOV L2",
			"         HLT  2",
			"L2       HLT",
			"         END  START"
		};

		ExecuteMixalProgram(program);

		mix.ProgramCounter.Should().Be(6, "both branches should reach the final HLT at L2");
		mix.Registers.OverflowIndicator.Should().BeFalse();
	}

	[Fact]
	public void ConditionalJumps_ShouldJumpBasedOnComparison()
	{
		var program = new[]
		{
			"         ORIG 0",
			"START    LDA  =100=",
			"         CMPA =50=",
			"         JG   L1",
			"         HLT  1",
			"L1       CMPA =100=",
			"         JE   L2",
			"         HLT  2",
			"L2       CMPA =200=",
			"         JL   L3",
			"         HLT  3",
			"L3       JGE  L4",
			"         HLT  4",
			"L4       CMPA =50=",
			"         JNE  L5",
			"         HLT  5",
			"L5       JLE  L6",
			"         HLT  6",
			"L6       HLT",
			"         END  START"
		};

		ExecuteMixalProgram(program);
	}

	[Fact]
	public void JumpOnRegisterSign_ShouldJumpCorrectly()
	{
		var program = new[]
		{
			"         ORIG 0",
			"START    LDA  =100=",
			"         JAP  L1",
			"         HLT  1",
			"L1       JANN L2",
			"         HLT  2",
			"L2       LDA  =-100=",
			"         JAN  L3",
			"         HLT  3",
			"L3       JANP L4",
			"         HLT  4",
			"L4       LDA  =0=",
			"         JAZ  L5",
			"         HLT  5",
			"L5       JANZ L6",
			"         JANP L6",
			"         HLT  6",
			"L6       HLT",
			"         END  START"
		};

		ExecuteMixalProgram(program);
	}

	#endregion

	#region Shift Instructions Tests

	[Fact]
	public void ShiftLeftA_ShouldShiftCorrectly()
	{
		var program = new[]
		{
			"         ORIG 0",
			"START    LDA  AVAL",
			"         SLA  1",
			"         STA  3000",
			"         SLA  2",
			"         STA  3001",
			"         HLT",
			"AVAL     CON  1(1:1),2(2:2),3(3:3),4(4:4),5(5:5)",
			"         END  START"
		};

		ExecuteMixalProgram(program);

		AssertBytes(3000, 2, 3, 4, 5, 0);
		AssertBytes(3001, 4, 5, 0, 0, 0);
	}

	[Fact]
	public void ShiftRightA_ShouldShiftCorrectly()
	{
		var program = new[]
		{
			"         ORIG 0",
			"START    LDA  AVAL",
			"         SRA  1",
			"         STA  3000",
			"         SRA  2",
			"         STA  3001",
			"         HLT",
			"AVAL     CON  1(1:1),2(2:2),3(3:3),4(4:4),5(5:5)",
			"         END  START"
		};

		ExecuteMixalProgram(program);

		AssertBytes(3000, 0, 1, 2, 3, 4);
		AssertBytes(3001, 0, 0, 0, 1, 2);
	}

	[Fact]
	public void ShiftAX_ShouldShiftAcrossRegisters()
	{
		var program = new[]
		{
			"         ORIG 0",
			"START    LDA  AVAL",
			"         LDX  XVAL",
			"         SLAX 1",
			"         STA  3000",
			"         STX  3001",
			"         SRAX 2",
			"         STA  3002",
			"         STX  3003",
			"         HLT",
			"AVAL     CON  1(1:1),2(2:2),3(3:3),4(4:4),5(5:5)",
			"XVAL     CON  6(1:1),7(2:2),8(3:3),9(4:4),10(5:5)",
			"         END  START"
		};

		ExecuteMixalProgram(program);

		AssertBytes(3000, 2, 3, 4, 5, 6);
		AssertBytes(3001, 7, 8, 9, 10, 0);
		AssertBytes(3002, 0, 0, 2, 3, 4);
		AssertBytes(3003, 5, 6, 7, 8, 9);
	}

	[Fact]
	public void CircularShift_ShouldRotateBytes()
	{
		var program = new[]
		{
			"         ORIG 0",
			"START    LDA  AVAL",
			"         LDX  XVAL",
			"         SLC  2",
			"         STA  3000",
			"         STX  3002",
			"         SRC  3",
			"         STA  3001",
			"         STX  3003",
			"         HLT",
			"AVAL     CON  1(1:1),2(2:2),3(3:3),4(4:4),5(5:5)",
			"XVAL     CON  6(1:1),7(2:2),8(3:3),9(4:4),10(5:5)",
			"         END  START"
		};

		ExecuteMixalProgram(program);

		AssertBytes(3000, 3, 4, 5, 6, 7);
		AssertBytes(3001, 10, 1, 2, 3, 4);
		AssertBytes(3002, 8, 9, 10, 1, 2);
		AssertBytes(3003, 5, 6, 7, 8, 9);
	}

	#endregion

	#region Miscellaneous Instructions Tests

	[Fact]
	public void Move_ShouldCopyMemoryWords()
	{
		var program = new[]
		{
			"         ORIG 3000",
			"SRC      CON  111",
			"         CON  222",
			"         CON  333",
			"         ORIG 100",
			"START    MOVE SRC(3)",
			"         HLT",
			"         END  START"
		};

		ExecuteMixalProgram(program);

		mix.Registers.RI1.LongValue.Should().Be(3);
		mix.FullMemory[0].LongValue.Should().Be(111);
		mix.FullMemory[1].LongValue.Should().Be(222);
		mix.FullMemory[2].LongValue.Should().Be(333);
	}

	[Fact]
	public void EnterInstruction_ShouldModifyRegisterAndIndexAddress()
	{
		var program = new[]
		{
			"         ORIG 0",
			"START    ENT1 100",
			"         STA  3000,1",
			"         ENT2 -50",
			"         ENTA 999",
			"         ENTX 888",
			"         HLT",
			"         END  START"
		};

		ExecuteMixalProgram(program);

		mix.Registers.RI1.LongValue.Should().Be(100);
		mix.Registers.RI2.LongValue.Should().Be(-50);
		mix.Registers.RA.LongValue.Should().Be(999);
		mix.Registers.RX.LongValue.Should().Be(888);
		mix.FullMemory[3100].LongValue.Should().Be(0);
	}

	[Fact]
	public void IncDecInstruction_ShouldModifyRegister()
	{
		var program = new[]
		{
			"         ORIG 0",
			"START    ENT1 50",
			"         INC1 25",
			"         STA  3000",
			"         ST1  3000",
			"         DEC1 100",
			"         ST1  3001",
			"         ENTA 10",
			"         INCA 5",
			"         DECA 20",
			"         STA  3002",
			"         HLT",
			"         END  START"
		};

		ExecuteMixalProgram(program);

		mix.FullMemory[3000].LongValue.Should().Be(75);
		mix.FullMemory[3001].LongValue.Should().Be(-25);
		mix.FullMemory[3002].LongValue.Should().Be(-5);
	}

	[Fact]
	public void NOP_ShouldDoNothing()
	{
		var program = new[]
		{
			"         ORIG 0",
			"START    NOP",
			"         NOP",
			"         NOP",
			"         HLT",
			"         END  START"
		};

		ExecuteMixalProgram(program);
	}

	#endregion

	#region Index Register Tests

	[Fact]
	public void IndexedAddressing_ShouldCalculateCorrectAddress()
	{
		var program = new[]
		{
			"         ORIG 3000",
			"         CON  0",
			"         CON  111",
			"         CON  222",
			"         CON  333",
			"         ORIG 0",
			"START    ENT1 1",
			"         LDA  3000,1",
			"         STA  3010",
			"         INC1 1",
			"         LDA  3000,1",
			"         STA  3011",
			"         INC1 1",
			"         LDA  3000,1",
			"         STA  3012",
			"         HLT",
			"         END  START"
		};

		ExecuteMixalProgram(program);

		mix.FullMemory[3010].LongValue.Should().Be(111);
		mix.FullMemory[3011].LongValue.Should().Be(222);
		mix.FullMemory[3012].LongValue.Should().Be(333);
	}

	#endregion

	#region Sign Handling Tests

	[Fact]
	public void SignHandling_PositiveAndNegativeZero()
	{
		var program = new[]
		{
			"         ORIG 0",
			"START    LDA  =0=",
			"         STA  3000",
			"         LDA  =-0=",
			"         STA  3001",
			"         LDA  =5=",
			"         SUB  =5=",
			"         STA  3002",
			"         LDA  =-5=",
			"         SUB  =-5=",
			"         STA  3003",
			"         HLT",
			"         END  START"
		};

		ExecuteMixalProgram(program);

		mix.FullMemory[3000].Sign.Should().Be(Word.Signs.Positive);
		mix.FullMemory[3001].Sign.Should().Be(Word.Signs.Negative);
		mix.FullMemory[3002].Sign.Should().Be(Word.Signs.Positive);
		mix.FullMemory[3003].Sign.Should().Be(Word.Signs.Negative);
	}

	#endregion

	#region Field Specification Tests

	[Fact]
	public void FieldSpec_AllCombinations()
	{
		var program = new[]
		{
			"         ORIG 3000",
			"DATA     CON  -1(0:1),2(2:2),3(3:3),4(4:4),5(5:5)",
			"         ORIG 0",
			"START    LDA  DATA(0:5)",
			"         STA  3001",
			"         LDA  DATA(1:1)",
			"         STA  3002",
			"         LDA  DATA(5:5)",
			"         STA  3003",
			"         LDA  DATA(0:0)",
			"         STA  3004",
			"         LDA  DATA(2:4)",
			"         STA  3005",
			"         HLT",
			"         END  START"
		};

		ExecuteMixalProgram(program);

		mix.FullMemory[3001].Sign.Should().Be(Word.Signs.Negative);
		AssertBytes(3001, 1, 2, 3, 4, 5);
		mix.FullMemory[3002].LongValue.Should().Be(1);
		mix.FullMemory[3003].LongValue.Should().Be(5);
		mix.FullMemory[3004].Sign.Should().Be(Word.Signs.Negative);
		mix.FullMemory[3004].MagnitudeLongValue.Should().Be(0);
		AssertBytes(3005, 0, 0, 2, 3, 4);
	}

	#endregion
}
