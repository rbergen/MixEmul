# From OUT to a printer record

[Architecture](Architecture.md) · [Interrupts](Interrupts.md) · [GUI coordination](Gui.md)

A MIX program can do useful work while a device is busy. The interesting question for a programmer is when it is safe to reuse the buffer. Try this program with a fresh printer file and cleared memory. Unit 18 writes to the configured printer file, so keep any output you need separately.

```text
        ORIG    100
START   OUT     LINE(18)
        ENTA    7
WAIT    JBUS    WAIT(18)
        HLT
        ORIG    200
LINE    ALF     "HELLO"
        ORIG    224
        END     START
```

Step over `OUT` and inspect the printer status. The PC is already 101. Step again and rA becomes 7. While the printer is busy, the jump at 102 goes back to itself. Once ready, the PC advances to 103. Expect a line containing `HELLO`. The printer reads **24 words**, 200 through 223. The example initializes only the first one. `ORIG 224` moves the location counter and does not erase any old contents.

## Two things progress on the same clock

```mermaid
sequenceDiagram
    participant CPU as Main machine
    participant RAM as Memory
    participant PRN as Printer 18
    participant File as Device file
    CPU->>PRN: OUT supplies memory and address 200
    Note over PRN: Initialization delay
    CPU->>CPU: ENTA and busy loop
    PRN->>RAM: Read words 200 to 223
    RAM-->>PRN: One word per tick
    PRN->>File: Open stream and write text
    PRN->>File: Close stream
    Note over PRN: Ready
    CPU->>CPU: JBUS falls through
```

The independent progress described by the MIX I/O instructions in TAOCP, volume 1, §1.3.1 is simulated here by advancing [Devices](../src/MixLib/Devices.cs) on the main clock. The diagram groups repeated ticks. With the [default device settings](../src/MixLib/Device/Settings/DeviceSettings.cs), initialization alone takes 50 ticks. Each main tick advances devices before executing the CPU operation due on that tick. A single worker can therefore model overlap. Even after `HLT`, the machine can keep ticking until busy devices finish.

[IOInstructions](../src/MixLib/Instruction/IOInstructions.cs) interprets the field as a unit number, resolves the indexed address and checks the direction. Trying to read from the printer reports an error. When a transfer is blocked, the instruction can be retried at the same PC. `JBUS` and `JRED` test the selected unit's busy state. A file-backed unit can also be blocked by another unit using its file.

[PrinterDevice.UpdateSettings](../src/MixLib/Device/PrinterDevice.cs) builds a sequence of steps. [MixDevice.Tick](../src/MixLib/Device/MixDevice.cs) creates an instance when a step first runs. The instance holds progress for this transfer. A completed step can supply data to the next one.

| Stage | What changes | Consequence |
|---|---|---|
| Initialize | Configured delay elapses | An accepted request can still be waiting to read memory |
| Read memory | One word per tick contributes five bytes, ignoring signs | Rewriting a later word too soon can change the printed line |
| Open and write | [TextWriteStep](../src/MixLib/Device/Step/TextWriteStep.cs) translates bytes, trims trailing zero bytes and writes a line ending | A 120-character record can occupy fewer characters on disk |
| Close | The stream is released before idle is published | The next operation can use the unit |

On an error, the device skips the remaining steps and runs failure cleanup. A completion callback can still run. Inspect the log before interpreting readiness as success. MixEmul supplies that callback for I/O initiated in Control mode. The callback queues a [device interrupt](Interrupts.md) after the unit becomes idle. The Normal-mode example polls instead. This distinction comes from the interrupt extension in TAOCP, volume 1, §1.4.4, exercise 18.

## Editing the same file from Windows

There are three different moments to investigate if an editor shows unexpected output.

1. **Transfer.** [FileBasedDevice](../src/MixLib/Device/FileBasedDevice.cs) coordinates access among units. The path chosen for a transfer and the active unit matter even if the editor is closed.
2. **Notification.** [DeviceFileMonitor](../src/MixEmul/Components/DeviceFileMonitor.cs) starts a timer on change. Repeated notifications keep the first deadline. Pending edits or a temporary pause defer reload while the watcher keeps listening. A watcher error triggers reattachment and reconciliation. After an initial failure and five unsuccessful retries the monitor warns that the display may be stale.
3. **Publication.** An editor save stages a complete file in the destination directory. [FileReplacement.WriteDevice](../src/MixLib/IO/FileReplacement.cs) uses a create-only move for a new file. For an existing file it checks identity, rejects linked destinations that replacement would break, and asks the filesystem to retain the displaced file during replacement. This path is separate from the printer's stream writes.

An external writer can still replace a path during publication. The identity of the displaced file is checked before backup deletion. If the log says the edit was published, inspect the named backup and destination before retrying. If replacement could not be confirmed, check both locations, especially on remote storage. A watcher notification alone cannot determine which version should win.

For tests, separate instruction behavior in [IOInstructionTests](../tests/MixLib.Tests/Execution/IOInstructionTests.cs), file conflicts in [DeviceFilePublicationTests](../tests/MixLib.Tests/DeviceFilePublicationTests.cs) and refresh behavior in [DeviceFileMonitorTests](../tests/MixEmul.Tests/DeviceFileMonitorTests.cs).
