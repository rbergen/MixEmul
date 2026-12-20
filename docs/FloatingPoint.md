# Inside a floating-point instruction

[MixEmul architecture](Architecture.md) · [The MIXAL program](../src/MixEmul/floatingpoint.mixal) · [C# dispatch](../src/MixLib/Instruction/FloatingPointInstructions.cs) · [Module execution](../src/MixLib/Modules/FloatingPointModule.cs)

**MixEmul 0.6.0.0.** This is the contract implemented by MixEmul, including the conventions of the supplied program. It describes the seven existing instructions. Adding a label to the program does not register a new mnemonic or allocate an instruction encoding.

The shortest way to understand the boundary is to watch `FADD TWO`. The main PC stays on `FADD`. A second PC visits a normalization routine twice and then the addition routine. The registers you see during those visits belong to the same physical register bank throughout. A saved copy lets the emulator give the caller back everything except the specified results.

## Try it in MIXAL

Save the following as a separate MIXAL program. Leave the leading whitespace on lines without a label. Open it in MixEmul and choose **Load** in the assembly result window. Use the supplied floating-point program with its default settings.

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

1. Begin with the tick counter at zero. Use **Step** five times. The main PC is now 105, the counter is 10, `rA` holds floating-point 3 and address 108 (`TWO`) holds floating-point 2. The decimal word values are 554434560 and 554172416 respectively.
2. Open **Floating Point** and set a breakpoint at `PRENORM`. Use **Run**. The editor attaches the module breakpoint manager when you first select that tab. At the first entry the main PC is still 105, the counter is 14 and `rA` contains the first operand. Run again to see the second operand at the same entry point.
3. Set a breakpoint at `FADD` in module memory. Continue. Before the routine’s first instruction, inspect **module word `ACC`** and **register `rA`**. The first holds 3 and the second holds 2, both in floating-point representation. The operand order matters for subtraction and division.
4. Clear the module breakpoints. Use **Tick** to follow the implementation, or **Step** to finish the pending main instruction. When the main PC reaches 106, `rA` holds floating-point 5 (554958848). The tick counter is still 14.
5. Step through `FIX`. At address 107, before `HLT`, `rA` holds integer 5 and the counter reads 17. Stop here when comparing timings, since halting can also advance time.

To read these words, split the five bytes into one exponent byte and four fraction bytes. For the normalized positive values here the exponent byte is 33, the bias is 32 and the first fraction byte is 2, 3 or 5. The remaining bytes are zero. Thus `+ 33 03 00 00 00` represents `(3/64) × 64^(33−32) = 3`. These are decimal byte values. The large decimal number in the word editor is the integer interpretation of the same bits.

### What the counters measure

Enable profiling and reset the profiling counts just before `FADD` if you want to isolate its cost. Resetting the elapsed tick display is a separate command. In the example above, a synchronous run of the supplied program produced these readings.

| Observation for the one addition | Value |
|---|---:|
| Main word 105, execution count | 1 |
| Main word 105, tick count | 4 |
| Sum of module execution counts | 66 |
| Sum of module profiling tick counts | 95 |

The four ticks are the machine’s charge for `FADD`. The 66 instructions include both visits to `PRENORM`. The 95 ticks are the sum of the costs of all 66 instructions. They do not advance the main clock. The module totals depend on the operands and the MIXAL implementation.

For a second experiment, replace `FADD TWO` with `FCMP TWO` and stop before `FIX`. The comparator should say Greater, `rA` should still contain floating-point 3, and neither operand will have gone through `PRENORM` during the comparison.

## What crosses the boundary

[InstructionSet](../src/MixLib/InstructionSet.cs) selects a fixed opcode and field combination and calls `FloatingPointInstructions.DoFloatingPoint`. Every row below validates the index field. The binary operations also calculate and check the indexed address in the **caller’s** memory view. Let A be the original accumulator and M the full addressed word. P(x) denotes the result returned by `PRENORM` for x.

| Instruction | Opcode | Field | Main ticks | Module `ACC` on operation entry | Live `rA` on operation entry | Result after return |
|---|---:|---:|---:|---|---|---|
| `FADD` | 1 | 6 | 4 | P(A) | P(M) | `rA` |
| `FSUB` | 2 | 6 | 4 | P(A) | P(M) | `rA` |
| `FMUL` | 3 | 6 | 9 | P(A) | P(M) | `rA` |
| `FDIV` | 4 | 6 | 11 | P(A) | P(M) | `rA` |
| `FLOT` | 5 | 6 | 3 | Unspecified | A | `rA` |
| `FIX` | 5 | 7 | 3 | Unspecified | A | `rA` |
| `FCMP` | 56 | 6 | 4 | A | M | Comparison indicator |

**All seven also set the caller’s overflow indicator on successful completion** from the exceptional addresses visited during the call. The module’s final live overflow bit is not copied out directly. For `FCMP` the original `rA` is restored. For the other six the original comparison indicator is restored. In all cases `rX`, `rI1` through `rI6` and `rJ` return to their saved values.

`FLOT` and `FIX` do not fetch a memory operand. They do not initialize `ACC` on entry. Its old contents can survive from a previous operation. Only rely on the inputs defined for the current phase.

### Two address spaces, one register bank

[ModuleSettings](../src/MixLib/Modules/Settings/ModuleSettings.cs) enables floating point by default and supplies the filename `floatingpoint.mixal` and a default size of 200 words. The constructor fixes the size for the module’s lifetime. Let N be the configured word count.

| Module addresses | Default | Contents |
|---|---|---|
| 0 through N−1 | 0–199 | MIXAL instructions, constants, generated words and working storage |
| N | 200 | Caller’s `rA` |
| N+1 through N+6 | 201–206 | Caller’s index registers in order |
| N+7 | 207 | Caller’s `rX` |
| N+8 | 208 | Packed address, indicators and `rJ` |

The module’s `Memory` view excludes the nine save words. `FullMemory` includes them and backs the GUI’s floating-point editor. Treat the last nine words as reserved even if the editor displays them. Altering the saved copy while stopped can change what the caller gets back.

[Registers.SaveToMemory](../src/MixLib/Registers.cs) uses the same layout as interrupt handling. For a module call the sign and bytes 1–2 hold **+0**, byte 3 encodes Less = 1, Greater = 2 and overflow = 4 (Equal contributes zero), and bytes 4–5 hold `rJ`. The main PC stays at the call site. There is no return address to retrieve from the packed word.

`Mix.Mode` becomes `Module`, while `FloatingPointModule.Mode` itself always reports `Normal`. The first describes who is executing. The second describes the environment in which module instructions run. The module has its own PC, symbols, memory, status and breakpoints. It has no device bank and no independent execution thread. Invoking a floating-point opcode from within the module fails the main-machine check. Device instructions report a missing device bank, and `INT` requires the main machine. There is one pending call per machine and no nested call stack.

## The call, phase by phase

```mermaid
sequenceDiagram
    participant Main as Main machine
    participant FP as FloatingPointModule
    Note over Main: PC 105: FADD TWO<br/>Save caller state
    Main->>FP: PRENORM with rA = A
    FP-->>Main: EXIT with rA = P(A)
    Note over Main: Keep P(A)
    Main->>FP: PRENORM with rA = M
    FP-->>Main: EXIT with rA = P(M)
    Main->>FP: FADD with ACC = P(A) and rA = P(M)
    FP-->>Main: EXIT with result in rA
    Note over Main: Save result<br/>Restore caller<br/>Apply outputs
    Note over Main: Advance to PC 106
```

1. **Validate.** `InitializeInstruction` captures the accumulator and resolves any operand address before changing mode. The pending state initially holds a reference to the addressed memory word. Arithmetic copies its value into `rA` on entry to the second normalization phase. Do not assume a detached snapshot of M was made at the start of the first phase.
2. **Enter.** `ValidateCall` checks the common symbols and operation entry point. `BeginCall` saves the registers once, records the pending call and changes the main mode. `ExecutionStatus` holds the prior mode, mnemonic, calling instruction value, phase, operands and accumulated overflow indication.
3. **Prepare.** `PrepareEntry` writes `rA`, sets the module PC and checks the entry breakpoint. Its Boolean result means **a breakpoint was reached**. A false result is normal. The remaining live registers are not cleared between phases.
4. **Execute.** The last charged main tick can execute the first module instruction immediately. Subsequent `Mix.Tick` calls revisit the calling word and dispatch to the pending operation without advancing main time. A module tick can execute a word, recognize a boundary or report a fault.
5. **Recognize `EXIT`.** The module checks the PC before decoding. When it equals `EXIT`, the module reports Idle. `ProcessStep` consumes the value in `rA` and either prepares another phase or finishes. Merely landing on `EXIT` and recognizing it on the next tick are distinct events.
6. **Return.** C# captures the result before `RestoreCaller` clears the pending call, reloads the register bank and restores the original mode. It then applies the outputs in the table. The main execution path counts the completed instruction and normally advances the main PC once. Both Normal and Control callers are supported by this implementation, including a Control caller at a negative address.

While the call is active the main timer and devices do not advance on module-only ticks. Queued interrupts wait. A return to Control mode still does not make a queued interrupt eligible. [Mix.Tick](../src/MixLib/Mix.cs) and [ModuleBase.ExecuteInstruction](../src/MixLib/Modules/ModuleBase.cs) account for progress separately in the two memories.

## The symbol contract

`ProgramLoader.LoadFloatingPoint` assembles the file and supplies both the instances and their symbols to the module. The loader checks placement before committing writes. The module then caches the common addresses from value symbols. It looks up the requested mnemonic in the loaded symbol collection for each new call.

| Symbol | Who uses it | Meaning |
|---|---|---|
| `ACC` | C# and MIXAL | Writable word for the left operand of binary operations. Distinct from register `rA`. |
| `PRENORM` | C# | Entry for each arithmetic operand. Accepts and returns a word in `rA`. |
| `EXIT` | C# | PC value marking the end of one phase. The instruction stored there is not executed on this path. |
| `FADD`, `FSUB`, `FMUL`, `FDIV`, `FLOT`, `FIX`, `FCMP` | C# | Operation entry points. Only the requested mnemonic is checked for a particular call. |
| `OFLO` | C# | Unexpected overflow at instruction start. Reports a runtime error before executing the word. |
| `EXPOV`, `EXPUN`, `FIXOV`, `DIVZRO` | C# | Exponent overflow, exponent underflow, conversion overflow and division by zero. Log the condition, latch overflow and continue through the code at that address. |
| `TEMP`, `FU`, `FV`, `HALF`, `EPSILON`, `ORDUV`, `NORM` and local labels | Supplied MIXAL program | Internal data and routines. C# does not resolve these names. |

**Load success does not prove callability.** Missing or out-of-range `ACC`, `PRENORM` or `EXIT` generates a warning on load and prevents a call. All three are required even for `FIX`. A missing or invalid operation entry fails when that operation is requested. The five condition labels are optional and do not receive the same range checks. Omitting one removes the corresponding C# detection. The loader does not establish that the labels have distinct addresses or that execution will eventually reach `EXIT`.

The supplied program places `EXIT HLT 0` at address zero. C# intercepts the address before fetch. A real `HLT` elsewhere invokes `FloatingPointModule.Halt`, which forwards the halt to the main machine. Use the `EXIT` address to understand phase completion. A halt instruction is not a general return convention.

### Arithmetic exceptions and faults

The distinction between `OFLO` and the other four condition labels is observable. With a clear overflow indicator, divide floating-point 3 by a zero word. The supplied routine reaches `DIVZRO`, executes its jump to `EXIT` and completes with overflow set. Do not interpret the returned accumulator as a valid quotient.

By contrast, `FLOT` starts with `JOV OFLO`. With overflow already set it takes that branch and the next module tick reports a runtime error. The caller’s saved state is restored and the main PC remains at the call. `FIX` has no such opening guard. On an ordinary successful conversion its returned overflow indicator can therefore be clear even when the caller entered with overflow set.

## Reading the supplied MIXAL

Follow these landmarks in [floatingpoint.mixal](../src/MixEmul/floatingpoint.mixal). Addresses quoted here apply to the supplied listing. The emulator binds names, so editing the program can move them.

- **`PRENORM` (25) and `NORM`.** `PRENORM` sets `rI3` to 1, extracts the exponent into `rI2`, clears `rX` and shifts the exponent out of `rA`. `NORM` sets `rI3` to 0. They share the code at `N1`. Follow `N2` and `N3` to see a left shift paired with an exponent decrement. `N5` examines the discarded byte, the extension and the parity of the retained byte when deciding whether to round. `EXPUNP` uses `rI3` to distinguish preparation from an arithmetic result.
- **`FADD` (64) and `FSUB`.** Subtraction negates the incoming right operand and falls through into addition. `ORDUV` orders the operands, uses `FU` and `FV` for their fractions and leaves the exponent difference in `rI1`. Watch `SRAX 0,1` align the smaller one. In the 3 + 2 example the difference is zero. Try changing the second `ENTA 3` to `ENTA 128` and compare the shift.
- **`ORDUVRT`.** `STJ ORDUVRT` changes the address field of `JMP *`. This is a MIXAL subroutine return within the module. It has a different purpose from `EXIT`, which hands control to C#. A single saved jump field cannot hold two outstanding return addresses.
- **`FMUL` and `FDIV`.** Follow the exponent arithmetic in `rI2` separately from the fraction in `rA:rX`. `MUL` and `DIV` are ordinary integer operations. Both paths reuse normalization.
- **`FLOT` and `FIX`.** `FLOT` supplies an initial exponent and uses `NORM`. `FIX` shifts the fraction and compares the discarded part in `rX` to one half before returning an integer.
- **`FCMP`.** Follow the subtraction, alignment and comparison against `EPSILON`. The last `CMPA` establishes the comparison indicator. The temporary accumulator used to compute it is discarded on return.

### Which registers can a routine reuse?

Use the save area to understand restoration, not as MIXAL working storage. In particular, the host does not preserve a separate copy of the scratch registers between the two visits to `PRENORM` and the arithmetic entry. The supplied routine uses `rI1` for alignment, `rI2` for exponent work, `rI3` to distinguish normalization paths, and `rX` for extra precision. These are conventions of this listing. Only the phase inputs and outputs above cross the C# boundary. Module words, including modified instructions such as `ORDUVRT`, persist across calls.

## Pausing, abandonment and reset

| Event | Consequence for the caller |
|---|---|
| Entry breakpoint | The new `rA` and PC are already visible. The entry instruction has not run. |
| Breakpoint inside the routine or a stop between ticks | The pending call and its working registers survive. Resume continues the phase. The GUI’s Stop request can only take effect when execution observes it. |
| Rejected load | Layout validation precedes clearing the current instruction. The paused call can resume. |
| Changed main PC, explicit departure from Module mode, accepted replacement program, module reset or disable | Cancel the pending call and restore the caller before applying the new operation. No successful result is committed. A changed module PC instead redirects execution within the module. |
| Different calling word on resume | `Mix.Tick` compares the word’s `LongValue` with the saved instruction value. A mismatch cancels the call before executing the replacement with caller registers. |
| Invalid module instruction or runtime error | Report failure to the main machine, restore the caller and leave the main PC at the failed call. Module memory writes already made are not rolled back. |
| `FloatingPointModule.Reset` versus `ClearProgram` | Reset clears execution state but retains the program and symbols. ClearProgram also clears memory, symbols and cached entry addresses. |
| `Mix.Reset` versus the GUI Reset command | The machine abandons execution, resets registers, memory, devices, timer and interrupt state and returns to Normal. The GUI additionally reloads the control program, clears and reloads the floating-point program, and refreshes the editors and their breakpoints. |

### Where to verify the contract

[Caller lifecycle tests](../tests/MixAssembler.Tests/FloatingPointExecutionTests.cs) use short substitute MIXAL routines to isolate restoration, mode changes, interleaved machines and interrupted calls. [Module execution tests](../tests/MixLib.Tests/Execution/ModuleExecutionTests.cs) cover signed zero, entry breakpoints, jumps, invalid words and symbol replacement. [Instruction set tests](../tests/MixLib.Tests/InstructionSetTests.cs) cover decoding. Those fixtures answer different questions from the arithmetic walkthrough, which exercises the supplied program itself.

From the repository root on Windows with the .NET SDK, run the focused suites with PowerShell.

~~~powershell
dotnet test tests/MixAssembler.Tests --filter FullyQualifiedName~FloatingPointExecutionTests
dotnet test tests/MixLib.Tests --filter "FullyQualifiedName~ModuleExecutionTests|FullyQualifiedName~InstructionSetTests|FullyQualifiedName~InterruptTimingTests"
~~~
