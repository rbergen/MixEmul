# Which instruction words can an extension claim?

**Encoding rules · MixEmul 0.7.0.0**

The counts below use the original 0.6.0.0 audit at `f4f21d0`. The default 0.7.0.0 selection preserves those main-machine encodings.

[Extension design](InstructionExtensions.md) · [Calling convention](ExtensionContract.md) · [Current execution](InstructionExecution.md)

Every one of the 64 opcodes already has a meaning in MixEmul. An extension needs a particular combination of opcode C and field F. For example, **(5,8)** is free in the default configuration and encodes `FSQRT` when the supplied declaration is active. **(0,1)** already executes `NOP`, even though most listings spell it with the default field. The latter is unavailable.

## The complete space

This audit uses a positive word with address zero and index zero. Both C and F are six-bit bytes. The classification describes the instruction word before execution. Memory bounds, unit capabilities, installed module code and the values in registers do not decide ownership of an encoding.

| Class | Count | What the current machine does | Registration rule |
|---|---:|---|---|
| P | 1,177 | Decodes and passes instance validation | Protect even if a particular call would fault |
| X | 1,811 | Decodes to a general operation but fails field validation | Preserve the validation error and reject the claim |
| U | 1,108 | No definition matches | Candidate subject to reservations |
| Total | 4,096 | 64 × 64 | One decision per pair |

There are **158 distinct mnemonics** among P. A mnemonic count cannot measure available space. The same instruction can accept many fields. Conversely, a field can change the operation completely.

### Map by opcode

All numbers are decimal. Ranges include both ends. Each row partitions all 64 fields for **each** opcode listed. The last three columns count pairs across the entire row. A dash means the empty set.

| C | Family | P fields | X fields | U fields | P | X | U |
|---|---|---|---|---|---:|---:|---:|
| 0 | NOP | 0–63 | — | — | 64 | 0 | 0 |
| 1–4 | Arithmetic | W | XW | — | 88 | 168 | 0 |
| 5 | NUM, CHAR, HLT, FLOT, FIX, INT | 0–2, 6–7, 9 | — | 3–5, 8, 10–63 | 6 | 0 | 58 |
| 6 | Shifts and rotations | 0–7 | — | 8–63 | 8 | 0 | 56 |
| 7 | MOVE | 0–63 | — | — | 64 | 0 | 0 |
| 8–15 | Loads | W | XW | — | 176 | 336 | 0 |
| 16–23 | Negative loads | W | XW | — | 176 | 336 | 0 |
| 24–33 | Stores including STJ and STZ | W | XW | — | 220 | 420 | 0 |
| 34–38 | Device operations and tests | 0–20 | 21–63 | — | 105 | 215 | 0 |
| 39 | Jumps and indicator tests | 0–9 | — | 10–63 | 10 | 0 | 54 |
| 40, 47 | A and X jumps | 0–7 | — | 8–63 | 16 | 0 | 112 |
| 41–46 | Index register jumps | 0–5 | — | 6–63 | 36 | 0 | 348 |
| 48–55 | Address transfers | 0–3 | — | 4–63 | 32 | 0 | 480 |
| 56–63 | Comparisons | W | XW | — | 176 | 336 | 0 |

- **W** = 0–6, 9–13, 18–21, 27–29, 36–37, 45.
- **XW** = 7–8, 14–17, 22–26, 30–35, 38–44, 46–63.

For example, (47,7) is `JXO`, while (46,7) is unmatched. (7,63) moves 63 words. (34,21) selects `JBUS` and fails unit validation. (8,7) selects `LDA` and fails the field check. These last two cases are invisible to a search for null decoder results.

## Why field 6 needs special care

TAOCP, volume 1, third edition, §1.3.1 describes byte fields using F = 8L + R. The ordinary combinations 0 ≤ L ≤ R ≤ 5 give 21 fields, including sign alone. MixEmul's [FieldSpec](../src/MixLib/Type/FieldSpec.cs) also accepts (0:6). That makes **22** accepted fields on each of 38 opcodes.

[InstructionSet.FindInstruction](../src/MixLib/InstructionSet.cs) gives an exact match priority over the general definition. At F = 6, opcodes 1, 2, 3, 4 and 56 choose `FADD`, `FSUB`, `FMUL`, `FDIV` and `FCMP` respectively. The other 33 still select the general instruction and pass validation. For instance, (8,6) remains `LDA`. This is a compatibility finding about MixEmul. It does not imply a sixth data byte in a MIX word.

