# How MixEmul runs a program

**Implementation guide · MixEmul 0.7.0.0**

What happens between opening a MIXAL file and seeing the first instruction change a register? Follow that path through the three projects below. Then [step inside a floating-point instruction](FloatingPoint.md) to see how the same assembler, memory editor and instruction decoder serve two different programs.

This guide describes the Windows application and its shipped MIXAL programs. The [user manual](MixEmul%20Documentation%200.7.0.0.pdf) describes the controls. The implementation choices documented here belong to MixEmul. In particular, its way of implementing floating-point operations is not a requirement on other MIX machines.

## Choose a walkthrough

Each guide starts with a program you can load in MixEmul. For a first visit, follow a word from assembly through execution. For a debugging session, start with the question closest to what you see.

| Question | Guide |
|---|---|
| Why does a literal stored after the program contain the address of an earlier instruction? | [Assembler and symbol allocation](Assembler.md) |
| Why has a word changed while the index register still has its old value? | [Instruction execution and profiling](InstructionExecution.md) |
| How can the same instruction enter and leave Control mode? | [Interrupts and the saved machine state](Interrupts.md) |
| When can a program safely reuse its printer buffer? | [Device operations and file editing](Devices.md) |
| Why does the main clock stand still while MIXAL arithmetic runs? | [Extension module](ExtensionContract.md) |
| What does MixEmul keep when several states share one tick count? | [Recording MIX execution](Tracing.md) |
| Which instruction last changed this word? | [Inspecting a trace](TraceInspection.md) |
| Why are the editors still locked after a stop request? | [GUI and worker coordination](Gui.md) |

References to TAOCP use Donald E. Knuth, *The Art of Computer Programming*, volume 1, *Fundamental Algorithms*, third edition. Sections 1.3.1 and 1.3.2 introduce MIX and MIXAL. The interrupt facility is a proposed extension in exercise 1.4.4-18.

## Where the responsibilities lie

```mermaid
flowchart TD
    gui["MixEmul<br/>WinForms / MixGui<br/>Source, diagnostics and<br/>execution controls"]
    asm["MixAssembler<br/>Translates MIXAL into<br/>instructions and<br/>loader directives"]
    lib["MixLib<br/>Runs the machine"]
    main["Mix<br/>Main memory,<br/>clock and devices"]
    ext["ExtensionModule<br/>Own memory and PC"]
    regs["Shared registers"]

    gui --> asm
    gui --> lib
    asm --> lib
    lib --- main
    lib --- ext
    main --- regs
    ext --- regs
```

Both arrows into MixLib are project references. MixLib has no reference back to either caller. `Mix` and `ExtensionModule` both derive from `ModuleBase` and use the same instruction machinery. The extension module has no worker of its own. Each machine uses its own `Mix.ExtensionModule` for all selected extensions.

| If you are investigating… | Start here | What to follow |
|---|---|---|
| A source line that assembles incorrectly | [Parser](../src/MixAssembler/Parser.cs) and [Assembler](../src/MixAssembler/Assembler.cs) | Location counter, symbol resolution, generated words, findings |
| A word that decodes incorrectly | [InstructionSet](../src/MixLib/InstructionSet.cs) | Mnemonic, opcode, fixed field, validation and execution delegate |
| A correct word that executes incorrectly | [ModuleBase](../src/MixLib/Modules/ModuleBase.cs) and [Mix](../src/MixLib/Mix.cs) | Active memory view, decoded instance, ticks and next PC |
| A value that looks wrong on screen | [MixForm](../src/MixEmul/MixForm.cs) and [ProgramCounterView](../src/MixEmul/ProgramCounterView.cs) | Selected editor, underlying word, pending edit and visible address |
| A stop, delayed refresh or shutdown | [ExecutionController](../src/MixEmul/ExecutionController.cs) and [ExecutionRunner](../src/MixLib/ExecutionRunner.cs) | Who requested work, who still owns it and who acknowledges completion |
| An arithmetic result produced in Module mode | [Extension calling convention](ExtensionContract.md) | Caller operands, MIXAL entry point, phase and return values |

## 1. Construct the machine

