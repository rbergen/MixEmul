# How the GUI follows a running machine

[Architecture](Architecture.md) · [Instruction execution](InstructionExecution.md) · [Devices](Devices.md)

Why does the editor sometimes stay locked after the machine has stopped executing? A MIX instruction finishes on the execution worker. The Windows form still has to receive that result and display it before it can accept another edit. This chapter covers the WinForms implementation. The timing rules for the emulated machine are independent of screen refresh.

## A small experiment with a breakpoint

```text
        ORIG    100
START   ENTA    0
AGAIN   INCA    1
        STA     COUNT
        JMP     AGAIN
COUNT   CON     0
        END     START
```

Load the program and set a breakpoint at 102 before pressing Run. This loop has no halt. At the first stop rA is 1 and `COUNT` at 104 is still zero. The marker identifies the store that is about to execute. Press Step and compare the two views. The PC now points to the jump at 103 and the word at 104 contains 1. Run again to see rA reach 2 while the stored count is still 1.

Scroll away from 102 and return. The breakpoint belongs to the address, even when a different row displays it. Clear the breakpoint and run briefly, then press **Stop**. Where the loop stops determines whether the two values match. A difference of one can reflect a perfectly consistent display.

## Which component decides what happens next?

```mermaid
sequenceDiagram
    participant UI as MixForm
    participant C as ExecutionController
    participant W as ExecutionRunner
    UI->>C: Run
    C->>UI: Save pending device edits
    UI-->>C: Saved
    C->>W: StartRun via Mix
    W->>W: Execute a batch
    W->>UI: StepPerformed via Mix
    UI->>C: Invoke on UI thread
    C->>UI: Refresh machine view
    alt Still running
        C->>W: ContinueRun via Mix
    else Stopped or finished
        C-->>UI: Idle and ready for edits
    end
```

[ExecutionController](../src/MixEmul/ExecutionController.cs) lives on the UI thread. Its state describes an outstanding user request. [Mix](../src/MixLib/Mix.cs) exposes the machine's run status, which can already report a breakpoint or error while the controller is busy. Keep these questions separate when changing an enabled or read-only condition.

| Action | Work before execution | Who performs the work |
|---|---|---|
| Tick | Check idle and save device edits | UI thread calls `Mix.Tick` directly |
| Step | Same checks, then mark Stepping | Worker calls `ExecuteStep` |
| Run | Same checks, then mark Running | Worker executes a batch and reports back |
| Go | Same checks, then prepare the card loader | UI prepares the loader before scheduling Run |
| Stop | Mark a busy controller Stopping | Worker acknowledges the request through the outstanding callback |

A rejected save stops the request before even the card loader can change memory. A second Stop while stopping is harmless. A stop can arrive between scheduling work and starting it. [ExecutionRunner](../src/MixLib/ExecutionRunner.cs) still acknowledges that request even if it executes no instruction.

In attached mode the controller measures the time spent refreshing and passes it to `ContinueRun`. The worker checks elapsed wall time between steps. Detached mode allows the loop to continue past that time budget. These durations affect how often the user sees the machine. They do not determine the MIX tick cost of `INCA`.

## Following the callback back to the screen

[MixForm.handlers](../src/MixEmul/MixForm.handlers.cs) uses `Invoke` when a worker raises `StepPerformed`. The worker waits while the UI processes the callback. Log notifications have a different job. They prompt the form to drain queued log entries. A new log line alone does not unlock the editors.

[RefreshMachineView](../src/MixEmul/MixForm.cs) updates the main PC and module marker, shows ticks and status, then calls `NeutralizeStatus`. It updates registers, memory and device controls before repainting. This order matters when investigating a fleeting error or breakpoint. Inspect the status before neutralization. The controller decides whether to schedule more work after refresh.

| When investigating… | Follow the state through… |
|---|---|
| A PC that changes during refresh | [ProgramCounterView](../src/MixEmul/ProgramCounterView.cs) guards against value-change events when setting bounds. Selecting a module address updates the module PC. Redirecting the main PC can abandon an [extension call](FloatingPoint.md#pausing-abandonment-and-reset) and require a full refresh. |
| A breakpoint that appears on another row | [MemoryEditor](../src/MixEmul/Components/MemoryEditor.cs) manages breakpoints and navigation history. Check the bound address after scrolling, along with the viewport restored by history. |
| A stale mnemonic after a byte edit | [MemoryWordEditor](../src/MixEmul/Components/MemoryWordEditor.cs) refreshes the instruction display after a word edit and the word display after an instruction edit, then reports the change. |
| A register that shows the wrong phase of a call | [RegistersEditor](../src/MixEmul/Components/RegistersEditor.cs) presents the shared register bank. Check which program is executing and whether the caller has been restored. |

## Inspecting a stopped machine

The [inspection controls](TraceInspection.md#entering-and-leaving-inspection) use the same idle check as the execution controls. A stop request alone does not give the reader exclusive access to a recording. Once the worker has acknowledged the stop, the form can open the [history](Tracing.md) and display private copies of memory and registers. Returning to emulation disposes those controls. It does not resume the worker.

## Settings and lifetime

[RuntimeSettings](../src/MixEmul/Settings/RuntimeSettings.cs) applies normalized settings before controls and devices are constructed. Changing display options can change whether profiling is collected independently of whether it is shown. Updating preferences refreshes device settings and paths. The extension module reads `ExtensionMemoryWordCount` at construction. Changes take effect on restart. Older configurations retain their memory size on upgrade. An explicit setting in the new format takes precedence, including `null` for the default. When testing a directory change, check a relative device filename and an absolute override separately.

Closing the form first cancels the immediate close and asks the device editor to save. A failed save keeps the application open. Once shutdown starts, the form disables interaction and tries to persist preferences. A configuration save failure produces a warning. The form yields and awaits machine disposal off the UI thread so outstanding synchronous callbacks can return. Blocking the UI while joining a worker that is waiting for `Invoke` would deadlock. The form also disposes the teletype and device editor it owns.

Start with [ExecutionControllerTests](../tests/MixEmul.Tests/ExecutionControllerTests.cs) for the stop and restart sequence, [MemoryNavigationTests](../tests/MixEmul.Tests/MemoryNavigationTests.cs) for address changes, and [MixFormLifecycleTests](../tests/MixEmul.Tests/MixFormLifecycleTests.cs) for shutdown. To reproduce a device edit conflict, follow the [file monitoring and publication path](Devices.md#editing-the-same-file-from-windows).
