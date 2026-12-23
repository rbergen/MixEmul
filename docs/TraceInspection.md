# Inspecting a trace

Proposed interaction for MixEmul 0.7.0.0 · [Recorder design](Tracing.md) · [Current GUI](Gui.md)

## Trying the debugger

With MIX stopped, choose Tools → Enable tracing. Tick, Step, Run or GO starts recording. Stop execution and choose Tools → Inspect trace. The Trace menu offers additional searches by instruction address, event type and device. Choose Return to MIX to leave inspection. Tools → Clear trace releases the recording.

Recording starts off each time MixEmul opens. Preferences saves the memory budget (64 MiB by default, adjustable from 4 to 1,024 MiB). When older entries have been discarded, the banner shows the retained range. A live edit leaves the previous recording available until recorded execution starts again.

## Finding the instruction that changed a word

Use the [MOVE example](InstructionExecution.md) with recording enabled. Execute ENT1 and MOVE. Word 100 now contains 42. Which instruction put it there, and what was in rI1 at the time?

1. With MIX stopped, select word 100 and choose **Inspect trace**. The regular window shows the latest recorded instant. Keep the memory selection, scroll position and selected representation.
2. Choose **Previous change** for that word. The cursor lands immediately after the copy. The change detail shows the writer (MOVE at main address 1), address 100 and the change from +0 to +42. The displayed rI1 is still 100.
3. Go back one tick. Word 100 is +0. Go forward twice. The copy reappears first, then rI1 advances to 101.
4. Choose **Return to MIX**. The actual rI1 is still 102, the PC is 2 and word 100 still contains 42. No part of the transfer ran twice.

The following positions are relative to the end of ENT1. A recorded position and the value of the elapsed tick counter are separate fields.

| Position | PC | rI1 | Word 100 | Word 101 | Event |
|---:|---:|---:|---:|---:|---|
| 0 | 1 | 100 | 0 | 42 | Before MOVE |
| 1 | 1 | 100 | 0 | 42 | Resolve source, destination and count |
| 2 | 1 | 100 | 42 | 42 | Copy 101 to 100 |
| 3 | 1 | 101 | 42 | 42 | Advance rI1 |
| 4 | 1 | 101 | 42 | 73 | Copy 102 to 101 |
| 5 | 2 | 102 | 42 | 73 | Complete MOVE |

## Entering and leaving inspection

```mermaid
stateDiagram-v2
    [*] --> Stopped
    Stopped --> Executing: Run or Step
    Executing --> Stopped: Worker acknowledged
    Stopped --> Inspecting: Inspect trace
    Inspecting --> Inspecting: Navigate recording
    Inspecting --> Stopped: Return to MIX
```

Recording and inspection are independent. Recording can accompany ordinary execution. Inspection requires a retained recording and an idle [execution controller](../src/MixEmul/ExecutionController.cs). A pending Stop, a detached run or an outstanding refresh callback prevents entry. Never stop MIX implicitly to open the inspector.

Use the same validation as moving focus out of an editor. If a pending machine edit cannot be resolved, leave focus there. Do not start a run, save a pending device file, issue GO or invoke a reset as a side effect of inspecting. Close or hide live auxiliary views safely, preserving drafts. If a view cannot be hidden safely, explain the pending action and stay live.

On entry, remember live tab, selections, focus, scroll positions, address history and display formats. Give inspection its own navigation history. Start at the most recent complete entry, even when it predates the live state. Stay in inspection at both ends of the recording. Only an explicit return switches back. Restore the live bindings and view preferences without applying a historical value to a live control. On application close use the normal live shutdown and draft handling.

## Commands and feedback

