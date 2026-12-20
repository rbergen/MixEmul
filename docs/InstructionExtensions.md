# Instruction extensions for MixEmul

**Design proposal · Baseline MixEmul 0.6.0.0 at f4f21d0**

[Current architecture](Architecture.md) · [Encoding map](InstructionEncoding.md) · [Calling convention](ExtensionContract.md)

How would a MIXAL programmer add an instruction without building MixEmul? For a predefined operation such as `XOR`, select its name and supply the MIXAL routine. For a custom operation such as `FSQRT`, also choose an available encoding and declare the inputs, outputs and cost. The assembler, debugger and executor then agree on what that word means.

This document describes a possible successor to the [existing floating-point module](FloatingPoint.md). None of the new syntax or configuration controls described here is implemented in 0.6.0.0. The policies below record design decisions. Examples of syntax and recommendations for unresolved details are identified separately.

## One expansion rack

The main machine has one optional instruction extension module. The module has its own PC and configurable memory. It borrows the register bank for one call at a time. All implementations share a single MIXAL program, address space and symbol table. The author assigns storage, resolves label conflicts and arranges subroutine linkage. Code can share a normalization routine just as two ordinary MIXAL routines can share a conversion routine.

There is no linker, per-family private memory, concurrent extension processor or nested extension dispatch. A square-root routine may jump to a local division routine. It cannot issue an extended `FDIV` to start another module call. Neither a custom jump into main memory nor a direct write to a main-memory word is part of the [contract](ExtensionContract.md).

## One logical primitive inside the rack

Imagine a board with 30 two-input NAND gates wired in parallel, one for each magnitude bit of a MIX word. The extension programmer sees a single operation, `[NAND]`. It combines rA with a word in module memory. The accumulator sign bypasses the gates. The implementation can use the board or leave it idle.

