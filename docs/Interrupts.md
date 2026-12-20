# Interrupts and Control mode

[Architecture](Architecture.md) · [Instruction execution](InstructionExecution.md) · [Device operations](Devices.md)

How can the same `INT` instruction enter a handler and return from it? Look at the mode before the instruction executes. The following experiment uses the [control program](../src/MixEmul/control.mixal) shipped with MixEmul. Check that location −12 contains `INT 0` before you begin. A custom control program may do something else.

```text
        ORIG    100
START   ENTA    42
        INT     0
        INCA    1
        HLT
        END     START
```

Step from `START`. The table assumes no other pending interrupt. Use the main memory view to inspect negative addresses while in Control mode.

| After | Mode | PC | rA | What to look for |
|---|---|---:|---:|---|
| `ENTA 42` | Normal | 101 | 42 | The next instruction requests an interrupt |
| `INT 0` at 101 | Control | −12 | 42 | Word −9 holds 42 and the address field of −1 holds 102 |
| `INT 0` at −12 | Normal | 102 | 42 | The saved registers are live again |
| `INCA 1` | Normal | 103 | 43 | Normal execution has resumed |

Try changing the live accumulator while stopped at −12. The return reloads it from −9. Changing the saved word instead changes what the interrupted program sees. Reload the example before repeating it.

## What the machine saves

Knuth proposes interrupts as an extension to MIX in *The Art of Computer Programming*, volume 1, third edition, §1.4.4, exercise 18 (p. 228). Read the exercise alongside [InterruptHandler](../src/MixLib/Interrupts/InterruptHandler.cs). In MixEmul the handler changes the main machine's memory bounds. Control code can use negative addresses as well as ordinary memory. This is different from the [separate memory used for floating-point code](FloatingPoint.md#two-address-spaces-one-register-bank).

| Main memory | Contents in MixEmul |
|---|---|
| −40 through −20 | Device vectors. Unit n enters at −20 − n, so the printer enters at −38 |
| −12 | Forced interrupt vector |
| −11 | Timer interrupt vector |
| −10 | Countdown word |
| −9 | Saved rA |
| −8 through −3 | Saved rI1 through rI6, in order |
| −2 | Saved rX |
| −1 | Sign and bytes 1–2 hold the return address, byte 3 holds flags, bytes 4–5 hold rJ |

[Registers.SaveToMemory](../src/MixLib/Registers.cs) encodes less as 1, greater as 2 and equal as 0. Overflow adds 4. On return, `LoadFromMemory` reconstructs the signed address and `HandleInterrupt` takes its magnitude for Normal memory. The return address and rJ have independent jobs. A handler can preserve an interrupted subroutine's link while returning to the interrupted instruction stream.

## Why the return address differs

```mermaid
flowchart TD
    forced["Normal INT executes"] --> next["Save PC plus one"]
    queue["Timer or device queues an interrupt"] --> boundary{"Eligible boundary?"}
    boundary -->|No| pending["Leave request queued"]
    pending --> boundary
    boundary -->|Yes| current["Save current PC"]
    current --> control["Enter Control at the vector"]
    next --> control
    control --> restore["Control INT restores saved state"]
    restore --> resume["Run one Normal instruction before dispatch"]
```

`INT` takes two main ticks in either mode. A forced interrupt is an instruction. Its successor must run on return. A queued interrupt is considered **before** the next instruction starts. Saving PC + 1 in that case would skip the instruction waiting at the boundary. [MiscInstructions.ForceInterrupt](../src/MixLib/Instruction/MiscInstructions.cs) records completion without a further PC increment.

[Mix.DispatchPendingInterrupt](../src/MixLib/Mix.cs) requires Normal mode, an eligible status (Idle, Running or Stepping), no remaining instruction ticks and no pending move. The last condition matters because a [move](InstructionExecution.md) can have no base ticks left while still copying. Return sets a one-boundary deferral even if the queue is empty. A newly arriving request must still allow the resumed instruction to run. Dispatch takes one request in queue order. A breakpoint at the vector can stop execution before its first tick is charged.

## The timer experiment

Set word −10 to 1 in Control mode and run a sufficiently long Normal program. The countdown decrements at the next multiple of 1,000 main ticks since machine reset. Setting the word halfway through an interval does not buy another full interval. A transition from 1 to 0 queues the interrupt. A counter starting at zero decrements to −1 without queuing one.

The dispatch check precedes the decrement, so even an eligible machine will only pick up that request on a later tick. Resetting the displayed tick count leaves the interval intact. Machine reset restarts the interval and clears the queue. Module-only ticks do not drive the timer. For device completion, the deciding factor is the mode in which the operation **started**.

[InterruptTimingTests](../tests/MixLib.Tests/Execution/InterruptTimingTests.cs) exercises countdown phase, partial instructions, return and deferral. [RegistersTests](../tests/MixLib.Tests/RegistersTests.cs) covers the register representation.