The remaining two floating-point operations occupy (5,6) and (5,7). Also protect the interrupt extension (5,9) from TAOCP §1.4.4, exercise 18, the binary shifts at (6,6–7) and the parity jumps at (40,6–7) and (47,6–7). A catalogue limited to the introductory instruction list would miss these.

## From classification to admission

Standard instructions are always present. All ten predefined extensions have fixed identities and require explicit selection. Only the seven floating-point operations appear in the baseline P count. The other three move from U to P when selected.

| Name | C,F | Selection |
|---|---|---|
| `FADD`, `FSUB`, `FMUL`, `FDIV` | 1–4 respectively, F = 6 | Select independently by bare mnemonic |
| `FLOT`, `FIX` | 5,6 and 5,7 | Select independently by bare mnemonic |
| `FCMP` | 56,6 | Select independently by bare mnemonic |
| `AND` | 5,3 | Select independently by bare mnemonic |
| `OR` | 5,4 | Select independently by bare mnemonic |
| `XOR` | 5,5 | Select independently by bare mnemonic |

Reserve both names and pairs. Knuth assigns `XOR` (5,5) in volume 1, §2.5, exercise 28. The choices for `AND` and `OR` follow a historical interpreter convention, documented in the [comparative opcode table](https://esolangs.org/wiki/MIX_%28Knuth%29). They are MixEmul policy, not assignments attributed here to Knuth. All three routines ship in `extensions.mixal` as of 0.7.0.0. The default JSON selects none of them. The custom `FSQRT` declaration uses (5,8) only when activated. The [arithmetic](ExtensionContract.md#bitwise-operations-in-plain-mixal) and [NAND](ExtensionContract.md#bitwise-operations-with-nand) implementations use identical main-machine encodings.

### Omission means absence

Install a fixed-field definition only when selected. With `FADD` omitted, `FADD 100` is an unknown operation. Decode (1,6) exactly as if that mnemonic had never existed. Ordinary lookup finds the general definition for `ADD` and the existing field validator accepts 6. There is no inactive entry, special error, disabled placeholder or interception of raw words. The catalogue is consulted when building the instruction set, never as a second decoder.

| Omitted name | C,F | Ordinary decoder result with that definition absent |
|---|---|---|
| FADD | 1,6 | ADD with field 6 |
| FSUB | 2,6 | SUB with field 6 |
| FMUL | 3,6 | MUL with field 6 |
| FDIV | 4,6 | DIV with field 6 |
| FCMP | 56,6 | CMPA with field 6 |
| FLOT | 5,6 | No match |
| FIX | 5,7 | No match |
| AND | 5,3 | No match |
| OR | 5,4 | No match |
| XOR | 5,5 | No match |

Under this rule, omitting all ten leaves **151 mnemonics and 1,175 accepted pairs** before custom definitions. Relative to the shipped baseline, only the conversion pairs lose their match. Five pairs change which operation owns them. With all ten selected, there are **161 mnemonics and 1,180 accepted pairs**. Each selected bitwise operation adds one mnemonic and one pair. This is why a change to the selected set can alter the meaning of an already assembled program even when every word still validates.

Reserving the three bitwise pairs for predefined use reduces the baseline's 1,108 U pairs to **1,105**. Count custom candidates against the baseline so an omitted conversion never gets reassigned by accident. Registration checks these reservations even for omitted instructions.

MixEmul accepts **only U pairs after reservations**. This conserves the diagnostic meaning of a malformed field or unit number. It also avoids silently turning a bad `OUT` into an arithmetic instruction. This policy is deliberately stricter than the collision test. The 1,596 XW pairs and 215 invalid unit selections retain their existing diagnostics. A pair in a jump opcode family conveys no permission to change the caller's PC.

```mermaid
flowchart TD
    defn["Candidate mnemonic and pair"] --> name{"Name conflicts?"}
    name -->|Yes| reject["Report conflict at source"]
    name -->|No| pair{"Protected or already claimed?"}
    pair -->|Yes| reject
    pair -->|No| match{"Base decoder result"}
    match -->|Accepted| reject
    match -->|Invalid operand| hold["Keep existing diagnostic"]
    match -->|No match| accept["Bind exact pair and mnemonic together"]
```

Check names independently of pairs. For example, `ADD` at (5,8) collides by name, and `ROOT` at (5,2) collides with `HLT` by encoding. Protect assembler directives such as `ORIG`, `CON` and `END` too. The [parser](../src/MixAssembler/Parser.cs) can consume a directive before looking up an operation. Reject out-of-range numbers before converting to bytes. Never truncate or search for the next available pair.

### Source spelling and binary identity

The [assembler](../src/MixAssembler/Instruction/MixInstructionParameters.cs) decodes a completed word again. Today `ADD 100(6)` yields `FADD 100`. With that selection absent, the same source must remain `ADD` with field 6. The custom fixed-field `FSQRT` uses `FSQRT 0`, without an explicit field suffix. Resolve by the same definition in the listing, memory editor, execution engine and disassembler. Reassembling the displayed instruction must reproduce the same word, including negative zero.

## Decoding inside the extension module

The map above describes the **main** machine. The module has a separate instruction vocabulary derived from the same native definitions. Exclude device operations, `INT` and dispatch to any instruction extension. Add exactly one fixed-field computational primitive, `[NAND]`. The three bitwise entry labels are legal local jump targets. Executing a public `XOR` instruction inside the module is still forbidden.

The module encodes `[NAND]` as **(5,63)**. This pair has no match in the baseline and no general opcode-5 fallback. Store the address, index byte, fixed F and C in an ordinary signed MIX word. For example, `[NAND] 100,2` encodes as `+ 1 36 2 63 5`. The field selects the operation, so reject an explicit field suffix. `[NAND] [V]` uses the address assigned to the input slot.

| Same bytes in different places | Interpretation |
|---|---|
| Module source, listing, memory editor and execution | Decode as `[NAND] 100,2` and check the indexed address in module memory |
| Main source, listing, memory editor and execution | Use only the active main definitions. With no custom claim, (5,63) has no match |

A module-only pair takes **no slot** from the 1,105 main candidates. If a custom main instruction uses the same pair, it has no effect on the board. The machine cannot reach NAND by placing those bytes in main memory. The target memory selects the decoder, even when execution is paused and a different tab is visible. Neither the source spelling nor the last instruction executed can supply that context.

Before implementation, trace the implicit uses of `InstructionSet.Instance` through [word formatting](../src/MixLib/Type/MemoryFullWord.cs), [virtual words](../src/MixLib/Type/VirtualMemoryFullWord.cs), [instruction editing](../src/MixEmul/Components/InstructionInstanceTextBox.cs) and [execution](../src/MixLib/Modules/ModuleBase.cs). Test both views of the same bytes, assembly round trips, a self-modified module word, invalid index 7 and an out-of-range effective address. Reject `[NAND]` in main, control and interactive main assembly even when comment discovery is enabled. Reject attempts to register the bracketed mnemonic in either definition source.

## Reproducing the audit

The following read-only check ran against the Release assemblies. This pseudocode describes the enumeration using the default instruction set.

```text
for C in 0..63
    for F in 0..63
        word = positive full word with bytes (0, 0, 0, F, C)
        instance = InstructionSet.Instance.Decode(word)
        if instance is null              classify U
        else if instance.Validate() != null classify X
        else                             classify P and record mnemonic
```

Compare each P decision with the field sets above, then count X and U separately. A separate model filtered the current definitions for all 128 subsets of the seven floating-point operations and applied exact-match-first lookup to each affected pair. It confirmed the five fallbacks and two unmatched cases. This models omission without changing the shipped decoder.

The audit checked every accepted pair against an independent range predicate and grouped the decoder results by their 64-field patterns. It did not execute 4,096 instructions. For example, `IN` can pass unit validation and still fail at runtime because a printer has no input direction.

For regression coverage, see [InstructionSetTests](../tests/MixLib.Tests/InstructionSetTests.cs) and [OperandDiagnosticTests](../tests/MixAssembler.Tests/OperandDiagnosticTests.cs). Repeat the sweep with extensions enabled and disabled. All base words must retain their mnemonic, validation result and formatting. `EveryPredefinedSubsetSelectsOnlyTheRequestedDefinitions` checks the ten affected pairs for all 1,024 subsets, including the eight bitwise subsets for each floating-point selection. Only those ten and explicitly admitted pairs may change. Test invalid indexes separately, including index 7. A bad index never frees an otherwise valid pair. Verify that removing a definition restores its original decoder result.

### References

Use Knuth's *The Art of Computer Programming*, volume 1, §§1.3.1, 1.4.4 and 2.5, and volume 2, §§4.2.1 and 4.5.2 for the instruction families and exercises. The [comparative MIX opcode table](https://esolangs.org/wiki/MIX_%28Knuth%29) is a secondary cross-check for historical conventions. The numeric map above comes from this repository's [registrations](../src/MixLib/InstructionSet.cs), [field validator](../src/MixLib/Instruction/InstructionHelpers.cs) and [device validator](../src/MixLib/Instruction/IOInstructions.cs).
