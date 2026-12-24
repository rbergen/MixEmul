# Inspecting a trace

[Architecture](Architecture.md) · [Recording MIX execution](Tracing.md) · [GUI and worker coordination](Gui.md)

## Finding the instruction that changed a word

Load the [MOVE example](InstructionExecution.md). Select Tools → Enable tracing and press Step twice. At this point rI1 is 102. Was that the destination of the first word?

1. Press Inspect on the status bar. Choose Trace → Find. Select Change to a memory word, Main, address 100 and Backwards. Press Find.
2. The search stops **after** the change. Word 100 contains 42 and rI1 is still 100. The status identifies the change and its source.
3. Move back one State to see the old word. Move forward twice to see the copy and then the increment of rI1.
4. Press Emulate. The live PC is still 2 and rI1 is 102. The next Step executes HLT.

Positions below are relative to the completion of ENT1. The source in the linked example is indexed. Chapter 7 of the [manual](MixEmul%20Documentation%200.7.0.0.pdf) uses the equivalent absolute address 101.

| Position | PC | rI1 | Word 100 | Word 101 | Work completed |
|---:|---:|---:|---:|---:|---|
| 0 | 1 | 100 | 0 | 42 | ENT1 |
| 1 | 1 | 100 | 0 | 42 | Resolve the MOVE operands |
| 2 | 1 | 100 | 42 | 42 | Copy 101 to 100 |
| 3 | 1 | 101 | 42 | 42 | Increment rI1 |
| 4 | 1 | 101 | 42 | 73 | Copy 102 to 101 |
| 5 | 2 | 102 | 42 | 73 | Complete MOVE |

## Entering and leaving inspection

```mermaid
stateDiagram-v2
    [*] --> Stopped
    Stopped --> Executing: Run or Step
    Executing --> Stopped: Worker acknowledged
    Stopped --> Inspecting: Inspect retained trace
    Inspecting --> Inspecting: Seek
    Inspecting --> Stopped: Emulate
```

[MixForm](../src/MixEmul/MixForm.Trace.cs) keeps recording and inspection separate. Enabling tracing makes the status section visible. While the execution controller is busy a timer samples the latest tick every 125 ms. Inspect stays disabled, including during detached execution and while a stop is pending. A stopped user can still open an earlier recording through Tools → Inspect trace after disabling recording.

InspectTrace checks for a history, an idle controller and successful validation. Inspection opens a reader at the last retained state. It hides the live editors and places a second set of controls over them. Memory, registers, symbols, profiling and indexed address calculations use the reader. Keeping the editors separate also preserves live selections and navigation history. The device editor is hidden through its visibility property because its ordinary Hide method can save pending edits.

The title identifies a read-only trace and warns when live MIX has changed or another program has been loaded. The Trace menu replaces Actions. Emulate on the status bar and Trace → Emulate both close inspection. The form restores the live controls, device indicators, messages, status and focus. Breakpoints can carry over to the same program. A history marked DifferentProgram starts with cleared breakpoints and cannot copy them back.

## Finding a state

View → Find searches the contents of memory at the displayed state. Trace → Find opens [Find in trace](../src/MixEmul/Components/TraceSearchDialog.cs) to search the retained history. First and Last move to its endpoints. The four pairs of arrows on the toolbar remain independent of the search.

The dialog offers five searches. Memory changes and instruction executions require a memory and a valid address in that memory. Register changes include the comparison and overflow indicators. Event and I/O searches select a category or a device respectively. The dialog offers Extensions only if the recording contains module memory.

Pressing Enter during an address edit commits the value within the selected memory’s bounds. A subsequent Enter accepts Find. Execution matches the address of the instruction. For example, if Main word 1 holds STA 100, search for execution at 1 or a change at 100.

Find previous and Find next reuse the last confirmed criteria, including the address space, for the duration of this inspection. They are enabled when a search has been submitted and there is a retained state in the requested direction. The menu does not scan ahead for matches. An unsuccessful search leaves the cursor in place and reports the result on the status bar. Cancelling leaves those criteria intact. The address context menu starts a change or execution search directly. A search takes a copy of the criteria so that a later selection cannot change a scan already in progress.

## What does a search select?

[Trace navigation](../src/MixEmul/MixForm.TraceNavigation.cs) uses a position relative to the oldest retained entry. A clock value alone cannot identify a position. TickRange finds the first and last retained entries with that clock reading. Entering a count selects the last one. The status suffix in “Tick 4 (2/3)” identifies the second retained state at that count.

| Command | Destination |
|---|---|
| State | Adjacent entry, including intermediate observations within an advance |
| Tick | Entry marked EndOfTick, even if the clock reading is unchanged |
| Step | A StepBoundary, including completion of a step or a fault |
| Breakpoint | State immediately before an instruction starts at a currently marked address in either memory |
| Execution | State immediately before an instruction starts at the specified address in the selected tab |
| Change | State containing a changed signed word, register or indicator |
| Event | Entry matching the event filter |
| I/O action | Entry with an action for the selected unit or any unit |

An execution search needs the preceding entry. If trimming removed that entry the search skips the occurrence. A Change search checks the recorded values, so storing the same value again or updating a profiling counter alone does not match. Setting a breakpoint after the run is useful because the search checks recorded starts against the current marks.

All events accepts entries other than ordinary Tick entries, plus ticks carrying messages or device actions. The other filters select interrupts, module entry and execution and return, I/O actions, faults including failed device actions, or transitions between modes. The filter has no effect on State. Longer searches yield to the UI after batches of 4,096 entries. Moving elsewhere, closing inspection or choosing Stop search invalidates the outstanding search.

## I/O during the selected tick

Consider OUT 100(18) followed by HLT. When the printer reads word 100 the PC can already point at HLT. The Started at column identifies the OUT at address 0 if that command was recorded. A retry by another instruction has its own PC. An operation begun outside the recording can have an unknown origin.

[MixDevice](../src/MixLib/Device/MixDevice.cs) records commands, transfers, failures, completion and interrupt requests as they occur. A completion callback can start a new operation on the same unit, so the recorder preserves the completed operation’s identity across the callback.

[RenderDetails](../src/MixEmul/MixForm.TraceDevices.cs) walks back to the first retained entry of the selected advance and accumulates actions up to the cursor. Device indicators and the list replacing Messages therefore agree even halfway through an advance. A module advance with the same tick count does not repeat the preceding transfer. Selecting a device indicator preselects that unit for the next I/O search in the dialog. Activating a transfer with an address selects the corresponding main memory word.

Inspection reads the captured bytes and text. It never consults a device file to infer earlier contents. Returning to emulation leaves the output on disk untouched.

For regression coverage see [MixFormLifecycleTests](../tests/MixEmul.Tests/MixFormLifecycleTests.cs) and the [recorder tests](../tests/MixLib.Tests/Execution/TraceTests.cs).
