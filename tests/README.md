# MixEmul Test Suite

This directory contains the unit test projects for the MixEmul solution.

## Test Projects

### MixLib.Tests
Tests for the core MixLib library, including:

- **Type Tests** (`Type/`)
  - `MixByteTests.cs` - Tests for the 6-bit MixByte type (constructors, operators, conversions)
  - `FullWordTests.cs` - Tests for 5-byte FullWord type (value operations, sign handling, cloning)
  - `WordTests.cs` - Tests for Word base class (static methods, slicing, magnitude operations)
  - `FieldSpecTests.cs` - Tests for field specifications (bounds validation, byte indexing)
  - `ExtensionMethodsTests.cs` - Tests for extension methods (sign operations, comparison values)
  - `MixByteCollectionTests.cs` - Tests for MixByte collections (loading, cloning, enumeration)
  - `WordFieldTests.cs` - Tests for word field operations (loading, applying, comparing)
  - `IndexRegisterTests.cs` - Tests for 2-byte index registers with padding
  - `AddressRegisterTests.cs` - Tests for 2-byte address registers
  - `FullWordRegisterTests.cs` - Tests for 5-byte registers

- **Core Component Tests**
  - `MemoryTests.cs` - Tests for Memory class (indexing, bounds checking, storage)
  - `RegistersTests.cs` - Tests for Registers collection (initialization, indexing, addressing)

- **Instruction Tests** (`Instruction/`)
  - `InstructionHelpersTests.cs` - Tests for instruction utility methods

- **Misc Tests** (`Misc/`)
  - `ValidationErrorTests.cs` - Tests for validation error messages and formatting

- Execution, interrupts, device transfers and emulator lifetime

### MixAssembler.Tests
Tests for the MixAssembler library, including:

- **Finding Tests** (`Finding/`)
  - `AssemblyFindingTests.cs` - Tests for assembly errors and warnings (severity, location tracking, message formatting)

- **Value Tests** (`Value/`)
  - `NumberValueTests.cs` - Tests for numeric literal parsing and value operations

- Program and interactive assembly, diagnostics and bundled MIXAL programs

### MixEmul.Tests

These tests exercise Windows Forms controls on dedicated STA threads without showing windows. They cover teletype output from a worker thread, history limits and event cleanup after disposal. Run them on Windows with the .NET 10 desktop runtime.

## Running Tests

### Run all tests in the solution:
```powershell
dotnet test MixEmul.sln
```

### Run tests for a specific project:
```powershell
dotnet test tests\MixLib.Tests\MixLib.Tests.csproj
dotnet test tests\MixAssembler.Tests\MixAssembler.Tests.csproj
dotnet test tests\MixEmul.Tests\MixEmul.Tests.csproj
```

### Run tests with detailed output:
```powershell
dotnet test --verbosity detailed
```

### Run tests with coverage:
```powershell
dotnet test --collect:"XPlat Code Coverage"
```

## Test Framework

- **xUnit 2.9.2** - Modern, extensible test framework
- **FluentAssertions 7.0.0** - Readable assertion library
- **Target Framework**: .NET 10 (net10.0-windows7.0)

## Test Philosophy

These tests are designed to:
1. **Validate intent**, not just implementation - Tests verify proper behavior, which may help identify bugs in production code
2. **Follow best practices** - Using modern patterns like Theory/InlineData for parameterized tests
3. **Be maintainable** - Clear naming, logical organization, and comprehensive coverage of core functionality
4. **Be fast** - Unit tests run in milliseconds, suitable for frequent execution during development

## Coverage Focus

The current test suite focuses on:
- Core type system (MixByte, Word, FullWord, FieldSpec)
- Type conversions and operators
- Validation and error reporting
- Extension methods for type manipulation
- Instruction execution and device I/O
- MIXAL parsing and assembly
- Windows Forms event handling

## Optional Windows filesystem checks

The default run skips two integration tests in `DeviceFilePublicationTests`. Run each only where the corresponding capability is available.

- Set `MIXEMUL_TEST_SYMLINKS` to `1` on a machine that can create symbolic links in its temporary directory. The test uses a relative file link before and after the target exists.
- Set `MIXEMUL_TEST_SHARE` to an existing, writable test directory on the filesystem being evaluated. The test creates a unique subdirectory, exercises replacement and recovery there, then removes that subdirectory. A local path exercises the harness only. Use a dedicated UNC test directory for SMB verification.

Run `dotnet test tests/MixEmul.Tests -c Release --filter FullyQualifiedName~DeviceFilePublicationTests` from the repository root. Clear the variables after testing.

A successful storage run confirms normal replacement and retention of a competing file on that volume. It does not simulate loss of connectivity. The separate partial-replacement test checks the recovery message when the destination disappears.