`[NAND]` is the sole additional computational primitive inside the module. It needs no declaration, selection or MIXAL entry point. It cannot be installed on the main machine through a comment or JSON. The brackets mark an extension-only facility. Unlike `[I]` and `[V]`, which denote operands, `[NAND]` occupies the operation field and needs a [real machine encoding](InstructionEncoding.md#decoding-inside-the-extension-module).

| Where the word executes | Available operations |
|---|---|
| Main computer, Normal or Control | Native instructions and selected instruction extensions. No access to the NAND board |
| Extension module | Ordinary MIX computation and local control flow, plus `[NAND]`. No device operations, interrupt instructions or nested extension calls |

This gives a student two ways to build the **same three instructions**. In the [arithmetic listing](ExtensionContract.md#bitwise-operations-in-plain-mixal), doubling and overflow expose individual bits. In the [NAND listing](ExtensionContract.md#bitwise-operations-with-nand), the program combines Boolean functions on whole words. Use either listing in the shared image, keeping the same entry labels. No configuration switch or change to the caller is needed to choose the algorithm.

## Defining a machine

Keep two questions separate. **Who defines the instruction?** determines its identity. **Has the user selected it?** determines whether the machine can execute it.

| Category | Definition owner | Activation |
|---|---|---|
| Standard MIX and existing native operations, including `INT` | Hardcoded in MixEmul | Always available |
| `FADD`, `FSUB`, `FMUL`, `FDIV`, `FLOT`, `FIX`, `FCMP`, `AND`, `OR`, `XOR` | Hardcoded mnemonic, opcode, field, ticks, inputs and outputs | Select each by name from JSON or an enabled definition comment |
| User-defined computations | Full record in JSON or an enabled comment | Active after validation and successful module load |

A bare `FADD` in a definition source is a selection, never a request to register an unknown operation. Supplying a full definition for `FADD` is a redefinition even if every property happens to match. An omitted mnemonic is absent from the active instruction set, exactly as if it had never been defined. Its catalogue entry supplies metadata only when selected. For instance, without `FADD`, `ADD 100(6)` remains an integer operation. The [encoding map](InstructionEncoding.md) explains why this matters for `ADD` with field 6.

All ten predefined operations follow the same selection rules. The [supplied module](../src/MixEmul/floatingpoint.mixal) contains all ten entry points. The default machine activates only the seven floating-point operations. The three bitwise operations are opt-in, independently of one another.

## Configuring instructions with JSON

[The shipped instructions.json](../src/MixLib/instructions.json) selects exactly these operations.

~~~json
{
  "instructions": ["FADD", "FSUB", "FMUL", "FDIV", "FLOT", "FIX", "FCMP"]
}
~~~

Open **Tools → Instruction extensions** to edit the file. MixEmul looks beside `config.json` first. If that file is absent, it reads `instructions.json` beside the executable. The dialog shows where **Save** will write the file. **Open JSON** replaces the editor contents with another file for inspection or import. **Validate** checks the complete instruction set without writing it. **Save** validates again and replaces the file as a unit. Restart MixEmul to apply it. Reset retains the startup selection.

To try XOR, append `"XOR"` to the array after `"FCMP"`, separated by a comma. Save and restart. The supplied module already contains the routine. Try this program and inspect rA after the second instruction. Its value should be −6.

~~~text
        ENNA    10
        XOR     =12=
        HLT
        END     0
~~~

Removing the name and restarting disables XOR again. Keep the existing names you want when importing a file. The editor saves the full document. An empty array selects standard MIX alone.

For a custom operation, supply all six properties shown below. Use uppercase resource names and empty arrays for unused inputs or outputs. Only the listed properties are accepted. Duplicate names, encodings, properties and resources are errors. Opcode and field are integers from 0 to 63 and ticks must be positive. See the [encoding rules](InstructionEncoding.md) and [input and output contract](ExtensionContract.md). The editor validates definitions independently of the module source. At startup every selected name must have a matching entry in the assembled image, distinct from `EXIT`. A configuration or module failure leaves standard MIX available. Check the log, correct the files and restart.

Library callers can pass the result of `InstructionConfiguration.Parse(json)` to `Mix` and the assembler. The library default uses an embedded copy of the same shipped file, independent of the GUI's working directory.

Selecting only `FLOT` and `FIX` is legitimate. The image may still contain `FADD` as a label or use its code as a local subroutine. Neither makes `FADD` available to a caller.

## Developing and persisting an instruction

The following JSON selects two predefined conversions, one bitwise operation and a custom instruction. It requires an `FSQRT` implementation in the module before startup. The following comment syntax and workflow are proposals. Comment discovery is not implemented yet.

```json
{
  "instructions": [
    "FLOT",
    "FIX",
    "XOR",
    {
      "mnemonic": "FSQRT",
      "opcode": 5,
      "field": 8,
      "ticks": 20,
      "inputs": ["A"],
      "outputs": ["A", "OV"]
    }
  ]
}
```

```text
* @INSTRUCTION FLOT
* @INSTRUCTION FIX
* @INSTRUCTION XOR
* @INSTRUCTION FSQRT 5 8 20 A A,OV
```

Both sources would produce either a built-in selection or a complete custom definition. The proposed full comment order is mnemonic, opcode, field, ticks, inputs, outputs. Use comma-separated resource names and a dash for an empty list. Require a global label usable as an entry point. Validate the range of both bytes, positive tick count, known resources and permitted directions. Keep source location and provenance for diagnostics. A JSON path or MIXAL line number should lead back to the conflicting record.

1. Enable comment discovery for the extension module. Add the comment and the routine to its MIXAL source. Reload the module while idle.
2. Assemble a separate test program using `FLOT`, `FSQRT` and `FIX`. Test `XOR` separately with a known mask. Check the result, timing and preserved registers. An ordinary source file cannot install an instruction.
3. Select definitions to persist. Store built-ins as names and custom instructions as full records. Preserve unrelated JSON entries. Validate the complete candidate before saving it. The MIXAL implementation stays in the source file.
4. Display **Restart required** after a configuration change. The current session continues using its active definitions. After restart the JSON wins. If the matching comment remains, warn and ignore it. The user may remove it or turn off comment discovery.

Persisting a built-in must never expand it to a writable copy of its characteristics. Persisting a declaration does not copy the implementation or allocate a new encoding.

## Startup and reload

```mermaid
flowchart TD
    base["Hardcoded base"] --> json{"Enabled and valid JSON?"}
    json -->|Disabled| standard["Base machine only"]
    json -->|Invalid| fail["Report errors"]
    fail --> standard
    json -->|Yes| snapshot["Keep startup selections"]
    snapshot --> image["Merge comments if enabled"]
    image --> ok{"Module image valid?"}
    ok -->|Yes| publish["Activate set and image together"]
    ok -->|No| fail
```

**Startup policy.** Start with the hardcoded machine. Validate JSON as a unit against that base, the reserved catalogue and other records. A hard error discards the entire JSON set and leaves the module disabled. Do not continue with comments as a recovery path. In particular, a valid `FLOT` alongside a redefinition of `HLT` activates neither the module nor `FLOT`. Ordinary MIX remains usable.

**Runtime JSON policy.** Loading, parsing, validating and saving a file at runtime changes the proposed next configuration only. A failed runtime validation reports findings and leaves the active machine intact. Re-reading a file from disk during module reload, GUI Reset or opening a program would defeat the restart boundary. Retain the successful startup definitions separately from pending settings.

**Proposed comment policy.** Scan only when enabled and only during extension module assembly. Discover declarations before the regular two passes. The [ordinary parser](../src/MixAssembler/Parser.cs) continues to see comments. Process in source order. The first accepted claim wins. A later selection or declaration colliding by name or encoding with an existing instruction is ignored with a warning identifying the winner. Ignore the declaration alone, never the associated source lines. Duplicate MIXAL labels remain assembly errors.

### Recommended handling of remaining cases

| Case | Proposed behaviour |
|---|---|
| No JSON configured | Treat as an empty list so embedded development is possible. Distinguish an explicitly configured unreadable file, which is an error |
| Unknown bare name, malformed definition or invalid resource | Report an error. For JSON reject the complete candidate. For module source reject the attempted load |
| Missing or out-of-range entry for a selected instruction | Reject the candidate image. Require a valid shared `EXIT`. Do not require unselected entry points |
| Failed module reload | Retain the previous image, active definitions and loaded program together |
| Reload while running or paused inside a call | Require completion or explicit abandonment first |
| Successful reload with changed definitions | Invalidate programs assembled for the old mapping and require reassembly. Account for control code, edited words, listings and disassembly caches too |
| Implementation-only reload | Retain the main program if the active definition set is identical. Rebind module symbols and review address-based breakpoints |

A reload starts from the **startup JSON snapshot**, then adds comments from the current module source. Never merge into the previous comment set. Removing a development comment must remove its claim on the next successful reload. Saving a newer JSON file during that session must not change this rule.

## Where the design touches the code

| Existing responsibility | Proposed change |
|---|---|
| [InstructionSet](../src/MixLib/InstructionSet.cs) | Keep a hardcoded base plus reserved identities. Build coherent main and module lookups from the common base. Only the module lookup includes `[NAND]` |
| [Assembler](../src/MixAssembler/Assembler.cs) and [operand encoding](../src/MixAssembler/Instruction/MixInstructionParameters.cs) | Use the lookup for the target memory throughout parsing and decoding. Limit bracket syntax to extension assembly |
| [ProgramLoader](../src/MixEmul/ProgramLoader.cs) | Coordinate definition discovery, assembly, entry checks and activation. Avoid publishing half of a candidate |
| [Instruction editor](../src/MixEmul/Components/InstructionInstanceTextBox.cs) and [memory words](../src/MixLib/Type/MemoryFullWord.cs) | Decode according to the memory being edited, including after reload and while another memory is executing |
| [ModuleBase](../src/MixLib/Modules/ModuleBase.cs) and [Mix](../src/MixLib/Mix.cs) | Retain the execution, time, breakpoint and restoration boundaries. Dispatch all selected extensions through the same call mechanism |
| [General extension call](../src/MixLib/Instruction/ExtensionCall.cs) | Transfer declared inputs and outputs. The supplied MIXAL handles arithmetic and local subroutines |
| [Runtime settings](../src/MixEmul/Settings/RuntimeSettings.cs) | Distinguish active settings, next-start settings and the comment discovery switch |

## Implementation order

1. **Completed.** The seven floating-point operations use the [general calling convention](FloatingPoint.md).
2. **Completed.** The supplied module includes the NAND implementations of AND, OR and XOR. The [arithmetic alternative](../src/MixEmul/bitwise-arithmetic.mixal) replaces the bitwise section as a group. Both use the same calling convention.
3. Develop `FSQRT` as a custom instruction. This tests the complete comment-to-JSON workflow and local reuse of arithmetic subroutines, without adding a predefined entry.

The default allocation is 256 words, enough for either combined listing, including its literals and scratch words. Explicitly configured limits still apply. If an older configuration specifies 200 words, restore the default or increase the limit before loading the combined module.

## Migration and review

Proposed distribution defaults would explicitly select all seven shipped operations and supply a migrated MIXAL image. That preserves the familiar initial machine without treating omission as consent. Keep a user's explicit empty selection empty. Existing custom files can depend on multiple host entries and special labels. Detect or document incompatible files and preserve originals. Do not silently run an old listing under new operand semantics.

Before implementation, settle the syntax, reserved input storage, diagnostic convention, reload invalidation and migration of existing preferences. Test one custom operation alongside a subset of the ten predefined operations, with comments both enabled and disabled. A useful end-to-end test is to develop `MAX` from the [worked example](ExtensionContract.md), persist it, restart, observe the duplicate warning, remove the comment and reproduce the same word and result. A second test should break the JSON with a standard redefinition and verify that no extension survives startup.
