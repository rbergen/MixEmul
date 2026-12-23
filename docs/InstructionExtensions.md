# Instruction extensions for MixEmul

**Configuration and lifecycle · MixEmul 0.7.0.0**

[Current architecture](Architecture.md) · [Encoding map](InstructionEncoding.md) · [Calling convention](ExtensionContract.md)

How would a MIXAL programmer add an instruction without building MixEmul? For a predefined operation such as `XOR`, select its name and supply the MIXAL routine. For a custom operation such as `FSQRT`, also choose an available encoding and declare the inputs, outputs and cost. The assembler, debugger and executor then agree on what that word means.

The extension module runs [floating-point arithmetic](FloatingPoint.md), bitwise operations and custom instructions through one calling convention. The new syntax and configuration controls described here were introduced after 0.6.0.0.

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

All ten predefined operations follow the same selection rules. The [supplied module](../src/MixEmul/extensions.mixal) contains all ten entry points. The default machine activates only the seven floating-point operations. The three bitwise operations are opt-in, independently of one another.

If you customized the old `floatingpoint.mixal`, port your routines into `extensions.mixal` using the [current calling convention](ExtensionContract.md). The loader does not merge the two files.

## Configuring instructions with JSON

[The shipped instructions.json](../src/MixLib/instructions.json) selects exactly these operations.

~~~json
{
  "instructions": ["FADD", "FSUB", "FMUL", "FDIV", "FLOT", "FIX", "FCMP"]
}
~~~

Select the Instruction extensions option in the Tools menu to edit the file. MixEmul looks for `instructions.json` beside `config.json` first. If there is no local copy, it reads `instructions.json` beside the executable. The ‘Source’ field shows the file being viewed. The ‘Save to’ field below the editor shows the configuration destination. You can select and copy either path.

Choose Open to inspect or import another file. MixEmul parses and validates it immediately. Select an error in the list to locate it in the numbered preview. Choose Edit or type directly in the preview. The editor keeps the scroll position and applies the first change at the caret or to the selected text. Property names, strings and numbers are colored as you type, even in an incomplete document. After half a second without typing, MixEmul checks the draft and refreshes the error list and inline marks. Select an error to locate it in the draft. Choose Confirm to return to the preview and enable saving if the draft is valid. The Save button stays disabled while editing, while errors remain or when the text matches the configuration on disk. If you open a different valid configuration, you can save it directly. Saving validates the complete instruction set again and replaces the destination file as a unit. The dialog stays open with the saved file as its source. Restart MixEmul to apply it. Reset retains the startup selection.

To try XOR, append `"XOR"` to the array after `"FCMP"`, separated by a comma. Save and restart. The supplied module already contains the routine. Try this program and inspect rA after the second instruction. Its value should be −6.

~~~text
        ENNA    10
        XOR     =12=
        HLT
        END     0
~~~

Removing the name and restarting disables XOR again. Keep the existing names you want when importing a file. The editor saves the full document. An empty array selects standard MIX alone when comment processing is off.

For a custom operation, supply all six properties shown below. Use uppercase resource names and empty arrays for unused inputs or outputs. Only the listed properties are accepted. Duplicate names, encodings, properties and resources are errors. Opcode and field are integers from 0 to 63 and ticks must be positive. See the [encoding rules](InstructionEncoding.md) and [input and output contract](ExtensionContract.md). The editor validates definitions independently of the module source. At startup every selected name must have a matching entry in the assembled image, distinct from `EXIT`. A configuration or module failure leaves standard MIX available. Check the log, correct the files and restart.

For entry diagnostics, `InstructionConfiguration.Validate` reports the array index and an [extension finding](../src/MixLib/ExtensionFinding.cs) for each rejected entry. It returns an instruction set only when every entry passes. The editor uses the index to highlight the entry, and the startup log numbers entries from one. A malformed document still raises a JSON exception.

Library callers can pass the result of `InstructionConfiguration.Parse(json)` to `Mix` and the assembler. The library default uses an embedded copy of the same shipped file, independent of the GUI's working directory.

