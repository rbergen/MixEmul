using System;
using System.Collections.Generic;
using System.Linq;
using MixLib.Instruction;
using MixLib.Type;

namespace MixLib.Tests;

public class InstructionSetTests
{
	[Fact]
	public void EveryPredefinedSubsetSelectsOnlyTheRequestedDefinitions()
	{
		(string Name, byte Opcode, int Field, string Fallback)[] choices =
		[
			("FADD", 1, 6, "ADD"), ("FSUB", 2, 6, "SUB"), ("FMUL", 3, 6, "MUL"),
			("FDIV", 4, 6, "DIV"), ("FCMP", 56, 6, "CMPA"), ("FLOT", 5, 6, null), ("FIX", 5, 7, null),
			("AND", 5, 3, null), ("OR", 5, 4, null), ("XOR", 5, 5, null)
		];

		for (int mask = 0; mask < 1 << choices.Length; mask++)
		{
			var selected = choices.Where((_, i) => (mask & 1 << i) != 0).Select(c => c.Name).ToHashSet();
			var set = InstructionSet.CreateMain(selected);
			foreach (var (name, opcode, field, fallback) in choices)
			{
				var expected = selected.Contains(name) ? name : fallback;
				Assert.Equal(expected, set.GetInstruction(opcode, new FieldSpec(field))?.Mnemonic);
				(set[name] != null).Should().Be(selected.Contains(name));
			}
		}
	}

	[Fact]
	public void InvalidSelectionsCannotModifyDefaultInstructions()
	{
		Assert.Throws<ArgumentException>(() => InstructionSet.CreateMain(["FLOT", "FLOT"]));
		Assert.Throws<ArgumentException>(() => InstructionSet.CreateMain(["FIX", "ADD"]));
		Assert.Throws<ArgumentException>(() => InstructionSet.CreateMain(["UNKNOWN"]));
		Assert.Throws<ArgumentException>(() => Mix.CreateSynchronous(InstructionSet.ExtensionModule));
		InstructionSet.Instance["FLOT"].Should().NotBeNull();
	}

	[Theory]
	[InlineData(1, "ADD", "FADD")]
	[InlineData(2, "FSUB", "SUB")]
	[InlineData(3, "FMUL", "MUL")]
	[InlineData(4, "DIV", "FDIV")]
	[InlineData(56, "CMPA", "FCMP")]
	public void OpcodeListingIncludesBothVariantsInMnemonicOrder(byte opcode, string first, string second)
	{
		InstructionSet.Instance[opcode].Select(i => i.Mnemonic).Should().Equal(first, second);
	}

	[Fact]
	public void UnknownOpcodeHasNoInstructions()
	{
		InstructionSet.Instance[64].Should().BeEmpty();
		InstructionSet.Instance.GetInstruction(64, new FieldSpec(0)).Should().BeNull();
	}

	[Fact]
	public void EveryEncodingResolvesToTheSameEntryByMnemonic()
	{
		var instructions = InstructionSet.Instance;
		var names = new HashSet<string>();
		var word = new FullWord();
		for (byte opcode = 0; opcode < 64; opcode++)
		{
			for (int field = 0; field < 64; field++)
			{
				var instruction = instructions.GetInstruction(opcode, new FieldSpec(field));
				word[MixInstruction.OpcodeByte] = opcode;
				word[MixInstruction.FieldSpecByte] = field;
				instructions.GetInstruction(word).Should().BeSameAs(instruction);
				if (instruction == null)
					continue;

				names.Add(instruction.Mnemonic);
				instructions[instruction.Mnemonic].Should().BeSameAs(instruction);
				instruction.Opcode.Should().Be(opcode);
			}
		}

		names.Should().HaveCount(158);
	}

	[Theory]
	[InlineData(1, "ADD", "FADD")]
	[InlineData(2, "SUB", "FSUB")]
	[InlineData(3, "MUL", "FMUL")]
	[InlineData(4, "DIV", "FDIV")]
	[InlineData(56, "CMPA", "FCMP")]
	public void FloatingPointFieldOverridesTheDefault(byte opcode, string integer, string floatingPoint)
	{
		var instructions = InstructionSet.Instance;
		instructions.GetInstruction(opcode, new FieldSpec(5)).Mnemonic.Should().Be(integer);
		instructions.GetInstruction(opcode, new FieldSpec(6)).Mnemonic.Should().Be(floatingPoint);
	}

	[Theory]
	[InlineData(39, "JMP JSJ JOV JNOV JL JE JG JGE JNE JLE")]
	[InlineData(40, "JAN JAZ JAP JANN JANZ JANP JAE JAO")]
	[InlineData(41, "J1N J1Z J1P J1NN J1NZ J1NP")]
	[InlineData(46, "J6N J6Z J6P J6NN J6NZ J6NP")]
	[InlineData(47, "JXN JXZ JXP JXNN JXNZ JXNP JXE JXO")]
	[InlineData(48, "INCA DECA ENTA ENNA")]
	[InlineData(55, "INCX DECX ENTX ENNX")]
	[InlineData(6, "SLA SRA SLAX SRAX SLC SRC SLB SRB")]
	public void FixedFieldsSelectOnlyDefinedOperations(byte opcode, string mnemonics)
	{
		var names = mnemonics.Split(' ');
		for (int field = 0; field < names.Length; field++)
			InstructionSet.Instance.GetInstruction(opcode, new FieldSpec(field)).Mnemonic.Should().Be(names[field]);

		InstructionSet.Instance.GetInstruction(opcode, new FieldSpec(names.Length)).Should().BeNull();
	}

	[Fact]
	public void InvalidIndexAndFieldAreReportedInOrder()
	{
		var word = new FullWord
		{
			[MixInstruction.OpcodeByte] = 8,
			[MixInstruction.IndexByte] = 7,
			[MixInstruction.FieldSpecByte] = 63
		};
		var errors = InstructionSet.Instance["LDA"].CreateInstance(word).Validate();
		errors.Select(error => error.Source).Should().Equal(
			InstanceValidationError.Sources.Index, InstanceValidationError.Sources.FieldSpec);
	}

	[Fact]
	public void EveryTemplateHasUnambiguousFieldMetadata()
	{
		var set = InstructionSet.Instance;
		for (byte opcode = 0; opcode <= MixByte.MaxValue; opcode++)
		{
			foreach (var instruction in set[opcode])
			{
				var metadata = instruction.MetaFieldSpec;
				bool fixedField = metadata.Presence == MetaFieldSpec.Presences.Forbidden;
				bool optional = metadata.Presence == MetaFieldSpec.Presences.Optional;
				(instruction.FieldSpec is not null).Should().Be(fixedField);
				(metadata.DefaultFieldSpec is not null).Should().Be(optional);
				var field = instruction.FieldSpec ?? metadata.DefaultFieldSpec;
				set.GetInstruction(opcode, field).Should().BeSameAs(instruction);
				instruction.TickCount.Should().BePositive();
			}
		}
	}
}
