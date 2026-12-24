# Inside a floating-point instruction

[MixEmul architecture](Architecture.md) · [The MIXAL program](../src/MixEmul/extensions.mixal) · [C# dispatch](../src/MixLib/Instruction/ExtensionCall.cs) · [Module execution](../src/MixLib/Modules/ExtensionModule.cs)

The seven floating-point operations use the general instruction extension calling convention. When upgrading from 0.6.0.0, use the matching MIXAL file. Earlier routines expect the host to prepare operands and recognize special labels. A file in the working directory takes precedence over the application copy.

The shortest way to understand the boundary is to watch `FADD TWO`. The main PC stays on `FADD`. The module PC enters at `FADD`, visits a normalization routine twice and then reaches the addition body. The registers you see during those visits belong to the same physical register bank throughout. A saved copy lets the emulator give the caller back everything except the specified results.

## Try it in MIXAL

Save the following as a separate MIXAL program. Leave the leading whitespace on lines without a label. Choose Open from the File menu to read the file and Load to put it in MIX memory. Use the supplied `extensions.mixal` and the default selection in `instructions.json`.

~~~text
        ORIG    100
START   ENTA    2
        FLOT
        STA     TWO
        ENTA    3
        FLOT
        FADD    TWO
        FIX
        HLT
TWO     CON     0
        END     START
~~~

1. Begin with the tick counter at zero. Use Step five times. The main PC is now 105, the counter is 10, `rA` holds floating-point 3 and address 108 (`TWO`) holds floating-point 2. The decimal word values are 554434560 and 554172416 respectively.
2. Open Extensions and set a breakpoint at `PRENORM`. Use Run. The editor attaches the module breakpoint manager when you first select that tab. At the first entry the main PC is still 105, the counter is 14 and `rA` contains the first operand. Run again to see the second operand at the same entry point.
3. Set a breakpoint at `FPLUS` in module memory. Continue. Before the addition body runs, inspect **module word `ACC`** and **register `rA`**. The first holds 3 and the second holds 2, both in floating-point representation. The operand order matters for subtraction and division.
4. Clear the module breakpoints. Use Tick to follow the implementation, or Step to finish the pending main instruction. When the main PC reaches 106, `rA` holds floating-point 5 (554958848). The tick counter is still 14.
5. Step through `FIX`. At address 107, before `HLT`, `rA` holds integer 5 and the counter reads 17. Stop here when comparing timings, since halting can also advance time.

To read these words, split the five bytes into one exponent byte and four fraction bytes. For the normalized positive values here the exponent byte is 33, the bias is 32 and the first fraction byte is 2, 3 or 5. The remaining bytes are zero. Thus `+ 33 03 00 00 00` represents `(3/64) × 64^(33−32) = 3`. These are decimal byte values. The large decimal number in the word editor is the integer interpretation of the same bits.

### What the counters measure

Enable profiling and reset the profiling counts just before `FADD` if you want to isolate its cost. Resetting the elapsed tick display is a separate command. In the example above, a synchronous run of the supplied program produced these readings.

| Observation for the one addition | Value |
|---|---:|
| Main word 105, execution count | 1 |
| Main word 105, tick count | 4 |
| Sum of module execution counts | 81 |
| Sum of module profiling tick counts | 114 |

The four ticks are the machine’s charge for `FADD`. The 81 instructions include both visits to `PRENORM`. The 114 ticks are the sum of the costs of all 81 instructions. They do not advance the main clock. The module totals depend on the operands and the MIXAL implementation.

For a second experiment, replace `FADD TWO` with `FCMP TWO` and stop before `FIX`. The comparator should say Greater, `rA` should still contain floating-point 3, and neither operand will have gone through `PRENORM` during the comparison.

## What crosses the boundary

[ExtensionDefinition](../src/MixLib/ExtensionDefinition.cs) declares each operation. [ExtensionCall](../src/MixLib/Instruction/ExtensionCall.cs) resolves the indexed address in the caller’s memory view and copies the signed operand before changing registers. The module reads that snapshot through `[V]`. Neither conversion fetches a memory operand.

| Instruction | Opcode | Field | Main ticks | Inputs | Outputs |
|---|---:|---:|---:|---|---|
| FADD | 1 | 6 | 4 | A, V, OV | A, OV |
| FSUB | 2 | 6 | 4 | A, V, OV | A, OV |
| FMUL | 3 | 6 | 9 | A, V, OV | A, OV |
| FDIV | 4 | 6 | 11 | A, V, OV | A, OV |
| FLOT | 5 | 6 | 3 | A, OV | A, OV |
| FIX | 5 | 7 | 3 | A | A, OV |
| FCMP | 56 | 6 | 4 | A, V, OV | CI, OV |

A denotes the accumulator, CI the comparison indicator and OV the overflow toggle. Undeclared registers start at positive zero, CI at Equal and OV clear. On return the machine restores the caller and applies only the outputs above. This preserves the accumulator on comparison and the caller’s comparison on the other six paths.

### Two address spaces, one register bank

[ModuleSettings](../src/MixLib/Modules/Settings/ModuleSettings.cs) enables the extension module by default and supplies the filename `extensions.mixal` and a default size of 320 words. The constructor fixes the size for the module’s lifetime. Let N be the configured word count.

| Module addresses | Default | Contents |
|---|---|---|
| 0 through N−1 | 0–319 | MIXAL instructions, constants, generated words and working storage |
| N | 320 | Caller’s `rA` |
| N+1 through N+6 | 321–326 | Caller’s index registers in order |
| N+7 | 327 | Caller’s `rX` |
| N+8 | 328 | Packed address, indicators and `rJ` |

The module’s `Memory` view excludes the nine save words. `FullMemory` includes them and backs the Extensions memory editor. Treat the last nine words as reserved even if the editor displays them. Altering the saved copy while stopped can change what the caller gets back.

[Registers.SaveToMemory](../src/MixLib/Registers.cs) uses the same layout as interrupt handling. For a module call the sign and bytes 1–2 hold **+0**, byte 3 encodes Less = 1, Greater = 2 and overflow = 4 (Equal contributes zero), and bytes 4–5 hold `rJ`. The main PC stays at the call site. There is no return address to retrieve from the packed word.

`Mix.Mode` becomes `Module`, while `ExtensionModule.Mode` itself always reports `Normal`. The first describes who is executing. The second describes the environment in which module instructions run. The module has its own PC, symbols, memory, status and breakpoints. It has no device bank and no independent execution thread. The module vocabulary excludes extension calls, device instructions and `INT`. There is one pending call per machine and no nested call stack.

## The call, phase by phase

```mermaid
sequenceDiagram
    participant Main as Main machine
    participant Ext as ExtensionModule
    Main->>Ext: FADD with A and snapshot of TWO
    Ext->>Ext: PREP calls PRENORM on A and saves FIRST
    Ext->>Ext: PREP calls PRENORM on V
    Ext->>Ext: Restore FIRST to ACC and enter FPLUS
    Ext->>Ext: Align, add and normalize
    Ext-->>Main: EXIT with result and overflow
    Note over Main: Restore caller, apply outputs and advance to PC 106
```

1. **Enter.** The host saves the caller, initializes the declared inputs and selects `FADD`. An entry breakpoint stops before the jump to `PREP`.
2. **Prepare.** `STJ PREPRT` patches the return to the arithmetic body. Each `PRENORM` invocation patches a separate return at `PRET`. The second call therefore leaves the outer link intact.
3. **Combine.** `PREP` moves the first prepared value from `FIRST` to `ACC` through `rX`. The second remains in `rA`. Both calls and the addition run inside one module invocation.
4. **Execute.** The last charged main tick can execute the first module instruction immediately. Subsequent `Mix.Tick` calls revisit the calling word and dispatch to the pending operation without advancing main time. A module tick can execute a word, recognize a boundary or report a fault.
5. **Recognize `EXIT`.** The module checks the PC before decoding. When it equals `EXIT`, the module reports Idle. Merely landing on `EXIT` and recognizing it on the next tick are distinct events.
6. **Return.** C# captures the result before `RestoreCaller` clears the pending call, reloads the register bank and restores the original mode. It then applies the outputs in the table. The main execution path counts the completed instruction and normally advances the main PC once. Both Normal and Control callers are supported by this implementation, including a Control caller at a negative address.

While the call is active the main timer and devices do not advance on module-only ticks. Queued interrupts wait. A return to Control mode still does not make a queued interrupt eligible. [Mix.Tick](../src/MixLib/Mix.cs) and [ModuleBase.ExecuteInstruction](../src/MixLib/Modules/ModuleBase.cs) account for progress separately in the two memories.

## The symbol contract

`ProgramLoader.PrepareModule` assembles with the module vocabulary. Before replacing memory the module binds `EXIT` and every selected mnemonic to in-range addresses. No entry may coincide with `EXIT`. The default machine selects the seven predefined floating-point operations. The [custom square root](ExtensionContract.md#fsqrt-in-mixal) is available through comment processing or JSON. The [bitwise routines](ExtensionContract.md#bitwise-operations-in-plain-mixal) share this image and remain inactive by default. Labels such as `ACC`, `PRENORM` and `OFLO` are private to MIXAL.

The supplied program places `EXIT HLT 0` at address zero. Reaching that address returns before fetch. Executing a halt elsewhere during a call reports a module fault with the halt operand as a diagnostic code.

### Arithmetic exceptions and faults

`EXPOV` sets `rI4` so an exceptional exponent survives subsequent normalization. On the final pass `READY` checks that register. Underflow, division by zero and conversion overflow also lead to `SETOV`. It temporarily saves the result, adds one to the largest positive word, then reloads the result with overflow set. The host copies that toggle on return. It no longer logs a separate message for each arithmetic condition. To distinguish them, set breakpoints on the relevant MIXAL paths. A division by zero completes with overflow set and no useful quotient.

By contrast, `FLOT` starts with `JOV OFLO`. With overflow already set it takes that branch and the next module tick reports a runtime error. The caller’s saved state is restored and the main PC remains at the call. `FIX` has no such opening guard. On an ordinary successful conversion its returned overflow indicator can therefore be clear even when the caller entered with overflow set.

## Reading the supplied MIXAL

Follow these landmarks in [extensions.mixal](../src/MixEmul/extensions.mixal). Use labels to find routines after editing the program.

- **`PRENORM` and `NORM`.** `PRENORM` sets `rI3` to 1, extracts the exponent into `rI2`, clears `rX` and shifts the exponent out of `rA`. `NORM` sets `rI3` to 0. They share the code at `N1`. Follow `N2` and `N3` to see a left shift paired with an exponent decrement. `N5` examines the discarded byte, the extension and the parity of the retained byte when deciding whether to round. `EXPUNP` uses `rI3` to distinguish preparation from an arithmetic result.
- **`FADD` and `FSUB`.** Subtraction negates the incoming right operand and jumps to `FPLUS`. `ORDUV` orders the operands, uses `FU` and `FV` for their fractions and leaves the exponent difference in `rI1`. Watch `SRAX 0,1` align the smaller one. In the 3 + 2 example the difference is zero. Try changing the second `ENTA 3` to `ENTA 128` and compare the shift.
- **`ORDUVRT`.** `STJ ORDUVRT` changes the address field of `JMP *`. This is a MIXAL subroutine return within the module. It has a different purpose from `EXIT`, which hands control to C#. A single saved jump field cannot hold two outstanding return addresses.
- **`FMUL` and `FDIV`.** Follow the exponent arithmetic in `rI2` separately from the fraction in `rA:rX`. `MUL` and `DIV` are ordinary integer operations. Both paths reuse normalization.
- **`FLOT` and `FIX`.** `FLOT` supplies an initial exponent and uses `NORM`. `FIX` shifts the fraction and compares the discarded part in `rX` to one half before returning an integer.
- **`FCMP`.** Follow the subtraction, alignment and comparison against `EPSILON`. The last `CMPA` establishes the comparison indicator. The temporary accumulator used to compute it is discarded on return.

### Which registers can a routine reuse?

Use the save area to understand restoration, not as MIXAL working storage. In particular, the host does not preserve a separate copy of the scratch registers between the two visits to `PRENORM` and the arithmetic entry. The supplied routine uses `rI1` for alignment, `rI2` for exponent work, `rI3` to distinguish normalization paths, `rI4` for exponent overflow and `rX` for extra precision. These are conventions of this listing. Only the declared inputs and outputs above cross the C# boundary. Module words, including modified instructions such as `ORDUVRT`, persist across calls.

## Pausing, abandonment and reset

| Event | Consequence for the caller |
|---|---|
| Entry breakpoint | The new `rA` and PC are already visible. The entry instruction has not run. |
| Breakpoint inside the routine or a stop between ticks | The pending call and its working registers survive. Resume continues the phase. The GUI’s Stop request can only take effect when execution observes it. |
| Rejected load | Module reload is rejected while a call is pending. Main program layout validation precedes clearing the current instruction. The paused call can resume. |
| Changed main PC, explicit departure from Module mode, accepted replacement main program, module reset or disable | Cancel the pending call and restore the caller before applying the new operation. No successful result is committed. A changed module PC instead redirects execution within the module. |
| Different calling word on resume | `Mix.Tick` compares the word’s `LongValue` with the saved instruction value. A mismatch cancels the call before executing the replacement with caller registers. |
| Invalid module instruction or runtime error | Report failure to the main machine, restore the caller and leave the main PC at the failed call. Module memory writes already made are not rolled back. |
| `ExtensionModule.Reset` versus `ClearProgram` | Reset clears execution state but retains the program and symbols. ClearProgram also clears memory, symbols and cached entry addresses. |
| `Mix.Reset` versus the GUI Reset command | The machine abandons execution, resets registers, memory, devices, timer and interrupt state and returns to Normal. The GUI additionally reloads the control program, clears and reloads the extension module and its definitions, and refreshes the editors and their breakpoints. |

### Where to verify the contract

[Caller lifecycle tests](../tests/MixAssembler.Tests/ExtensionExecutionTests.cs) use short substitute MIXAL routines to isolate restoration, mode changes, interleaved machines and interrupted calls. [Module execution tests](../tests/MixLib.Tests/Execution/ModuleExecutionTests.cs) cover signed zero, entry breakpoints, jumps, invalid words and symbol replacement. [Instruction set tests](../tests/MixLib.Tests/InstructionSetTests.cs) cover decoding. [Bundled program tests](../tests/MixAssembler.Tests/BundledProgramTests.cs) exercise the supplied routines, including repeated calls and arithmetic faults.

From the repository root on Windows with the .NET SDK, run the focused suites with PowerShell.

~~~powershell
dotnet test tests/MixAssembler.Tests --filter "FullyQualifiedName~ExtensionExecutionTests|FullyQualifiedName~BundledProgramTests"
dotnet test tests/MixLib.Tests --filter "FullyQualifiedName~ModuleExecutionTests|FullyQualifiedName~InstructionSetTests|FullyQualifiedName~InterruptTimingTests"
~~~
