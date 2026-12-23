# Recording MIX execution

Design for 0.7.0.0 · [Inspecting a trace](TraceInspection.md) · [Current architecture](Architecture.md)

The debugger answers “How did MIX arrive here?” While the user inspects an earlier value of rA, the actual register retains its present value. Returning to MIX drops the inspection view. There is no operation to install a recording in MIX, replay an instruction on the processor or resume execution from the cursor.

## Implementation

[TraceRecorder](../src/MixLib/Tracing/TraceRecorder.cs) observes execution on the thread advancing MIX. [TraceHistory](../src/MixLib/Tracing/TraceHistory.cs) keeps a rolling queue of blocks. Each block starts with a checkpoint of both address spaces and retains at most 2,048 observations. The budget limits estimated storage for the recording, including the working word map, checkpoints, changes and device observations. It does not cap the process working set or temporary allocations made while inspecting a recording.

At a stopped-machine handoff, the [inspection window](../src/MixEmul/MixForm.Trace.cs) opens a reader. Nearby seeks apply word changes in either direction. A distant seek starts with the destination block's checkpoint. The reader owns the memory and registers bound to the historical controls. Only breakpoint choices for the same program carry back to the live debugger.

## Ownership

```mermaid
flowchart LR
    Machine["Live MIX"] -->|Observations| Recorder["Trace recorder"]
    Recorder -->|Complete entries| Store["Trace in memory"]
    Store --> Reader["Trace reader"]
    Reader --> View["Read-only historical view"]
    View --> Editors["Existing panels"]
    Machine -->|Live view| Editors
```

- **MixLib** owns the optional recorder, its storage and the reader. A synchronous machine and a worker-driven machine use the same observation points. MIX works without a recorder. A reader needs no reference to a running machine.
- **MixEmul** owns recording policy, the inspection cursor, navigation and presentation. The cursor selects an entry in one recording. It has no authority to alter the PC. Breakpoints are current debugger settings.
- **The host** retains ownership of threads, queues, callbacks, streams, file coordination and watchers. No trace record retains a mutable word, instruction instance, control, device, transfer buffer or delegate.

The invariant is equal emulated results given the same starting conditions and ordered external inputs. In particular, recording cannot add MIX ticks, suppress a fault, change the next interrupt, force a device flush or cause a second read of a device file. Wall-clock cost and the time a human or external process intervenes can vary. Test equivalent input schedules.

## What to retain

A checkpoint is sufficient to display a past instant. It cannot restart a machine. In particular, displaying a busy printer requires its recorded status and progress, without a runnable transfer object.

| Subject | Recorded values and identity |
|---|---|
| Processor | rA, rX, rI1 through rI6, rJ, CI, OV, both PCs where applicable, mode, displayed tick count and status at the observation point |
| Memory | Separate main and module address spaces. Use signed physical addresses for main memory, including negative Control locations. Normal and Control views can refer to the same word. Preserve sign independently of magnitude, even at zero. |
| Execution | Address space, instruction address and actual instruction word, occurrence number, phase and outcome. Record the original decoded word of a pending MOVE even if a copy overwrites it. |
| Module | Associate each module occurrence with its caller. Include entry, protected operands when supplied, return and cancellation. The visible registers belong to the machine's shared bank at that instant. |
| Interrupts | Observed requests and dispatches, type, device if applicable, saved return address and mode transition. Distinguish timer phase from elapsed ticks. Record acceptance in execution order without consuming the queue. |
| Devices | Unit, operation, progress, busy state, memory address, observed transfer, completion or failure. Attribute a memory change to the actual writer. |
| Instrumentation | Profiling enabled flag, changes in execution and tick counts, explicit resets, diagnostics and stop reason. Use recorded counts even if the current preference differs. |
| Program context | Stable copy of applicable mnemonic and encoding metadata, symbols, source associations and memory bounds. Store once per recording where constant. Preserve later changes to annotations separately. |

Raw word values can use 30 magnitude bits and one sign bit. Index registers need their original width. Preserve the distinction between an unallocated address and a stored zero wherever navigation or annotations expose it. Keep profiling separate from word values so a loop incrementing its execution count never appears to write its own code.

## Observing the existing machine

[Mix.Tick](../src/MixLib/Mix.cs), [ModuleBase.ExecuteInstruction](../src/MixLib/Modules/ModuleBase.cs) and [ExtensionCall](../src/MixLib/Instruction/ExtensionCall.cs) expose different facts. A capture restricted to the UI callback would miss most of a detached run. A capture restricted to the clock increment would miss the module.

