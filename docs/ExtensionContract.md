# Calling an instruction implemented in MIXAL

**Calling convention · MixEmul 0.7.0.0**

[Design and lifecycle](InstructionExtensions.md) · [Encoding map](InstructionEncoding.md) · [Floating-point example](FloatingPoint.md)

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

This standalone listing works with [comment discovery enabled](InstructionExtensions.md#try-the-comment-workflow) and an empty JSON instructions array. In a combined listing reuse the single shared `EXIT` and `END`. The loader binds `MAX` to the label. Reaching `EXIT` returns before fetching the word there, so the placeholder halt never executes. With rA = 3 and memory[200] = 9, `MAX 200` returns 9 and leaves memory[200], rJ and the caller's comparison unchanged. On equality the branch retains the original accumulator, including its sign for zero.

## What crosses the boundary

Declare inputs and outputs separately. A declared output need not be an input. An input may be used as scratch without being returned.

| Resource | Entry if declared | Return if declared |
|---|---|---|
| `A`, `X` | Full signed register | Full signed register |
| `I1` through `I6` | Signed two-byte index | Same width and sign |
| `J` | Saved jump register | Jump register only, never the main PC |
| `CI`, `OV` | Comparison indicator, overflow toggle | Corresponding indicator only |
| `I` | Original signed instruction word at `[I]` | Forbidden |
| `V` | Full signed addressed word at `[V]` | Forbidden |

Undeclared registers start at positive zero, the comparison indicator at Equal and the overflow toggle clear. Preserve signed zero by copying words and signs directly. An undeclared output always retains its saved value. In particular, `OV` as an output replaces the old toggle. An implementation needing sticky overflow must request `OV` on entry and combine it with its result.

There is no general status word, continuation address, memory destination or device channel. Conditional instructions can produce CI for a subsequent ordinary MIX jump. A caller can store the result with `STA`. Only the main machine determines where execution continues.

### Addressing without a shared memory bus

`[I]` is the complete original word. `LDA [I](0:2)` reads the signed address part, while `LDA [I](3:3)` reads the encoded index number. Neither expression supplies an effective address. The brackets intentionally lie outside the MIX character repertoire. They occur in source, never in the encoded word.

`[V]` is a snapshot. For `MAX 198,2` with rI2 = 2, the host reads word 200 **before** initializing the working registers. The module need not request `I2`. It would have to request `I2` separately to inspect the register. Use the original caller's memory bounds, including negative addresses for a Control caller. Validate the index even without V. Without V, perform no memory lookup and do not reject an unused address merely because it lies outside memory.

The module assembler accepts `[I]` and `[V]` as complete address parts on memory reads, with ordinary field selection and no indexing of the tokens. Their read-only addresses are −2 and −1 respectively. Neither consumes program space. The [module](../src/MixLib/Modules/ExtensionModule.cs) has a default 320-word program view and nine private save words beyond it.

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
        E->>E: Execute local instructions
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
3. **Run locally.** Module jumps, stores and subroutine calls stay within module memory. The local `[NAND]` primitive executes like an ordinary memory operation and never starts another call. No nested instruction extensions, interrupt dispatch, main-memory references or I/O. Enforce these rules on decoded words at execution time, even if the assembler already diagnosed them. A jump to an ordinary shared MIXAL routine remains legal.
4. **Return once.** On recognition of `EXIT`, capture only the selected outputs, restore the caller including Normal or Control mode, and overlay those results. Let the usual completion path count the instruction and advance the main PC once. Capturing after restoration would lose the result.
5. **Account for time.** Use a fixed positive main tick cost. Module-only ticks advance neither devices nor the main timer. Module profiling records the MIXAL work separately. A queued interrupt waits for an eligible Normal boundary. The [current trace](FloatingPoint.md#what-the-counters-measure) shows why the counts differ.

| Event | Outcome |
|---|---|
| Pause or breakpoint inside the routine | Retain call, private working state and operand snapshots for resume |
| Stop request | Pause at a supported execution boundary. Do not equate Stop with cancellation |
| Edit module PC while paused | Redirect local execution only |
| Redirect main PC, replace the calling word or abandon the module | Restore the saved caller first. Apply the requested change without committing outputs |
| Reset or accepted replacement of the main program | Cancel before applying reset or loader semantics |
| Invalid word, forbidden operation or runtime error | Restore caller and report the fault at the calling PC. Retain the module PC in diagnostics |
| Module reload while a call is pending | Reject it until completion or explicit abandonment, preserving the paused image |

Memory written by MIXAL persists across calls, including a patched return instruction. Restoration covers caller state only. The programmer must initialize scratch words as needed. A routine that loops forever requires a usable Stop path. Do not infer completion from an unchanged PC.

**Halting during a call.** Reaching `EXIT` returns to the caller before executing the instruction there. Executing `HLT` elsewhere during a call reports a module fault. The halt operand appears in the diagnostic, so a module author can use it to identify the failure.

## Porting the seven shipped operations

The [supplied listing](../src/MixEmul/extensions.mixal) implements the following [predefined operations](../src/MixLib/ExtensionDefinition.cs). See the [debugger walkthrough](FloatingPoint.md#the-call-phase-by-phase) for a trace.

| Entry | C,F | Ticks | Inputs | Outputs | MIXAL responsibility |
|---|---|---:|---|---|---|
| FADD | 1,6 | 4 | A,V,OV | A,OV | Prepare both operands, order fractions, align, add and normalize |
| FSUB | 2,6 | 4 | A,V,OV | A,OV | Prepare both, negate the right operand and enter the shared addition body |
| FMUL | 3,6 | 9 | A,V,OV | A,OV | Prepare both, combine exponents, multiply fractions and normalize |
| FDIV | 4,6 | 11 | A,V,OV | A,OV | Prepare both, adjust exponents, divide and handle zero divisor |
| FLOT | 5,6 | 3 | A,OV | A,OV | Check incoming overflow, seed exponent and normalize the integer |
| FIX | 5,7 | 3 | A | A,OV | Shift and round to integer, reporting conversion overflow |
| FCMP | 56,6 | 4 | A,V,OV | CI,OV | Compare unprepared operands using the listing's tolerance and retain the caller's A |

**Why OV appears on entry.** `FLOT` and `FCMP` test the incoming toggle with `JOV OFLO`. The four arithmetic routines test it after preparing the operands. `FIX` starts with a clear toggle.

### Reworking FADD in MIXAL

`PREP` saves its return in `PREPRT` and invokes `PRENORM` twice, first on the accumulator and then on `[V]`. Each invocation returns through `PRET`. The routine saves the first result in `FIRST` and transfers it to `ACC` through rX, preserving the second result in rA. The arithmetic body begins at `FPLUS`.

### Reporting exceptional outcomes

The [exception paths](FloatingPoint.md#arithmetic-exceptions-and-faults) use rI4 to remember exponent overflow and `SETOV` to return a set toggle. `OFLO` executes `HLT 1` to fault the call. The dispatcher has no arithmetic label table.

## Bitwise operations in plain MIXAL

Each of the three predefined bitwise instructions takes A and V, returns A alone and works on the 30 magnitude bits. Preserve the sign of rA even when the magnitude becomes zero. Ignore the sign of V. The caller's overflow toggle and comparison indicator survive, although the routine uses overflow internally.

| Entry | C,F | Main ticks | Inputs | Outputs | Result bit |
|---|---|---:|---|---|---|
| AND | 5,3 | 2 | A,V | A | Both bits set |
| OR | 5,4 | 2 | A,V | A | At least one set |
| XOR | 5,5 | 2 | A,V | A | Exactly one set |

Knuth specifies the sign rule and two units of time for `XOR` in *The Art of Computer Programming*, volume 1, third edition, §2.5, exercise 28 (p. 455). Using the same timing and sign rule for `AND` and `OR` is a MixEmul convention. The [encoding map](InstructionEncoding.md) distinguishes the assigned and conventional field numbers.

### How to read one bit without a bit instruction

Double a positive magnitude by adding it to itself. In a six-bit-byte MIX machine the result wraps modulo 2³⁰. The bit that fell off the left end is now in the overflow toggle. `JNOV` tests and clears it. Repeat for the other word. There is no need for binary shifts, parity jumps, multiplication, division or any extension instruction.

The pair of bits has a sum of 0, 1 or 2. That sum is enough to evaluate any of these three symmetric operations. The six words `0 0 1 0 1 1` contain three overlapping truth tables.

| Operation | Starting offset | Sum 0 | Sum 1 | Sum 2 |
|---|---:|---:|---:|---:|
| AND | 0 | 0 | 0 | 1 |
| OR | 3 | 0 | 1 | 1 |
| XOR | 1 | 0 | 1 | 0 |

For example, with rA = −10 and V = +12, the low four bits are `1010` and `1100`. Their sums from left to right are 2, 1, 1, 0. The three rows give −8, −14 and −6 respectively. Equal magnitudes under XOR with a negative accumulator produce **negative zero**.

### A runnable experiment for 0.6.0.0

This standalone test uses only standard MIX instructions. In 0.7.0.0 leave the three bitwise operations unselected when assembling it. `AND`, `OR` and `XOR` are location labels. Set rA and the word `VALUE` at address 41, set the PC to 0, 2 or 4 respectively and stop at 42 before `HLT`. For the extension module, replace `VALUE` with `[V]`, drop its storage word and reuse the common exit. The ordinary program does not emulate caller restoration.

```text
        ORIG    0
AND     ENT1    0
        JMP     START
OR      ENT1    3
        JMP     START
XOR     ENT1    1
START   STA     RESULT
        LDA     RESULT(1:5)
        STA     LEFT
        STZ     RESULT(1:5)
        LDA     VALUE(1:5)
        STA     RIGHT
        ENT3    30
        JOV     LOOP
LOOP    ENT2    0,1
        LDA     LEFT
        ADD     LEFT
        STA     LEFT
        JNOV    SECOND
        INC2    1
SECOND  LDA     RIGHT
        ADD     RIGHT
        STA     RIGHT
        JNOV    APPEND
        INC2    1
APPEND  LDA     RESULT(1:5)
        ADD     RESULT(1:5)
        ADD     TABLE,2
        STA     RESULT(1:5)
        DEC3    1
        J3P     LOOP
        LDA     RESULT
        JMP     EXIT
TABLE   CON     0
        CON     0
        CON     1
        CON     0
        CON     1
        CON     1
LEFT    CON     0
RIGHT   CON     0
RESULT  CON     0
VALUE   CON     0
EXIT    HLT     0
        END     AND
```

`RESULT` is initialized with the accumulator sign and a cleared magnitude. Fields (1:5) omit the sign on both loads and stores. The initial `JOV` clears any old overflow, with either path reaching `LOOP`. Each iteration starts rI2 at the chosen table offset, increments it once per carry and appends the selected bit by doubling the partial result and adding 0 or 1. After k iterations the result magnitude contains exactly the first k output bits. It always fits, so neither result addition can leave a spurious carry for the next iteration.

### Cost and verification

The standalone listing uses 43 words. Of these, **41 words** are shared code, table and scratch space, plus one test operand and one halt placeholder. A separate driver assembled the listing with the unchanged Release assembler and stepped the synchronous main machine until the PC reached `EXIT`. It compared both magnitude and sign against host-language bitwise operations. No host code participated in the MIXAL calculation.

| Entry | Trials passed | MIX instructions executed | Ordinary MIX ticks |
|---|---:|---:|---:|
| AND | 4,724 | 462–522 | 769–829 |
| OR | 4,724 | 462–522 | 769–829 |
| XOR | 4,724 | 461–521 | 768–828 |

Each operation used 25 pairs drawn from zero, one, all ones and the two alternating masks, all 900 pairs of single-bit positions, and 256 pseudorandom magnitude pairs. Each pair ran under all four sign combinations. The driver also varied initial overflow. This covers 14,172 trials, not every possible word pair. The bounds follow from the loop. Each set bit across both inputs costs one extra `INC2`, for at most 60 extra ticks. XOR falls through into setup, saving one jump.

For an ordinary program, spending roughly 800 ticks to combine two words is expensive. As a visible MIXAL model of a two-tick hardware instruction, the loop is practical to study and modest in storage. The host still executes hundreds of instructions per call. The two-tick charge does not imply a corresponding wall-clock speedup. Profile extension-heavy programs before drawing conclusions about interactive speed.

## Bitwise operations with NAND

The board supplies 30 independent NAND gates. For each bit position the output is zero only when both inputs are one. There is no carry between positions. A single `[NAND]` applies all 30 gates in parallel.

| Property | Behavior |
|---|---|
| Operands | rA and the full word at the indexed module address, including `[V]` when declared |
| Result | Replace only the magnitude of rA with the low 30 bits of the complemented bitwise conjunction |
| Preserved state | Sign of rA, other registers, CI, OV and memory. Ignore the operand sign |
| Execution | Advance the module PC normally. One module tick. No extra main ticks |
| Validation | Valid MIX index and readable module address required. No field suffix. Fault before changing rA on a bad operand |

The [module decoder](InstructionEncoding.md#decoding-inside-the-extension-module) recognizes this primitive without any entry in JSON. The public instructions still require independent selection. They have the same A,V inputs, A output, sign convention and two main ticks as the arithmetic version.

### Deriving the three operations

Let N(a,b) denote NAND on the magnitudes. N(a,a) complements a. That gives three short constructions.

| Operation | Construction | NAND operations |
|---|---|---:|
| AND | Set t = N(a,b), then take N(t,t) | 2 |
| OR | Apply De Morgan's law using N(N(a,a),N(b,b)) | 3 |
| XOR | Set t = N(a,b), then take N(N(t,a),N(b,t)) | 4 |

For XOR, `BOTH` holds the intermediate t. `BITTMP` holds N(t,a) while rA computes N(b,t). The last NAND combines these two intermediate words.

```mermaid
flowchart LR
    a["A"] --> t["NAND · BOTH"]
    b["V"] --> t
    a --> l["NAND · BITTMP"]
    t --> l
    b --> r["NAND · rA"]
    t --> r
    l --> out["NAND · XOR result"]
    r --> out
```

### Alternative module listing

The [shipped module](../src/MixEmul/extensions.mixal) uses the NAND implementation below. To try the arithmetic version, replace everything from `* BITWISE ROUTINES` through `END` with the contents of [bitwise-arithmetic.mixal](../src/MixEmul/bitwise-arithmetic.mixal). This file supplies the replacement tail, including `END EXIT`. Both versions use the same shared `EXIT` and the same three labels. Changing the implementation leaves the default selection unchanged.

```text
AND     [NAND]  [V]
        STA     BITTMP
        [NAND]  BITTMP
        JMP     EXIT
OR      STA     ORIGA
        [NAND]  ORIGA
        STA     BITTMP
        LDA     [V](1:5)
        [NAND]  [V]
        [NAND]  BITTMP
        STA     ORIGA(1:5)
        LDA     ORIGA
        JMP     EXIT
XOR     STA     ORIGA
        [NAND]  [V]
        STA     BOTH
        [NAND]  ORIGA
        STA     BITTMP
        LDA     [V](1:5)
        [NAND]  BOTH
        [NAND]  BITTMP
        STA     ORIGA(1:5)
        LDA     ORIGA
        JMP     EXIT
ORIGA   CON     0
BOTH    CON     0
BITTMP  CON     0
```

`AND` never loads a new accumulator sign. `OR` and `XOR` both load the magnitude of V into rA. To restore the original sign, each stores only bytes 1 through 5 of the result into `ORIGA` and reloads the complete word. Skipping those two instructions would lose negative zero as well as the sign of ordinary negative results.

### Comparing the two implementations

| Operation | Arithmetic instructions executed | NAND version instructions executed | NAND version module ticks, modeled |
|---|---:|---:|---:|
| AND | 462–522 | 4 | 5 |
| OR | 462–522 | 9 | 14 |
| XOR | 461–521 | 11 | 17 |

The NAND listing occupies 24 instructions and three scratch words. The arithmetic listing uses 41 words excluding its test operand and exit. Counts include the jump to `EXIT` but exclude the placeholder there. The main instruction costs two ticks in either case. Swapping the routines changes the module profile while preserving the calling program.

[Integration tests](../tests/MixAssembler.Tests/BitwiseRoutineTests.cs) assemble the actual combined source with each implementation. They compare magnitudes and signs against bitwise results, check indexed operands and caller restoration, and interleave arithmetic and logical instructions. The [selection tests](../tests/MixLib.Tests/InstructionSetTests.cs) cover all 1,024 subsets of the ten predefined operations.

## FSQRT in MIXAL

The [shipped program](../src/MixEmul/extensions.mixal) declares its own square root.

~~~text
* @INSTRUCTION FSQRT 5 8 20 A A,OV
~~~

With the shipped JSON, enable ‘Process instruction comments’ and choose Reload before assembling this example. Reload leaves memory intact. Check any loaded program before continuing because existing words may now decode differently.

~~~text
        ENTA    144
        FLOT
        FSQRT
        FIX
        HLT
        END     0
~~~

After four steps rA holds 12 and the main clock has advanced 27 ticks. `FSQRT` costs 20 of those ticks regardless of how many iterations it takes. It reads only rA and replaces both rA and OV. A zero fraction returns signed zero with OV clear. A negative nonzero operand returns unchanged with OV set. Positive inputs return the nearest representable root with OV clear.

### Following the calculation

1. **Normalize.** Write the input as `f × 64^(e−36)`, where `f` is the four-byte fraction interpreted as an integer and `e` is the stored exponent. At `SQNORM` the routine shifts out leading zero bytes and decrements the exponent for each one. The adjusted exponent can be negative even though the root fits.
2. **Scale.** At `SQEXP`, dividing `e+33` by two gives the result exponent, rounded down. The dividend for the root is `N = f × 64^4` for even `e` or `f × 64^3` for odd `e`. The two words `FIRST` and `SQLOW` hold N.
3. **Iterate.** Stop at `SQSTEP` to watch integer Newton iteration. Starting from the upper bound `g = 64^4`, divide N by g with ordinary MIX `DIV`. While the quotient is smaller than g, replace g with the integer average of g and the quotient. The first estimate that no longer decreases is the integer part of the root.
4. **Round.** At `SQROUND` the result rounds up exactly when `N > g² + g`. A quotient of g rounds down. A quotient of g+1 rounds up only if the remainder is nonzero. Any larger quotient rounds up. An exact tie would require the integer N to end in a quarter.

The [square-root tests](../tests/MixAssembler.Tests/SquareRootTests.cs) check the rounded result against squared half-unit boundaries, including unnormalized inputs and both exponent parities.

## Checks when changing module code

- Run all seven current operations with positive and negative zero, ordinary and boundary values, both initial overflow states and both caller modes. Compare declared outputs, untouched registers, indicators, PC, ticks and fault location.
- Compare `FDIV` by zero, `FIX` overflow and `FLOT` with incoming overflow. Do not require an undefined arithmetic result to be a useful quotient.
- Pause before the second normalization and edit the addressed main word. Verify that the routine continues to use the snapshot taken at entry.
- Repeat the [lifecycle tests](../tests/MixAssembler.Tests/ExtensionExecutionTests.cs) and [module execution tests](../tests/MixLib.Tests/Execution/ModuleExecutionTests.cs) with redirected execution, a failed load, cancellation and reset. Verify that stop and resume do not charge main time twice.
- Size the default allocation from the resulting listing including literals and scratch words. The two read-only input addresses and the nine caller save words are outside that allocation. Respect an explicitly configured capacity. Changed local addresses, breakpoint sequences and profile counts are expected. Main timing and caller restoration remain the comparison points.
