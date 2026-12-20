# Following an instruction through the machine

[Architecture](Architecture.md) · [Assembler](Assembler.md) · [Interrupts](Interrupts.md)

A MIX instruction occupies one word. Does one press of **Tick** execute it? Try this program in MixEmul. Load it and use **Step** once to set rI1. Then use **Tick** five times. Watch locations 100 through 102 and the first index register together.

```text
        ORIG    0
START   ENT1    100
        MOVE    1,1(2)
        HLT
        ORIG    100
        CON     0
        CON     42
        CON     73
        END     START
```

## Read the word at address 1

In the notation of TAOCP, volume 1, §1.3.1, the instruction gives an address, index, field and operation. Here the sign is positive and the five bytes are **0 1 1 2 7**. The first two bytes encode 1. The next 1 selects rI1, so the effective source address is 1 + 100 = 101. The destination comes from rI1 itself. Opcode 7 makes the field a count of two words. Interpreting 2 as a byte range here would change the operation entirely.

[InstructionSet](../src/MixLib/InstructionSet.cs) supplies the common vocabulary for assembly and execution. Follow the registration of `MOVE` to find its default field, base cost, validator and execution method. One opcode can name several operations. For example, opcode 5 with field 2 selects `HLT` and with field 9 selects the [interrupt extension](Interrupts.md) `INT`. A fixed field match takes priority over a general definition. Decode the live word even when a source listing is available. The program can change that word.

```mermaid
flowchart TD
    tick["Main tick"] --> pending{"MOVE in progress?"}
    pending -->|Yes| saved["Reuse decoded instruction"]
    pending -->|No| decode["Decode and validate memory word"]
    saved --> cost["Charge a tick"]
    decode --> cost
    cost --> ready{"Budget exhausted?"}
    ready -->|No| wait["Wait for another tick"]
    ready -->|Yes| run["Execute instruction method"]
    run -->|Pending| wait
    run -->|Sequential| next["Count completion and advance PC"]
    run -->|Control transfer| jump["Count completion and keep target PC"]
```

This shows the successful main-machine path after interrupt dispatch. For faults, inspect the run status. For execution in module memory, follow the [extension call walkthrough](FloatingPoint.md#the-call-phase-by-phase).

## What the five ticks buy

Count from the end of `ENT1`. The table shows state **after** each tick.

| Tick | PC | rI1 | Word 100 | Word 101 | Work done |
|---:|---:|---:|---:|---:|---|
| 0 | 1 | 100 | 0 | 42 | Ready to fetch |
| 1 | 1 | 100 | 0 | 42 | Remember source, destination and count |
| 2 | 1 | 100 | 42 | 42 | Copy 101 to 100 |
| 3 | 1 | 101 | 42 | 42 | Advance rI1 and reduce the count |
| 4 | 1 | 101 | 42 | 73 | Copy 102 to 101 |
| 5 | 2 | 102 | 42 | 73 | Advance rI1 and finish |

[Mix.Tick](../src/MixLib/Mix.cs) charges the base cost of one tick each time this instruction is dispatched. [MiscInstructions.Move](../src/MixLib/Instruction/MiscInstructions.cs) keeps a `MoveStatus` between calls. It resolves the starting addresses once, increments its internal addresses on a copy and updates the visible register on the next tick. That gives the MIX cost of 1 + 2F ticks, including one tick for F = 0. With zero words there is no address lookup in the move routine.

**Try reversing the overlap.** Replace the instruction with `MOVE 99(2)` and put 42 at address 99 and zero at 101. The first copy changes 100. The second reads that new value from 100 and writes it to 101. The machine retains the instruction even if the transfer overwrites its opcode, but reads each source word when it is needed.

## When has an instruction finished?

[ModuleBase.ExecuteInstruction](../src/MixLib/Modules/ModuleBase.cs) interprets the execution method's Boolean result as permission to advance the PC. A false result needs more context. A pending transfer still has work to do. A jump has already supplied the next PC and sets `CompletedWithoutAdvance`. Even a jump to itself can complete. Comparing two PC values would miss it.

With profiling enabled, check the counters on word 1. After tick 4 it has accumulated four ticks and zero completions. After tick 5 it has five ticks and one completion. **Step** from the start of the move reaches that same boundary in one request. A [queued interrupt](Interrupts.md) waits through both halves of every copy.

A failed transfer can leave a visible prefix. Set rI1 to 3999 and use `MOVE 101(2)`. The copy to 3999 succeeds, rI1 advances to 4000, and tick 4 reports the invalid destination. The PC still points to the move. Redirecting execution discards the pending addresses.

[MoveExecutionTests](../tests/MixLib.Tests/Execution/MoveExecutionTests.cs) checks these intermediate states, overlap and partial failure. [InstructionSetTests](../tests/MixLib.Tests/InstructionSetTests.cs) is the place to check decoding independently of timing.