- Add **Enable tracing** and **Inspect trace** under Tools, alongside profiling. Recording starts off. Enable or disable it while stopped. Preferences controls the memory budget. A recording indicator shows whether tracing is armed, recording or stopped. If older entries have been discarded, show the earliest retained position.
- On entry replace the live execution toolbar with trace controls in the same location. Keep a persistent text banner and **Return to MIX** visible even at minimum window width. Use the existing control sizing, spacing and overflow behavior. Color reinforces the banner but carries no information on its own.
- The banner might read “Inspecting trace · Entry 417 of 692 · MIX stopped”. Show the actual retained range after truncation. Use stable sequence numbers. A second indication names the event and says when the live machine has changed since recording. Keep the historical MIX mode, PC, status and tick count visible separately.
- At the newest position, Forward is disabled. At the oldest retained position, Back is disabled. Distinguish “Start of recording” from “Earlier entries discarded”. A failed search leaves the cursor in place and reports “No earlier match in retained trace” or its forward equivalent.
- A committed live edit leaves the previous recording available until the next recorded execution begins. If the user inspects it after loading another program, label it as an earlier program and use its recorded symbols and instruction set. Keep breakpoint changes local to inspection when the program or module identity differs. Never transfer those breakpoints automatically to the new program.
- Replace live Actions with navigation commands for the duration of inspection. An execution shortcut must never reach live MIX during inspection. Return explicitly via the button or menu. Do not reuse Shift+F5 for reverse navigation in live mode, where it invokes GO.

### Navigation rules

| Command | Target |
|---|---|
| Previous or next Tick | The preceding or following recorded Tick boundary. An intervening event remains reachable through the event details. In the module the elapsed MIX counter may remain unchanged. |
| Previous or next Step | The preceding or following main instruction boundary, including Control instructions. From inside an occurrence, go to its start or end respectively. From a boundary, cross one occurrence. A completed extension call is one caller step. |
| Previous or next breakpoint | The nearest earlier or later instruction start matching the current breakpoint set in the corresponding address space. Skip the current position. Match the first tick of an occurrence, even for a self-jump. |
| Previous or next change | A change to the selected word, register or indicator. Land just after it, with old and new values and the writer visible. Skip profiling increments and writes of identical values. |
| Previous or next execution | The instruction start at the selected address in the selected memory, independent of whether the word was subsequently overwritten. |
| Previous or next event | Move between ordered observations, including interrupt entry, mode changes, extension instructions, device transfers, errors and stops. Allow filtering by kind and unit. |
| First or last | The oldest or newest retained position. Jumping to Last never returns to live MIX. |

Keep Tick and Step pairs, breakpoint navigation and Return to MIX readily accessible. Put searches on the selected item's context menu and less frequent commands in the menu or toolbar overflow. Stop a long search without moving the cursor. For incomplete occurrences, report the retained edge or fault instead of fabricating a completion. After HLT, device-only advances are reachable by Tick and event navigation.

## I/O during the selected tick

Keep the [Devices panel](../src/MixEmul/Components/DevicesControl.cs) in its usual place. A user following a card read should be able to watch the buffer fill one word at a time without opening a device window. Two questions matter here. Which units did something on this tick? Which were still busy when it ended?

- Keep each [indicator](../src/MixEmul/Components/DeviceStatusControl.cs) in its usual position with its unit number, short name and configured idle or busy color. The color describes the recorded status at the cursor. Outline the indicators of all units with activity during the selected tick. A printer that just finished has an outline and the idle color. A busy printer with no new action has the busy color alone.
- Add a short summary to the group caption, for example “Devices · 16 CRD → 1003 · 18 PRN finished”. Show the memory address on the memory side of the arrow. Use “1003 → 18 PRN” when a printer reads memory. Use plain words for other actions, such as “started input”, “rewound”, “finished” or “failed”. If space runs out, keep the full indicator grid and end the summary with “+2 more”. Count additional actions, including multiple actions by one unit. Never hide a failure in the overflow count.
- Replace Show Editor with **I/O details**. Expand a read-only list beneath the indicators using the space above Messages. Keep the list open as the user steps, allow vertical resizing and scroll within it when necessary. Show every action in recorded order. Double-clicking an indicator or selecting it with the keyboard focuses the corresponding row. Keep the other units visible. Provide the full description as a tooltip and accessible text, including busy or idle status. Remove the live Reset menu and device editor handlers during inspection.

