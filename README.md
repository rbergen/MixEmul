# ![MixEmul](http://rbergen.home.xs4all.nl/mixemullogo.jpg) &nbsp;&nbsp;MixEmul

[![.NET Desktop CI](https://github.com/rbergen/MixEmul/actions/workflows/dotnet-desktop.yml/badge.svg)](https://github.com/rbergen/MixEmul/actions/workflows/dotnet-desktop.yml)

## What is it?

MixEmul is an emulator for the MIX computer that is described in The Art of Computer Programming (TAOCP) series of books by D.E. Knuth. MIX is a hypothetical, non-existent computer with features similar to those of real computers of the 1960s. It ‑ or more accurately, its assembly language MIXAL ‑ is used as the foundation for the text of the books.
MixEmul completely emulates the entire MIX instruction set. With that I mean that MixEmul not only performs the actions that an instruction should ‑ like multiplying when it encounters a MUL instruction ‑, but it does it in the way MIX would. For example, the time unit ("tick") counts that are included in TAOCP Volume 1 are implemented as well. Also, as TAOCP specifies, I/O operations are performed in the background.

Speaking of I/O, all 21 MIX I/O devices (tapes, disks, card reader, card punch, printer, teletype and papertape) are implemented in MixEmul.

MixEmul lets you edit the contents of MIX's registers and memory before, during and after program execution using a number of editor types and review device status in a single glance. It includes a breakpoint feature and allows programs to be run in the background. It includes the GO button functionality, supports interrupts and instruction extensions written in MIXAL, performs execution profiling and it’s even mildly configurable.

Oh, I'd almost forget, it incorporates a MIXAL assembler too. You can start a program of your own or open an existing MIXAL file using the New and Open options in the File menu. The editor checks your work as you type. The Confirm button assembles the program and the Load button puts it in memory.

In a few words: MixEmul contains all the features that I think I need to be able to better absorb the contents of the TAOCP books.

## Can I get it?

Well, obviously the answer is yes; you're looking at its sources as we speak. However, getting it to run doesn't even require you to build it yourself. The latest binary version I have seen working myself can be downloaded from [the releases page](https://github.com/rbergen/MixEmul/releases).

## What's with all the security warnings?

For incomprehensible reasons, MIX enthusiasts are not as common as you or I would like. This means that MixEmul is not downloaded as often as, for instance, Google Chrome. Furthermore, I loved writing MixEmul and I love maintaining it, but out of principle I refuse to cash out for things like code signing certificates. This means that on an average computer, your browser, your OS and probably your virus scanner will all object to downloading and running MixEmul.
I'm afraid you'll just have to trust me when I say that MixEmul was not written to cause you or your computer any harm. Over the years, I have spent quite a few hours figuring out first how to improve MixEmul and then how to code those improvements; causing trouble is never an improvement in my book.

So again, trust me when I say that MixEmul is safe. Or don't trust me, and miss out on what I still consider to be the best MIX emulator available. :)

## How does it work?

Start with the [0.7.0.0 user manual](docs/MixEmul%20Documentation%200.7.0.0.pdf). Chapter 3 covers writing and debugging MIXAL source. Chapter 6 walks you through adding, testing and debugging a `MAX` instruction and explains how to implement bitwise operations with and without `[NAND]`. If you are upgrading, read the [release notes](docs/Changes.txt) before replacing any module files.

Follow a program from MIXAL source to execution in the [architecture guide](docs/Architecture.md). Its [worked examples](docs/Architecture.md#choose-a-walkthrough) cover assembly, instruction timing, interrupts, devices and GUI synchronization. To see MIXAL implement floating-point arithmetic, [step through an addition](docs/FloatingPoint.md).

Use the Instruction extensions option in the Tools menu to [configure the instruction set](docs/InstructionExtensions.md#configuring-instructions-with-json). The supplied JSON enables the seven floating-point instructions. You can enable `AND`, `OR` and `XOR` individually. To try the supplied [square-root example](docs/ExtensionContract.md#fsqrt-in-mixal), enable ‘Process instruction comments’ and click Reload. JSON changes take effect after restart. To develop an instruction without restarting, [declare it in a module comment](docs/InstructionExtensions.md#try-the-comment-workflow) and reload the module.

To find out which instruction changed a word, select Enable tracing from the Tools menu before running the program. Once MIX has stopped, press Inspect. The [MOVE walkthrough](docs/TraceInspection.md) shows how to find the change and examine the preceding state.

## Can I support the author?

Yes. You can support me through [PayPal](https://www.paypal.me/rutgervanbergen).

_- Rutger van Bergen - [github.com/rbergen](https://github.com/rbergen)_
