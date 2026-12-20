using System.Collections.Generic;
using System.Linq;
using MixAssembler.Finding;
using MixAssembler.Instruction;
using MixAssembler.Symbol;
using MixLib;
using MixLib.Instruction;
using MixLib.Misc;
using MixLib.Type;

namespace MixAssembler
{
	public static class Assembler
	{
		public static InstructionInstanceBase[] Assemble(string[] sourceLines, out PreInstruction[] preInstructions, out SymbolCollection symbols, out AssemblyFindingCollection findings)
		{
			var result = Assemble(sourceLines);
			preInstructions = result.PreInstructions;
			symbols = result.Symbols;
			findings = result.Findings;
			return result.Instances;
		}

		public static AssemblyResult Assemble(string[] sourceLines)
			=> Assemble(sourceLines, InstructionSet.Instance);

		public static AssemblyResult Assemble(string[] sourceLines, InstructionSet instructions)
		{
			System.ArgumentNullException.ThrowIfNull(instructions);
			var list = new List<InstructionInstanceBase>();
			var status = new ParsingStatus { Instructions = instructions };

			var preInstructions = Parser.ParseSource(sourceLines, status);

			// if errors were found during parsing, abort assembly
			if (status.Findings.ContainsErrors)
				return new AssemblyResult(preInstructions, null, null, status.Findings);

			// compose the instruction instances based on the preinstructions returned by the parser
			foreach (PreInstruction instruction in preInstructions)
			{
				if (!instruction.IsDefined)
					continue;

				var parsedSourceLine = instruction as ParsedSourceLine;

				status.LineNumber = parsedSourceLine != null ? parsedSourceLine.LineNumber : sourceLines.Length;
				status.LocationCounter = instruction.LocationCounter;
				var instructionInstance = instruction.CreateInstance(status);

				if (parsedSourceLine != null && instructionInstance != null)
					instructionInstance.SourceLine = parsedSourceLine.Format();

				if (instructionInstance != null)
					list.Add(instructionInstance);
			}

			// if errors were found during assembly, don't return the instruction instances: they would be useless anyway
			if (status.Findings.ContainsErrors)
				return new AssemblyResult(preInstructions, null, null, status.Findings);

			SymbolCollection symbols = [.. status.Symbols.Where(symbol => symbol is ValueSymbol)];

			status.Findings.Add(new AssemblyInfo("assembly completed successfully", int.MinValue, LineSection.EntireLine, 0, 0));
			return new AssemblyResult(preInstructions, [.. list], symbols, status.Findings);
		}

		public static InstructionInstanceBase Assemble(string instructionLine, int locationCounter, out ParsedSourceLine parsedLine, SymbolCollection symbols, out AssemblyFindingCollection findings)
		{
			var result = AssembleInstruction(instructionLine, locationCounter, symbols);
			parsedLine = result.ParsedLine;
			findings = result.Findings;
			return result.Instance;
		}

		public static InstructionAssemblyResult AssembleInstruction(string instructionLine, int locationCounter, SymbolCollection symbols = null)
			=> AssembleInstruction(instructionLine, locationCounter, symbols, InstructionSet.Instance);

		public static InstructionAssemblyResult AssembleInstruction(string instructionLine, int locationCounter, SymbolCollection symbols, InstructionSet instructions)
		{
			System.ArgumentNullException.ThrowIfNull(instructions);
			var status = new ParsingStatus { Instructions = instructions, LocationCounter = locationCounter, ProgramSymbols = symbols };
			var line = Parser.ParseInstructionLine(instructionLine, status);
			var findings = status.Findings;
			if (findings.ContainsErrors)
				return new(null, line, findings);

			if (!line.IsDefined)
			{
				findings.Add(new AssemblyError(0, LineSection.EntireLine, 0, 0, new ValidationError("line is not an instruction")));
				return new(null, line, findings);
			}

			status.LocationCounter = line.LocationCounter;
			var instance = line.CreateInstance(status);
			return new(findings.ContainsErrors ? null : instance, line, findings);
		}
	}
}
