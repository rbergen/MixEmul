using System;
using System.IO;
using System.Linq;

namespace MixAssembler.Tests;

public class BundledProgramTests
{
	[Theory]
	[InlineData("99bottles")]
	[InlineData("easter")]
	[InlineData("echo")]
	[InlineData("hello")]
	[InlineData("loader")]
	[InlineData("permutations")]
	[InlineData("primes")]
	[InlineData("control")]
	[InlineData("floatingpoint")]
	public void ProgramAssemblesWithoutErrors(string name)
	{
		string path = Path.Combine(AppContext.BaseDirectory, "Programs", name + ".mixal");
		var result = Assembler.Assemble(File.ReadAllLines(path));
		result.Findings.ContainsErrors.Should().BeFalse("assembly diagnostics were {0}",
			string.Join(Environment.NewLine, result.Findings.Select(f => $"{f.LineNumber + 1}: {f.Message}")));
		result.Instances.Should().NotBeNullOrEmpty();
	}
}