Selecting only `FLOT` and `FIX` is legitimate. The image may still contain `FADD` as a label or use its code as a local subroutine. Neither makes `FADD` available to a caller.

## Developing and persisting an instruction

The following JSON and module comments describe equivalent selections. The [FSQRT routine](ExtensionContract.md#fsqrt-in-mixal) and its declaration already ship in `extensions.mixal`. The default JSON leaves it inactive.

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

Start the line with `*` in column one and use the uppercase marker `@INSTRUCTION`. A predefined instruction needs only its name. For a custom instruction supply six fields separated by spaces or tabs in this order.

~~~text
* @INSTRUCTION mnemonic opcode field ticks inputs outputs
~~~

Separate resources with commas without spaces. A dash means no resources in that direction. Use decimal integers for opcode, field and tick count. The mnemonic must also be a global label in the module. Discovery reads full comment lines only, including comments after `END`. A declaration has no effect in a main program, control program or instruction editor.

### Try the comment workflow

1. Use the supplied `extensions.mixal` unchanged to try `FSQRT`. To try `XOR` as well, add `* @INSTRUCTION XOR` on its own line.
2. Select the Instruction extensions option in the Tools menu and check ‘Process instruction comments’. Click the ‘instruction comments’ link to view the format and copy examples without changing the setting. This option starts off and is saved with the GUI preferences on exit, independently of the JSON file. The list appears immediately and shows instructions identified on the last successful module load. Edit the MIXAL file shown next to Reload, then click Reload while idle to process its comments. Open applies only to the JSON section. Reload preserves unsaved JSON edits.
3. Assemble and run the [square-root example](ExtensionContract.md#fsqrt-in-mixal) or the [XOR example](#configuring-instructions-with-json). To try another custom operation, add the `MAX` comment and routine from the [worked example](ExtensionContract.md) before the module’s final `END`. Reuse its existing `EXIT` label.
4. Select the Instruction extensions option in the Tools menu. Check the declarations you want to keep and choose ‘Add to JSON’. Review the updated preview. This step validates the complete candidate and leaves the file untouched. The list compares module comments with the current JSON draft, including unsaved edits. ‘Already in JSON’ marks an identical definition. A conflict identifies the differing characteristics or the instruction using the same opcode and field. Neither kind of entry can be checked. Editing the JSON updates the comparison automatically. Choose Confirm with a valid draft to enable selection again.
5. Choose Save. Before restarting MixEmul, remove the persisted comments or uncheck ‘Process instruction comments’ if you no longer need it. If discovery remains enabled and the comment is still present, the log reports a warning and JSON takes precedence. Leave the routine itself in the MIXAL file.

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

**Comment policy.** Scan only when enabled and only during extension module assembly. Discover declarations before the regular two passes. The [ordinary parser](../src/MixAssembler/Parser.cs) continues to see comments. Process in source order. The first accepted claim wins. A later selection or declaration colliding by name or encoding with an existing instruction is ignored with a warning identifying the winner. Ignore the declaration alone, never the associated source lines. Duplicate MIXAL labels remain assembly errors.

### Load and reload behavior

| Case | Result |
|---|---|
| No local instructions.json | Read the file beside MixEmul.exe. If neither file is available, startup disables the module. To select no extensions, supply an empty instructions array and turn off comment processing |
| Unknown bare name, malformed definition or invalid resource | Report an error. For JSON reject the complete candidate. For module source reject the attempted load |
| Missing or out-of-range entry for a selected instruction | Reject the candidate image. Require a valid shared `EXIT`. Do not require unselected entry points |
| Failed module reload | Retain the previous image, active definitions and loaded program together |
| Reload while running or paused inside a call | Require completion or explicit abandonment first |
| Successful reload with changed definitions | Warn before applying the new mapping. Keep main and control memory intact and use the new definitions for execution, display, search and assembly. |
| Implementation-only reload | Retain the main program if the active definition set is identical. Rebind module symbols and review address-based breakpoints |

A reload starts from the **startup JSON snapshot**, then adds comments from the current module source. Never merge into the previous comment set. Removing a development comment must remove its claim on the next successful reload. Saving a newer JSON file during that session must not change this rule.

**Reload versus Reset.** Reload preserves the main program, registers, timing and main breakpoints. A word may now denote a different instruction or become invalid. Check the disassembly before resuming. It clears the module’s address breakpoints and history. Declining a change or failing to load the module leaves the working machine unchanged. An explicit GUI Reset clears the main program and attempts to reload the module. If assembly or loading fails during Reset, only standard instructions remain available. The module tab remains available for recovery, but its memory, symbols, source path and comment list are cleared. Correct the MIXAL file and choose Reload to restore the extensions. Neither command reads pending JSON changes.

## Implementation guide

| Component | Responsibility |
|---|---|
| [InstructionSet](../src/MixLib/InstructionSet.cs) | Keep a hardcoded base plus reserved identities. Build coherent main and module lookups from the common base. Only the module lookup includes `[NAND]` |
| [Assembler](../src/MixAssembler/Assembler.cs) and [operand encoding](../src/MixAssembler/Instruction/MixInstructionParameters.cs) | Use the lookup for the target memory throughout parsing and decoding. Limit bracket syntax to extension assembly |
| [ProgramLoader](../src/MixEmul/ProgramLoader.cs) | Coordinate definition discovery, assembly, entry checks and activation. Avoid publishing half of a candidate |
| [Instruction editor](../src/MixEmul/Components/InstructionInstanceTextBox.cs) and [memory words](../src/MixLib/Type/MemoryFullWord.cs) | Decode according to the memory being edited, including after reload and while another memory is executing |
| [ModuleBase](../src/MixLib/Modules/ModuleBase.cs) and [Mix](../src/MixLib/Mix.cs) | Retain the execution, time, breakpoint and restoration boundaries. Dispatch all selected extensions through the same call mechanism |
| [General extension call](../src/MixLib/Instruction/ExtensionCall.cs) | Transfer declared inputs and outputs. The supplied MIXAL handles arithmetic and local subroutines |
| [Module declarations](../src/MixLib/ModuleDeclarations.cs) | Parse declarations, track source lines and resolve claims against the startup instruction set |
| [Instruction settings](../src/MixEmul/Settings/InstructionSettings.cs) | Keep the startup snapshot separate from the editor, and publish declarations only after a successful load |

## Supplied routines

1. The seven floating-point operations use the [general calling convention](FloatingPoint.md).
2. The supplied module includes the NAND implementations of AND, OR and XOR. The [arithmetic alternative](../src/MixEmul/bitwise-arithmetic.mixal) replaces the bitwise section as a group. Both use the same calling convention.
3. The module declares `FSQRT` as a custom instruction. Its MIXAL routine uses integer division and the shared overflow return path.

The default allocation is 320 words, enough for either combined listing, including its literals and scratch words. Explicitly configured limits still apply. If you reuse a 0.6.0.0 `config.json`, MixEmul reads `FloatingPointMemoryWordCount` when `ExtensionMemoryWordCount` is absent. An explicit `null` for the new setting selects the default. With a saved limit of 200 or 256 words, the supplied module fails to load. Restore the default in Preferences and restart MixEmul.

## Migration and review

The supplied JSON selects only the seven floating-point operations. Module files from 0.6.0.0 may rely on host-side preparation or special labels. Keep a backup and follow the [floating-point walkthrough](FloatingPoint.md) before adapting an older module.

The [declaration tests](../tests/MixLib.Tests/ModuleDeclarationTests.cs) cover precedence, validation and serialization. The [settings tests](../tests/MixEmul.Tests/InstructionSettingsTests.cs) start with an empty selection, reload a custom `MAX` through the dialog, stop at its entry breakpoint and verify separate caller and module profiling counts. They persist the selection, restart with a conflicting comment, and verify recovery after an invalid startup configuration.
