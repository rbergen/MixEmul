using System;
using System.IO;
using System.Text;
using MixAssembler;
using MixGui.Utils;
using MixLib.Type;
using Xunit;

namespace MixEmul.Tests;

public sealed class CardDeckExportTests : IDisposable
{
	private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory();

	public void Dispose() => directory.Delete(recursive: true);

	[Fact]
	public void MissingEndPreservesExistingDeckAndReleasesFiles()
	{
		string path = Path.Combine(directory.FullName, "program.deck");
		File.WriteAllText(path, "ORIGINAL");

		Assert.Throws<InvalidDataException>(() => CardDeckExporter.ExportInstructions(path, []));

		Assert.Single(directory.GetFiles());
		using var reader = new StreamReader(File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None));
		Assert.Equal("ORIGINAL", reader.ReadToEnd());
	}

	[Fact]
	public void ProgramAndMemoryExportsProduceIdenticalCards()
	{
		string path = Path.Combine(directory.FullName, "program.deck");
		string expected = string.Join(Environment.NewLine, CardDeckExporter.DefaultLoaderCards)
			+ Environment.NewLine + "INFO 10123" + "0000000042" + Environment.NewLine
			+ "TRANS00123" + Environment.NewLine;
		var result = Assembler.Assemble([" ORIG 123", " CON 42", " END 123"]);
		Assert.NotNull(result.Instances);
		CardDeckExporter.ExportInstructions(path, result.Instances);
		Assert.Equal(Encoding.ASCII.GetBytes(expected), File.ReadAllBytes(path));

		File.WriteAllText(path, "OLD");
		CardDeckExporter.ExportFullWords(path, [new FullWord(42)], 123, 123);
		Assert.Equal(Encoding.ASCII.GetBytes(expected), File.ReadAllBytes(path));
		Assert.Single(directory.GetFiles());
	}
}
