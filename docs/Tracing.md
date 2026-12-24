# Recording MIX execution

[Architecture](Architecture.md) · [Inspecting a trace](TraceInspection.md) · [Instruction execution](InstructionExecution.md)

Consider the two-word MOVE in the [execution walkthrough](InstructionExecution.md). At the end of the instruction, rI1 is 102. When the first word reached address 100, rI1 was still 100. A record of completed instructions alone would lose that distinction.

MixEmul observes the same mutable MIX that runs with tracing disabled. Inspection reconstructs the values needed by the editors in separate memory and registers. It never restores an earlier machine, reissues an OUT or resumes execution from a recorded PC.

```mermaid
flowchart LR
    M["Live MIX"] -->|Observations| R["TraceRecorder"]
    R -->|Append| H["TraceHistory"]
    H -->|Open while stopped| V["TraceReader"]
    V --> E["Historical editors"]
    M --> L["Live editors"]
```

## From a Tick to a recorded state

1. [Mix.Tick](../src/MixLib/Mix.cs) calls the same TickCore in both cases. When recording, [TraceRecorder](../src/MixLib/Tracing/TraceRecorder.cs) brackets it with Begin and End. The thread advancing MIX owns the recording during this interval. A single Tick and the execution worker use the same path.
2. Begin captures an initial state for a new history. It observes changes in the two memories and associates each address with its memory. Main word 100 and module word 100 can therefore change independently.
3. Start records the instruction word and address before execution can overwrite either operand or instruction. The occurrence distinguishes repeated executions at the same PC. On entry into the [extension module](ExtensionContract.md), the recorder keeps the caller and any supplied operand while it follows individual module instructions.
4. An interrupt or a device action can cause an intermediate capture. Each capture compares the affected cells with the recorder’s working copy, appends the changes, actions and messages, and clears the pending collections. End also records advances in which no word changed. A fault is itself inspectable.

[TraceEntry](../src/MixLib/Tracing/TraceEntry.cs) separates three quantities that are easy to confuse.

| Field | What advances it | Where it matters |
|---|---|---|
| Sequence | Each appended state, including the initial state | Ordering, adjacent State buttons and the first retained entry |
| Advance | A call beginning a recorded operation | Grouping the I/O actions observed so far in that operation |
| Ticks | The live MIX clock | The tick editor and the displayed count |

For example, MIX can enter Module mode, execute several instructions and return with the same clock reading. Conversely, one advance can produce several states as [devices](Devices.md) finish work before the processor executes. EndOfTick and StepBoundary mark navigation targets explicitly. Subtracting clock readings cannot recover either set of targets.

## What survives a change of program?

A history keeps the instruction set, module bounds and value symbols for the program it describes. Signed magnitudes preserve the distinction between +0 and −0, including in the symbol list. A TraceCell includes the word, source line and profiling counters. A change to a counter alone updates the display without making the word a match for a value search.

| While MIX is stopped | Effect on the recording |
|---|---|
| Inspect and return without editing | The next advance can append to the same history. |
| Edit a word, register or symbol, or change effective device timing or paths | The earlier recording remains inspectable. The next recorded advance starts a fresh history. |
| Reset, replace the program or replace the module | Seal the previous history and mark the program as different. Historical breakpoints cannot carry over to the replacement. |
| Disable recording or change the memory limit | Seal the recording. The new limit applies when the next history is created. |
| Clear the trace | Drop the recording. The enabled setting is independent. |

Seal detaches observers. The Changed check also compares the clock, both PCs, mode, profiling setting and register values at the next Begin. A stopped processor need not still have the values shown in the last entry.

## How much history fits?

[TraceHistory](../src/MixLib/Tracing/TraceHistory.cs) accounts for the working map, symbols, checkpoints and entries against a budget in MiB. The default is 64 and the allowed range is 4 through 1,024. This estimate excludes the rest of the application and temporary reader storage. An I/O intensive run can retain fewer ticks than an arithmetic loop at the same limit.

Each block starts with a checkpoint of both address spaces **as of its first entry**. It contains at most 2,048 entries. Size checks can start a block earlier. When the total exceeds the budget, the queue drops whole blocks from the front. The next checkpoint allows inspection to start there without any discarded changes. A checkpoint that cannot fit even on its own stops recording and reports the error through the recorder.

A reader opens at the latest retained entry. For a nearby forward seek it applies the destination entries’ After values. Moving backwards applies the Before values of the entries being left. For a distant seek it loads the destination block’s checkpoint, then applies changes starting with the second entry in that block. Missing cells revert to unallocated memory. Finally the reader copies the destination register values. No instruction executes during a seek.

## Checking a change to the recorder

Run [TraceTests](../tests/MixLib.Tests/Execution/TraceTests.cs) for individual boundaries and [TraceEquivalenceTests](../tests/MixEmul.Tests/TraceEquivalenceTests.cs) for the effect on complete programs. The latter runs primes.mixal with and without tracing, inspects both ends of a repeatedly trimmed recording and compares printer output, messages, memory and registers. It also follows the supplied floating-point and bitwise routines through caller restoration. Compare runs with the same external input schedule. A human keypress or file change made after a fixed interval of wall-clock time may reach a slower recorded run at a different MIX tick.