[Program](../src/MixEmul/Program.cs) starts the WinForms message loop. The order of operations in the `MixForm` constructor matters.

1. Resolve the settings directory, load and normalize [Configuration](../src/MixEmul/Settings/Configuration.cs), then initialize [RuntimeSettings](../src/MixEmul/Settings/RuntimeSettings.cs). Devices and controls consult settings during construction. The module takes its memory size at construction, which explains the restart requirement in Preferences.
2. [InstructionSettings](../src/MixEmul/Settings/InstructionSettings.cs) reads [instructions.json](InstructionExtensions.md#configuring-instructions-with-json), constructs a machine with that vocabulary and loads [extensions.mixal](../src/MixEmul/extensions.mixal). A failed configuration or module load leaves a standard machine with the module disabled. Connect the resulting machine to the editors, execution controller, log and device windows. The GUI uses one active machine. [Reload and Reset](InstructionExtensions.md#load-and-reload-behavior) reuse the startup JSON selection and reassemble the module. Only Reset discards the previous image if the load fails. Each machine owns its instruction set, registers and pending operations. Several settings, including execution profiling, are process-wide.
3. Load [control.mixal](../src/MixEmul/control.mixal) into the main machine if present. [ProgramLoader](../src/MixEmul/ProgramLoader.cs) checks a relative path in the working directory before falling back to the application directory. When an edited module seems to be ignored, check which copy was loaded.

The programs have different relationships to the machine. Control code uses the **main** PC and can access negative addresses. Extension code uses a **second** PC and a separate address space. Switching the selected memory tab changes what you inspect. It does not transfer execution.

## 2. Assemble, inspect and load

The New and Open options in the File menu share the Enter program window. New starts with a blank editor. Open assembles the selected file and shows the listing. The Save button is enabled whenever the source differs from the original or last saved version, including unfinished drafts. The save dialog defaults to the last opened or saved file.

The dialog uses `ProgramLoader.ReadProgram` to read the file and `ProgramLoader.AssembleSource` to assemble the draft with the active instruction set. The assembler can return useful information even when it cannot supply an executable program.

| Stage | What it produces | Why it matters |
|---|---|---|
| Parse | Source records and preliminary instructions, locations, symbols and findings | Forward references need a later resolution step. Generated words for literals and implicit variables also need addresses. |
| Create instances | Machine instructions and loader directives at the recorded locations | The second pass restores each instruction’s location counter. An expression involving `*` must use the location of that instruction. |
| Present | [AssemblyResult](../src/MixAssembler/AssemblyResult.cs) | On errors, findings and preliminary instructions remain available to the source window. `Instances` and `Symbols` are null. |
| Load | A validated set of writes and an optional entry point | Loading changes a particular machine or module. Assembling alone leaves the running program intact. |

`Parser.AppendGeneratedWords` allocates in symbol-table order. Literals carry a sign and magnitude, while implicit variables start at zero. `ParsedSourceLine.Format` supplies the listing attached to an instruction. The text next to a memory word records its origin. After a store or an edit, the **current word** determines execution, even if the source text still describes the old value.

Typing, pasting, cutting or deleting in the listing switches to the original MIXAL source and applies the edit there. The preview maps both ends of a selection through the original field positions and transfers the scroll position. This preserves spacing and case even when the listing aligns fields or capitalizes mnemonics. Edit also opens the draft and prioritizes a selected finding. The editor uses the assembler’s field scanner for syntax highlighting. After half a second without typing, it assembles the draft to refresh errors and warnings. Selecting a finding locates the text using the original field positions. The automatic check leaves the caret, undo history and machine state alone.

Both dialogs use [SourcePreview](../src/MixEmul/Components/SourcePreview.cs) to transfer selections and scroll positions between the listing and the draft. MIXAL needs a column mapping in each direction because the listing aligns fields. [SyntaxEditor](../src/MixEmul/Components/SyntaxEditor.cs) schedules validation after a pause in typing. [RichEditFormatting](../src/MixEmul/Components/RichEditFormatting.cs) applies colors and diagnostic underlines without changing the selection or recording formatting in the undo history.

[SourceDocument](../src/MixEmul/SourceDocument.cs) retains the original bytes, encoding and line ending. Saving back to the same file checks those bytes under a read lock before publication. Importing JSON changes the draft while the local configuration remains the save destination. If the editor started from the bundled defaults, saving requires the local file to still be absent.

Confirm updates the listing and enables Load and Export on success. If the source differs from the loaded or last saved version, MixEmul offers to save it. Choosing Yes opens the same file dialog as Save. Canceling the file dialog returns to editing. Choosing No leaves the parsed program available to load or export without saving.

When the user chooses Load, `ModuleBase.LoadInstructionInstances` collects writes and checks the address layout. A rejected layout leaves the previous program in place. Instruction validation findings during loading can be warnings. The decoder validates the actual word again at execution time.

On acceptance, the loader clears pending instruction state, prepares memory, resets profiling counts, writes words and source annotations, and applies the entry point when present. Main memory loses its old source annotations but retains words outside the writes. The extension module loader clears its program view. **Load and Reset have different effects.** A main program can be loaded without replacing the control program or reassembling the extension routines.

The Go button follows a different path. `Mix.PrepareLoader` initiates input from the card reader, advances the machine while the device is busy and prepares execution at address zero. This path starts from cards, not an `AssemblyResult`.

## 3. Execute a word

A MIX word has a sign and five six-bit bytes. The [word implementation](../src/MixLib/Type/Word.cs) keeps sign and magnitude distinct. A conversion to a signed host integer cannot distinguish the two representations of zero. When tracing a malfunction, examine the sign and individual bytes as well as the decimal value.

The main machine stores words at −3999 through 3999. A [MemoryView](../src/MixLib/Type/MemoryView.cs) constrains ordinary accesses to 0 through 3999 in Normal mode and exposes the negative range in Control mode. During an extension call, the main view keeps the caller’s bounds so a call from a negative address remains fetchable.

[Memory](../src/MixLib/Memory.cs) keeps stable references to addresses and stores word contents separately. An editor or a pending operation can keep an address reference and still observe later changes there. For an independent value, check whether the calling code actually copied the word.

### One instruction can span several calls to Tick

1. At an eligible instruction boundary, `Mix.Tick` checks for a queued interrupt. It then advances main time outside Module mode, including device progress.
2. `ModuleBase.DecodeInstruction` uses the opcode and field to select a definition. A fixed field takes precedence over a more general definition for the same opcode. For example, opcode 1 with field 6 selects `FADD`. The instruction instance supplies the address, index and field for validation and execution.
3. The machine charges the instruction’s tick budget. When the budget reaches zero, the execution delegate can finish, jump, fault or leave work pending. A partially executed `MOVE` retains its decoded instruction even if the transfer overwrites its own word.
4. `ModuleBase.ExecuteInstruction` advances the PC on ordinary completion. A completed jump can instead supply its own next PC. `CompletedWithoutAdvance` distinguishes such completion, including a jump to itself, from an unfinished operation. This distinction also controls profiling and when a step ends.

With profiling enabled, elapsed instruction ticks and completed executions are separate counters attached to memory words. A breakpoint or a fault can leave timing information without a completed execution. After `HLT`, the machine can still need ticks to finish busy devices before returning to idle.

### Interrupts and time

The timer at −10 decrements every 1,000 main ticks and queues a timer interrupt when it reaches zero. Resetting the displayed tick counter leaves this cadence intact. Queued interrupts wait for an eligible Normal-mode boundary with no remaining instruction ticks or pending move. They cannot interrupt an extension call halfway through its MIXAL routine.

[InterruptHandler](../src/MixLib/Interrupts/InterruptHandler.cs) saves the registers and return address at −9 through −1 and enters Control mode. The timer vector is −11, forced interrupt −12 and device vector −20 minus the device ID. A forced interrupt from Normal mode saves the following PC. A queued interrupt saves the PC at the boundary. `INT` in Control mode restores the saved state, resumes at the address magnitude in Normal mode and protects the first resumed instruction from queued dispatch.

## 4. Coordinate the worker and the windows

`ExecutionController` answers a UI question, “May the user start or edit now?” The machine’s `RunStatus` answers an execution question, “What just happened in MIX?” These can differ while a stop request is in flight.

| User action | Path through the application |
|---|---|
| Tick | The controller checks that it can start and saves pending device edits. It calls `Mix.Tick` on the UI thread, then the form refreshes. |
| Step | The controller schedules the worker. `Mix.ExecuteStep` calls `Tick` until the instruction completes or execution stops. An ordinary Step over an extended instruction can therefore execute many module instructions. |
| Run | The worker can execute a batch before reporting `StepPerformed`. In attached mode the UI refresh duration influences the next batch. Detached execution can continue without periodic refreshes. |
| Stop | The controller stays busy until the worker acknowledges the stop. Inspect `StepPerformed` before deciding that it is safe to enable editing. |
| Close | [MixForm.handlers](../src/MixEmul/MixForm.handlers.cs) coordinates shutdown and awaits machine disposal. `ExecutionRunner` wakes a waiting worker and joins it unless disposal is running on that worker. |

The form marshals callbacks onto the UI thread. Log notifications prompt it to drain the machine’s queue. Step notifications refresh views and can schedule another run interval. For deterministic instruction tests, `Mix.CreateSynchronous()` omits the worker and `StepInstruction()` drives the same stepping loop on the caller’s thread.

[MemoryEditor](../src/MixEmul/Components/MemoryEditor.cs) presents a window onto logical addresses. Scrolling can bind the same row to another word. [MemoryWordEditor](../src/MixEmul/Components/MemoryWordEditor.cs) must keep a pending edit associated with its original word. [RegistersEditor](../src/MixEmul/Components/RegistersEditor.cs) displays the live register bank, including temporary module values. The main PC field and the two memory markers can legitimately point to different locations.

## 5. Follow a device operation

The [device classes](../src/MixLib/Device) model the state of a unit. Timed [device steps](../src/MixLib/Device/Step) advance with the machine clock. A device can be busy while the CPU executes other instructions. A Windows file notification, by contrast, arrives independently of simulated time.

For a file-backed device, distinguish three things when debugging a discrepancy.

- **Device state.** The current position, busy state and transfer belong to the machine. Start with [FileBasedDevice](../src/MixLib/Device/FileBasedDevice.cs).
- **Editor state.** The binary and text editors can hold unsaved changes. [DeviceFileMonitor](../src/MixEmul/Components/DeviceFileMonitor.cs) coalesces notifications, defers reloads during edits and retries failed refreshes. A failed pre-execution save prevents execution from starting.
- **File state.** Inspect [DeviceFileSnapshot](../src/MixEmul/Utils/DeviceFileSnapshot.cs), [DeviceFileIdentity](../src/MixLib/Device/DeviceFileIdentity.cs) and [FileReplacement](../src/MixLib/IO/FileReplacement.cs) when paths alias or another writer has replaced the file. A watcher notification alone cannot establish that it is safe to overwrite the file.

## 6. Choose a test boundary

| Question | Existing examples |
|---|---|
| Can an invalid listing still explain the error? | [AssemblyResultTests](../tests/MixAssembler.Tests/AssemblyResultTests.cs) |
| What survives a failed load or a pending interrupt? | [ProgramLoadTests](../tests/MixLib.Tests/Execution/ProgramLoadTests.cs), [InterruptTimingTests](../tests/MixLib.Tests/Execution/InterruptTimingTests.cs) |
| When can a user edit again? | [ExecutionControllerTests](../tests/MixEmul.Tests/ExecutionControllerTests.cs), [EditorLifecycleTests](../tests/MixEmul.Tests/EditorLifecycleTests.cs) |
| What happens when a file changes? | [DeviceFileMonitorTests](../tests/MixEmul.Tests/DeviceFileMonitorTests.cs), [DeviceFilePublicationTests](../tests/MixLib.Tests/DeviceFilePublicationTests.cs) |
| What crosses the boundary between the two programs? | [ExtensionExecutionTests](../tests/MixAssembler.Tests/ExtensionExecutionTests.cs) and the [floating-point walkthrough](FloatingPoint.md) |

Use the [test guide](../tests/README.md) for running the suites. The companion walkthrough uses the shipped MIXAL code so you can also follow the arithmetic without a C# debugger.
