# Calling an instruction implemented in MIXAL

**Design proposal · No change to MixEmul 0.6.0.0**

[Design and lifecycle](InstructionExtensions.md) · [Encoding map](InstructionEncoding.md) · [Current floating-point contract](FloatingPoint.md)

Consider a programmer implementing `MAX`. The program supplies rA and a memory operand. The routine compares them, perhaps changes rA and returns. Its comparison and internal jump also change CI and rJ. Should the caller see those changes? Only if the definition declares those outputs.

```text
* @INSTRUCTION MAX 5 10 3 A,V A
MAX     CMPA    [V]
        JGE     EXIT
        LDA     [V]
        JMP     EXIT
EXIT    HLT     0
        END     MAX
```

This is a proposed standalone module listing. In a combined listing reuse the single shared `EXIT` and `END`. The loader binds `MAX` to the label. Reaching `EXIT` returns before fetching the word there, so the placeholder halt never executes. With rA = 3 and memory[200] = 9, `MAX 200` returns 9 and leaves memory[200], rJ and the caller's comparison unchanged. On equality the branch retains the original accumulator, including its sign for zero.

## What crosses the boundary

The design requires explicit inputs and outputs. The following names and initialization rules are proposed. A declared output need not be an input. An input may be used as scratch without being returned.

| Resource | Entry if declared | Return if declared |
|---|---|---|
| `A`, `X` | Full signed register | Full signed register |
| `I1` through `I6` | Signed two-byte index | Same width and sign |
| `J` | Saved jump register | Jump register only, never the main PC |
| `CI`, `OV` | Comparison indicator, overflow toggle | Corresponding indicator only |
| `I` | Original signed instruction word at `[I]` | Forbidden |
| `V` | Full signed addressed word at `[V]` | Forbidden |

Proposed defaults for undeclared register inputs are positive zero, equal and overflow clear. Preserve signed zero by copying words and signs directly. An undeclared output always retains its saved value. In particular, `OV` as an output replaces the old toggle. An implementation needing sticky overflow must request `OV` on entry and combine it with its result.

There is no general status word, continuation address, memory destination or device channel. Conditional instructions can produce CI for a subsequent ordinary MIX jump. A caller can store the result with `STA`. Only the main machine determines where execution continues.

### Addressing without a shared memory bus

`[I]` is the complete original word. `LDA [I](0:2)` reads the signed address part, while `LDA [I](3:3)` reads the encoded index number. Neither expression supplies an effective address. The brackets intentionally lie outside the MIX character repertoire. They occur in source, never in the encoded word.

`[V]` is a snapshot. For `MAX 198,2` with rI2 = 2, the host reads word 200 **before** initializing the working registers. The module need not request `I2`. It would have to request `I2` separately to inspect the register. Use the original caller's memory bounds, including negative addresses for a Control caller. Validate the index even without V. Without V, perform no memory lookup and do not reject an unused address merely because it lies outside memory.

I propose resolving the two tokens as complete address parts in extension source only, with ordinary field selection and no indexing of the tokens. Reserve two readable words inside the module's encodable address range, report their positions and available capacity in the listing, and reject layout overlaps. The final placement and whether these words count against configured capacity remain open. The [current module](../src/MixLib/Modules/FloatingPointModule.cs) has a default 200-word program view and nine private save words beyond it. Simply putting tokens beyond that view would make normal loads fail.

A shared routine can serve callers with different inputs. Resolve the token during assembly, then check access against the current call. A missing input must never expose an earlier call's value. Protect the underlying addresses for direct, indexed, `MOVE` and self-modified instructions too. Checking the spelling of `STA [V]` alone is insufficient. Neither special address can alias the caller's save area. Whether to trap a read of an undeclared slot or present a cleared word remains open. Trapping makes a faulty definition easier to diagnose.

## One entry, one return

