#nullable enable

using MixAssembler.Finding;
using MixAssembler.Instruction;
using MixLib.Instruction;
using MixLib.Type;

namespace MixAssembler;

public sealed record AssemblyResult(
	PreInstruction[] PreInstructions,
	InstructionInstanceBase[]? Instances,
	SymbolCollection? Symbols,
	AssemblyFindingCollection Findings);