For example, two devices can use the same tick to transfer different words. The following actions are illustrative.

| Unit | Action this tick | Memory | Progress | Transferred characters |
|---|---|---:|---|---|
| 16 CRD | Wrote to memory | 1003 | Word 4 of 16 | HELLO |
| 18 PRN | Read from memory | 2008 | Word 9 of 24 | WORLD |

Show the five recorded byte values alongside the character interpretation on selection, with a sign only if transferred. Selecting a memory address scrolls the historical Main panel to that word without moving the cursor or the PC. A later CPU write in the same tick can explain a difference between the transferred value and the displayed memory. Distinguish reading the printer buffer from actually printing a line. Enable previous and next I/O action for the selected unit.

Recompute the display on every cursor move, including backwards and after a Step or search. Show only the destination tick, never a sum of the ticks crossed. At an event within a tick show actions through that event and label the overview “So far this tick”. At an initial checkpoint with no preceding activity available show “No tick selected”. At an ordinary tick with no action show “No I/O this tick”. During a module-only advance show “Device clock unchanged” and clear the activity markers. A repeated tick counter value must never bring back an earlier transfer.

## Two checks on the interaction

**An extension.** Place a breakpoint on the FSQRT entry after recording the calculation. Search backwards from the caller's next instruction. The Extensions tab identifies the routine and the main marker stays at the caller. Tick through the routine without advancing the main clock. Step forward to the completed caller or back to the start of the call. Inspecting the recorded return never restores registers on live MIX.

**A printer transfer.** From a recorded OUT, navigate to the printer's next transfer. Show the unit, direction, effective buffer location, position in the block and the bytes actually transferred. If MIX later changed that location, the old transfer remains the same. Keep the device file editor and teletype input unavailable. Return to MIX to inspect today's file. Neither navigating nor returning issues a device command.

## Which controls read which data?

| Area | Behavior during inspection |
|---|---|
| Main and Extensions | Show the recorded words, appropriate mode and bounds, original instruction definitions and source associations. Identify the selected address space explicitly. Navigation, search, copying and representation changes are available. |
| Registers, indicators and PCs | Display recorded values. Show PC scrolls to the recorded address. Selecting a word cannot redirect the live PC. Display the module PC and main caller separately inside an extension. |
| Timing and profiling | Show the recorded tick count and recorded counters. Distinguish profiling disabled from a measured zero. Disable counter resets and collection changes. |
| Symbols | Navigate within the recorded program and selected memory. Disable editing. |
| Devices | Show [activity during the selected tick](#io-during-the-selected-tick) and recorded status. Never use a present-day file as evidence of its earlier contents. |
| Messages | Show recorded diagnostics through the cursor, with a retained-history indication if applicable. Keep the live log intact. A historical error must never open a live error dialog. |
| Breakpoints | Retain current debugger settings. Permit deliberate toggles for compatible program addresses, including after execution. They affect future live runs. Recorded breakpoint hits remain historical facts. |
| File, Actions and Tools | Disable every live mutation path, including keyboard shortcuts, context menus, drag and drop, loader, reset, execution, module reload, preferences affecting execution and live exports. Read-only navigation remains available. |

### Binding the existing editors

The [memory editor](../src/MixEmul/Components/MemoryEditor.cs) keeps references to addresses. Rebinding only visible text leaves searches and selection callbacks connected to live storage. Give the panels a common read-only source for display, search, decoding, markers, symbol lookup and profiling. The live source reads the existing machine. The trace source reads only the selected recording. Keep mutation commands in the live controller and check the mode at dispatch as well as when enabling controls.

During a view change, suppress events that would commit edits, move a PC, alter breakpoints or save configuration. Bind every panel to the same cursor version before rendering. Discard delayed results for an older cursor. Never call the live refresh routine on a trace view. A return from inspection must not clear a fault or acknowledge a breakpoint just because the user viewed it.