```mermaid
sequenceDiagram
    participant M as Main machine
    participant H as Call handler
    participant E as Extension MIXAL
    M->>H: Dispatch fixed instruction
    H->>H: Validate and snapshot inputs
    H->>H: Save caller and prepare registers
    H->>E: Enter at mnemonic
    loop Until return or fault
        E->>E: Execute ordinary MIX instructions
    end
    alt EXIT reached
        E-->>H: Declared results ready
        H->>H: Capture outputs and restore caller
        H-->>M: Apply outputs and complete once
    else Fault or cancellation
        H-->>M: Restore caller without results
    end
```

1. **Validate before switching.** Require a loaded image, distinct valid entry and return addresses, an allowed instruction and all requested inputs. Save the original mode, PC, calling word, register bank and indicators. Capture operands once at dispatch, after the last charged main tick's device progress.
2. **Enter once.** Set up module memory inputs and registers, then select the module PC. An entry breakpoint sees the prepared state before the first instruction. Repeated main ticks must resume the same call without sampling operands again.
3. **Run locally.** Module jumps, stores and subroutine calls stay within module memory. No nested instruction extensions, interrupt dispatch, main-memory references or I/O. Enforce these rules on decoded words at execution time, even if the assembler already diagnosed them. A jump to an ordinary shared MIXAL routine remains legal.
4. **Return once.** On recognition of `EXIT`, capture only the selected outputs, restore the caller including Normal or Control mode, and overlay those results. Let the usual completion path count the instruction and advance the main PC once. Capturing after restoration would lose the result.
5. **Account for time.** Use a fixed positive main tick cost. Module-only ticks advance neither devices nor the main timer. Module profiling records the MIXAL work separately. A queued interrupt waits for an eligible Normal boundary. The [current trace](FloatingPoint.md#what-the-counters-measure) shows why the counts differ.

| Event | Proposed outcome |
|---|---|
| Pause or breakpoint inside the routine | Retain call, private working state and operand snapshots for resume |
| Stop request | Pause at a supported execution boundary. Do not equate Stop with cancellation |
| Edit module PC while paused | Redirect local execution only |
| Redirect main PC, replace the calling word or abandon the module | Restore the saved caller first. Apply the requested change without committing outputs |
| Reset or accepted replacement of the main program | Cancel before applying reset or loader semantics |
| Invalid word, forbidden operation or runtime error | Restore caller and report the fault at the calling PC. Retain the module PC in diagnostics |
| Module reload while a call is pending | Reject it until completion or explicit abandonment, preserving the paused image |

Memory written by MIXAL persists across calls, including a patched return instruction. Restoration covers caller state only. The programmer must initialize scratch words as needed. A routine that loops forever requires a usable Stop path. Do not infer completion from an unchanged PC.

**A compatibility decision about halt.** Today `FloatingPointModule.Halt` calls `Mix.Halt`. I propose treating an executed `HLT` away from `EXIT` as a module fault. This gives MIXAL a way to signal failed execution without exporting another word or controlling the main machine. Use the halt operand as a diagnostic code if needed. The meaning of such codes belongs to the module author. This proposal changes the behaviour of custom modules that deliberately halt the caller.

## Porting the seven shipped operations

The table gives proposed **hardcoded** characteristics. The user selects any subset by name alone. A label in the image does not activate the corresponding encoding. The current [listing](../src/MixEmul/floatingpoint.mixal) requires migration before it can use this contract. Use the [current phase trace](FloatingPoint.md#the-call-phase-by-phase) as the baseline. The new host would never look up `ACC`, `PRENORM`, `OFLO` or the names of arithmetic conditions.

| Entry | C,F | Ticks | Proposed inputs | Outputs | MIXAL responsibility |
|---|---|---:|---|---|---|
| FADD | 1,6 | 4 | A,V,OV | A,OV | Prepare both operands, order fractions, align, add and normalize |
| FSUB | 2,6 | 4 | A,V,OV | A,OV | Prepare both, negate the right operand and enter the shared addition body |
| FMUL | 3,6 | 9 | A,V,OV | A,OV | Prepare both, combine exponents, multiply fractions and normalize |
| FDIV | 4,6 | 11 | A,V,OV | A,OV | Prepare both, adjust exponents, divide and handle zero divisor |
| FLOT | 5,6 | 3 | A,OV | A,OV | Check incoming overflow, seed exponent and normalize the integer |
| FIX | 5,7 | 3 | A | A,OV | Shift and round to integer, reporting conversion overflow |
| FCMP | 56,6 | 4 | A,V,OV | CI,OV | Compare unprepared operands using the listing's tolerance and retain the caller's A |

**Why OV appears on entry.** Existing arithmetic shares the caller's live toggle during preparation. In particular, `FLOT` and `FCMP` test it with `JOV OFLO`. `FIX` has no such guard. Clearing OV unconditionally on entry would make some current faults disappear. Preserve the actual point of each test and compare both initial toggle states before finalizing the declarations. The current arithmetic output is a latch recording exceptional addresses, not simply the last live bit.

### Reworking FADD in MIXAL

For the existing 3 + 2 example, rA enters with floating-point 3 and `[V]` contains floating-point 2. A possible internal sequence is:

1. Save a local return link and run `PRENORM` on rA. Keep P(3) in a private word.
2. Load `[V]` into rA and invoke the same routine again. Keep P(2) in rA.
3. Restore P(3) to `ACC` without losing P(2). The current normalization code writes `ACC` itself, so leaving P(3) there during the second pass would corrupt the left operand.
4. Enter the existing arithmetic body, with its own internal labels. Route normal and exceptional exits through the appropriate MIXAL return paths. Return floating-point 5 and clear OV on ordinary success.

The existing normalization paths can branch straight to `EXIT`. Convert the preparation paths to local returns before reusing them. A single patched `JMP` cannot hold multiple outstanding links, so give each call depth its own return storage. Keep that layout in MIXAL. C# has no phase counter for this algorithm.

### Reporting exceptional outcomes

`EXPOV`, `EXPUN`, `FIXOV` and `DIVZRO` currently latch overflow and allow execution to continue. `OFLO` faults. Preserve this distinction. One possible implementation uses a private MIXAL word as a per-call latch and returns the live toggle only at the common epilogue. Clear a stray toggle with `JOV` targeting the following instruction. To set it deliberately, preserve the result, add one to a maximum positive word and reload the result. Loads leave the toggle unchanged. Preserve CI on comparison paths. Such work counts in module profiling only.

A diagnostic halt could replace the fault path. The four named informational messages cannot be reconstructed from one returned bit. Decide separately whether to retain those messages through optional diagnostic metadata. Do not introduce a hidden list of arithmetic labels in the dispatcher.

### A new operation as a design test

`FSQRT` at (5,8) could request A and return A,OV. Its MIXAL code could call local fraction and normalization routines, but executing the encoded `FDIV` from inside the implementation would be a nested extension call. For a test, convert 144 with `FLOT`, perform `FSQRT`, then `FIX`. Expect integer 12. Specify negative input, signed zero, rounding and timing before adopting the instruction. This is a feasibility example, not a new standard opcode.

## Compatibility checks before migration

- Run all seven current operations with positive and negative zero, ordinary and boundary values, both initial overflow states and both caller modes. Compare declared outputs, untouched registers, indicators, PC, ticks and fault location.
- Compare `FDIV` by zero, `FIX` overflow and `FLOT` with incoming overflow. Do not require an undefined arithmetic result to be a useful quotient.
- Pause before the second normalization and edit the addressed main word. Today the coordinator retains a reference until that phase. A snapshot deliberately removes this dependency. Document the changed debugger behaviour.
- Repeat the [lifecycle tests](../tests/MixAssembler.Tests/FloatingPointExecutionTests.cs) and [module execution tests](../tests/MixLib.Tests/Execution/ModuleExecutionTests.cs) with redirected execution, a failed load, cancellation and reset. Verify that stop and resume do not charge main time twice.
- Measure the resulting listing including literals, scratch, input slots and return storage against the configured capacity. Changed local addresses, breakpoint sequences and profile counts are expected. Main timing and caller restoration remain the comparison points.