| Observation point | Responsibility |
|---|---|
| Before and after a processor advance | Establish the previous and resulting values. Close the entry on early return, including invalid instructions and breakpoint stops. Retain the completed prefix of a failed operation. |
| Decode, completion and transfer of control | Assign a fresh occurrence on actual instruction start. Mark explicit completion, retry, abandonment or fault. A jump to its own address still completes. A waiting I/O instruction can make multiple attempts. |
| Interrupt dispatch | Record the change into Control mode before the handler's first instruction. Dispatch may reach a breakpoint before the clock advances. |
| Module entry, module execution and return | Record the caller and module addresses independently. A caller's last charged tick can also execute a module instruction. EXIT returns before its placeholder word executes. |
| Device progress | Device work precedes the processor operation on a main tick. Keep ordered changes if both write one address. Devices can finish after HLT. |
| Loader | GO calls PrepareLoader, which advances time outside Tick. Observe loader activity explicitly, including card transfers and final PC and rJ setup. |
| Presentation | Record faults and breakpoint status before [RefreshMachineView](../src/MixEmul/MixForm.cs) calls NeutralizeStatus. Reading a trace never invokes that method. |

Use an increasing sequence number within a recording. The same displayed tick count can occur many times. A reset of the displayed counter can even lower it. Neither the clock nor a PC uniquely identifies an entry.

### Capturing changes without taking over execution

Start with a compact copy of the visible registers and scalar status at each boundary. For memory, maintain a debugger-owned previous value per observed location. A notification from [Word](../src/MixLib/Type/Word.cs) reports a change after the write. Reading the live word at that point cannot recover its old value. Obtain the old value from the debugger's copy and update the copy after recording the change.

Audit [Memory](../src/MixLib/Memory.cs) and [virtual words](../src/MixLib/Type/VirtualMemoryFullWord.cs) for allocation, removal, direct writes through retained references and annotation updates. Observe real storage once, including newly allocated words. Do not materialize empty words while taking a checkpoint. Word notifications alone miss profiling, indicators, removals and writes of the same value. Use explicit observations for these. Group byte and sign assignments belonging to one logical write. Preserve separate logical writes in order, even when their net effect is zero. A write of the same bits is a transfer but no value change.

For a prototype, compare the reconstructed result after every advance against an independent full read of the small test machine. This provides a check on the coverage of the optimized recorder. Full scans on the execution path are a test technique only.

## Recording lifetime

Recording is opt-in. The initial setting is off. Keep one in-memory trace per machine. Let the user set a memory limit in Preferences. Begin with a rolling store that favors recent execution. When full, evict the oldest complete block only after its successor has a readable checkpoint. Reserve space for that transition, or advance the oldest checkpoint by applying the outgoing changes to a private copy. Report truncation and the retained sequence range. Never renumber retained entries.

| Live action | Trace consequence |
|---|---|
| Enable recording while stopped | Arm the next execution. No entry until execution is accepted. |
| Continue a paused, unchanged recording | Append to the same trace, including when alternating Tick, Step and Run. Stopping, viewing and returning do not split it. |
| Commit an edit affecting machine state, reset ticks or counters, change profiling collection or device inputs | Seal the existing trace. Keep it inspectable. Do not mix the intervention into earlier execution. |
| Successful program load, Reset or successful module reload | Seal the trace and keep its program context. A failed operation that left MIX unchanged requires no split. A Reset that cleared MIX counts as a change even if reassembly failed. |
| Next accepted Tick, Step, Run or GO after a change | If enabled, start a new trace from the edited state. GO starts a fresh recording before loader preparation. Take the baseline after pending edits are settled. Do not discard the old trace for a cancelled command, failed preflight or rejected scheduling request. |
| Disable recording | Seal and retain the trace. Unrecorded execution can never be appended to it. Re-enabling starts a new recording on the next accepted advance. |
| Scroll, search, set a breakpoint or change a display format | No split. These actions change the debugger view. |
| Clear trace or dispose of the machine | Release retained data, including transferred words. Nothing is written to disk by the debugger. |

Latch a changed-state flag at the actual edit or command commit, including edits that cancel a pending call. Invalidation by a known external device change is conservative. Do not poll files to detect changes. On starting a fresh recording retain the old one until admission succeeds, then release it before allocating the new recording within the budget. A failure during capture leaves an explicit unavailable or incomplete indication. Record a partial start if recording begins inside a multi-tick instruction.

## Units of navigation

Record every Tick, including a tick with no visible value change. One outer Tick may include several ordered observations. Keep the boundaries of that call as well as dispatch, instruction start and completion, module activity, device transfers and exceptional stops within it. A position consists of recording identity, sequence and, where needed, event ordinal. Mark extra observations as such to avoid charging extra time. Loader advances outside Tick get their own ordered positions.

Use parent occurrence identifiers for extensions. Distinguish the caller's completion from the internal instruction that branched to EXIT. At an interrupt preserve the pre-handler position even if the same Tick begins executing the handler. For a transfer record the word at the point it crosses the interface, including direction, unit, block offset, original address where present and sign when transferred. Distinguish padding beyond memory from an actual memory read. Text output may omit signs. Do not retain or reconstruct a historical device file. Device progress, transfer data and completion are observations of [MixDevice](../src/MixLib/Device/MixDevice.cs), never a reason to perform additional I/O.

### Supplying the per-tick device overview

