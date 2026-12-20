# From MIXAL source to a memory image

[Architecture](Architecture.md) · [Instruction execution](InstructionExecution.md)

Consider two questions about `LDA =*=`. Where does the assembler put the constant, and which address does the constant contain? The two answers depend on different moments in assembly.

```text
        ORIG    10
        LDA     =*=
        LDX     TEMP
        JMP     TARGET
        ORIG    80
TARGET  HLT
        END     10
```

Load this program, examine words 10 through 12 and 80 through 82, then step once. **rA becomes 10.** The literal lives after the halt, yet its value comes from the location of the load. This is a useful way to explore the location counter and literal constants in TAOCP, volume 1, §1.3.2.

## Two passes with an allocation step between them

```mermaid
flowchart TD
    source["MIXAL lines"] --> parse["Parse fields and track locations"]
    parse --> symbols["Record definitions and references"]
    symbols --> allocate["Allocate generated words before END"]
    allocate --> resolve["Create instances at recorded locations"]
    resolve --> result["Instructions, directives and symbols"]
    result --> load["Validate layout and apply writes"]
    parse -.-> findings["Source listing and findings"]
    resolve -.-> findings
```

1. [Parser.ParseSource](../src/MixAssembler/Parser.cs) walks the source in order. A [preinstruction](../src/MixAssembler/Instruction/PreInstruction.cs) carries its location into the second pass. A parsed source line also retains the spelling needed for the listing. An `ORIG` changes where subsequent words go. An `EQU` gives a symbol a value without emitting a data word.
2. `AppendGeneratedWords` walks the symbol table at the final origin. The reference to `TARGET` now has a definition. The literal needs storage, and the still undefined address symbol `TEMP` needs a zero word. The generated definitions precede `END` in the instruction stream. They do not occupy the gap from 13 to 79.
3. [Assembler.Assemble](../src/MixAssembler/Assembler.cs) restores the recorded location for each defined preinstruction and calls `CreateInstance`. This is where a forward address can be filled in. The assembler attaches formatted source to the instances that came from source lines.
4. [ModuleBase.LoadInstructionInstances](../src/MixLib/Modules/ModuleBase.cs) interprets the loader directives, collects the writes and checks the whole layout before applying them. `END 10` supplies the entry point. The loader does not have to parse MIXAL again.

| Address | What to inspect | How to check it |
|---:|---|---|
| 10 | `LDA` addresses the generated literal | Follow its address bytes to a word containing 10 |
| 11 | `LDX` addresses `TEMP` | Follow the symbol to a zero word |
| 12 | `JMP` has target 80 | Step the jump and watch the PC |
| 80 | `TARGET` names the halt | Check the symbol table |
| 81 and 82 | Two generated data words | Match each to its reference using the address bytes |

## Three kinds of names

An ordinary name such as `TARGET` identifies one definition. The distinction between an unresolved reference and an implicit variable becomes clear only after scanning for later definitions. A misspelling in an address can therefore assemble successfully. When a load unexpectedly yields zero, check for a generated word before investigating the CPU.

[LocalSymbol](../src/MixAssembler/Symbol/LocalSymbol.cs) supports repeated definitions. `1B` refers to the previous `1H` in source order and `1F` to the next one. Moving the location counter backwards does not reverse those directions. A missing directional definition is an error.

[LiteralConstantSymbol](../src/MixAssembler/Symbol/LiteralConstantSymbol.cs) represents one occurrence. Two identical literals can occupy distinct addresses. Separate sign and magnitude matter for `=-0=`. The public symbol table in this example contains `TARGET` and `TEMP`. To find the literal, inspect the encoded address.

## How operands become bytes

Read `LDA =123=,2(1:3)` from the outside in. The assembler recognizes the entire literal before consuming the index and field suffix. The address bytes select its storage, the index byte is 2, the field byte is 8 × 1 + 3 = 11 and the opcode is 8. At execution time rI2 contributes to the address. It can take the load away from the literal word.

[ExpressionValue](../src/MixAssembler/Value/ExpressionValue.cs) evaluates binary operators left to right. Thus `2+3*4` gives 20. The asterisk between terms denotes multiplication, while an asterisk in term position denotes the location counter. A [W-value](../src/MixAssembler/Value/WValue.cs) builds a word by applying successive values to fields. Field selection inside a literal determines the stored word. A field after its closing equals sign belongs to the instruction.

## Diagnosing a failed build

Inspect `Findings` and `PreInstructions` first. Errors in either pass leave `Instances` and `Symbols` null. A listing is still useful for locating the offending operand. For a one-line edit, start at `AssembleInstruction` and check the supplied location and symbols. A single edited instruction lacks the full program's allocation pass.

[LiteralOperandTests](../tests/MixAssembler.Tests/LiteralOperandTests.cs) contains the example above. Compare [LocalSymbolTests](../tests/MixAssembler.Tests/LocalSymbolTests.cs) and [ExpressionValueTests](../tests/MixAssembler.Tests/Value/ExpressionValueTests.cs) when investigating a value that depends on where it was written.