Keep an ordered list of I/O actions for each recorded advance, separate from the resulting device status. [Devices.Tick](../src/MixLib/Devices.cs) visits multiple units before the processor runs. A unit can finish a transfer, queue an interrupt and accept a new command in one tick. Comparing busy flags before and after the tick would miss all three actions.

Record accepted IN, OUT and IOC commands, significant phase changes, individual transfers, completion, failure and interrupt requests with a unit identifier and ordinal. Keep the command's origin and operation identifier so a transfer can be associated with the instruction or loader request that started it. Record the block length alongside the offset. Distinguish a failed attempt or busy retry from an accepted command. A countdown alone updates progress without generating a transfer. For a transfer without a valid memory address, describe padding or a skipped destination and omit the address link.

The [historical Devices panel](TraceInspection.md#io-during-the-selected-tick) derives its highlights, summary and details from the same observation list. Preserve this list when making its tick the first retained checkpoint or mark the activity unavailable. Never infer events from a clock value, a final buffer or the state of a live device.

## Storage, publication and failure

1. At a safe boundary capture the initial display values, including the program context. Give each recording a distinct identity. Never interpret old words using a newly loaded instruction set.
2. Collect changes synchronously on the thread already doing the work. [ExecutionRunner](../src/MixLib/ExecutionRunner.cs) owns the running path. A single Tick and GO preparation can originate on the UI thread. Transfer recorder ownership at the existing scheduling and acknowledgement boundaries. A callback from another thread must not append to an open entry. Observe its effect when accepted by the machine.
3. Store entries in ordered blocks. Begin each block with an independently readable checkpoint. Store old and new values for the changed fields, plus ordered events. A reader can walk adjacent entries in either direction or start at the closest preceding checkpoint for a distant seek. Apply changes in reverse order when moving backwards. Only the reader's private buffer changes.
4. Publish a complete prefix, including the last partial block when paused. Stop and seal only at a coherent boundary. Inspect a stable prefix with execution excluded. A reader can reuse scratch space, but no materialized view may change under a panel while it is displayed.
5. Budget for checkpoints, entry payloads, strings, indexes and reconstruction space. Release references when evicting or discarding a recording. Treat missing earlier context as unknown. Do not invent an instruction start, a writer or a count at a truncated boundary.
6. If the budget cannot hold even a checkpoint and one entry, decline recording with an explanation. On recorder failure keep the last consistent prefix, detach the recorder and report the gap outside the machine log. Never replace an execution error with a recorder error or wait for the UI from a write notification.

Start with linear searches inside retained blocks. Add per-block indexes for changed addresses, register masks and executed addresses only if measurements justify them. Make the checkpoint interval a measured implementation parameter. With 7,999 main words, a packed four-byte word array alone takes 31,996 bytes. A checkpoint also needs module data, indicators, profiling and metadata. No compression ratio or duration is guaranteed.

## Evidence required before integration

| Experiment | Passing result |
|---|---|
| Run identical inputs with recording off and on | Equal memory including signed zero, register bits, PC, mode, timers, tick and profile counts, interrupt order, diagnostics, stop reasons, transferred bytes and final device files. Check each observation boundary as well as termination. |
| Inspect repeatedly, return, then continue | No execution, register writes, PC redirection, file reads for replay, file publication, interrupt consumption or status acknowledgement during inspection. Continuing gives the same result as an uninterrupted control run. |
| Reconstruct in both directions and seek from checkpoints | Same displayed values as direct observations at every retained position, including two writers to one address, zero-to-negative-zero, profiling alone and an overwritten MOVE opcode. |
| Exercise scheduling | Tick, Step, ordinary Run, detached Run, stop immediately after scheduling, halt with pending I/O and close during execution. No duplicated entries, lock inversion or lost final transition. |
| Inspect I/O in both directions | Concurrent card input and printer output, identical-value writes, CPU overwrite, busy countdown, completion and restart, failed transfer and a module-only advance. Verify order, transferred bytes, status and markers after stepping, seeking and eviction. No live device call is made by the panel. |
| Exercise transitions | Self-jump, blocked I/O retry, partial MOVE fault, interrupt with a handler breakpoint, Control caller, FSQRT at entry and return, module fault, GO and a displayed clock reset. |
| Stress storage | Tiny capacity, long loop, outsize transfer, interrupted checkpoint and recording failure. No dangling change chain or misleading history before the oldest readable point. |
| Measure host cost | Compare uninstrumented, disabled and enabled Release builds on the same register, memory, extension and I/O workloads with profiling both ways. Report throughput, allocated bytes per advance, retained bytes, seek latency and UI stop latency. Avoid per-tick allocations when disabled. |

Use [the existing test suites](../tests/README.md) for machine and Windows control coverage. A useful first experiment is the five-tick MOVE in the [inspection walkthrough](TraceInspection.md). Follow it with a failing copy and an extension call. This tests the observation boundary before committing to a storage optimization.

Trace files, program branching, restored machine snapshots and changes to the execution model are outside this design.
