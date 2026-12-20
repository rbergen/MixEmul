using System;
using MixLib.Instruction;

namespace MixAssembler.Instruction
{
	/// <summary>
	/// Instances of this class represent a parsed line of MIXAL source code. Note that the fact that a source code line is parsed 
	/// does not mean that the instruction is valid.
	///
	/// The primary constructor creates an instance of this class that represents a (potentially) executable instruction. Note that the
	/// instruction does not necessarily have to be executable by MIX; it can also concern a loader instruction, for instance. In 
	/// addition, the instruction may be invalid.
	/// </summary>
	public class ParsedSourceLine(int lineNumber, string locationField, string opField, string addressField, string comment, InstructionBase instruction, IInstructionParameters parameters)
		: PreInstruction(instruction, parameters)
	{
		public string AddressField => addressField;
		public string Comment => comment;
		public int LineNumber => lineNumber;
		public string LocationField => locationField;
		public string OpField => opField;

		/// <summary>
		/// Creates a instance of this class that represents a comment line.
		/// </summary>
		public ParsedSourceLine(int lineNumber, string comment) : this(lineNumber, null, null, null, comment, null, null)
		{
		}

		internal (int Operation, int Address, int Comment) SourceStarts { get; init; }

		/// <summary>Returns the field offset in the original source before listing alignment.</summary>
		public int GetSourceStart(LineSection section) => section switch
		{
			LineSection.OpField => SourceStarts.Operation,
			LineSection.AddressField => SourceStarts.Address,
			LineSection.CommentField => SourceStarts.Comment,
			_ => 0
		};

		private int OperationStart => Math.Max(Parser.MinLocLength, LocationField.Length) + Parser.FieldSpacing;
		private int AddressStart => OperationStart + Math.Max(Parser.MinOpLength, OpField.Length) + Parser.FieldSpacing;
		private int CommentStart => AddressStart + Math.Max(Parser.MinAddressLength, AddressField.Length) + Parser.FieldSpacing;

		/// <summary>Formats the MIXAL listing used by both instruction annotations and the source viewer.</summary>
		public string Format() => IsCommentLine ? Comment : string.Concat(
			LocationField.PadRight(OperationStart),
			OpField.PadRight(AddressStart - OperationStart),
			AddressField.PadRight(CommentStart - AddressStart),
			Comment);

		/// <summary>Returns the field's zero-based offset and unpadded length in the formatted listing.</summary>
		public (int Start, int Length) GetSectionSpan(LineSection section)
		{
			if (IsCommentLine)
				return section is LineSection.CommentField or LineSection.EntireLine ? (0, Comment.Length) : default;

			return section switch
			{
				LineSection.LocationField => (0, LocationField.Length),
				LineSection.OpField => (OperationStart, OpField.Length),
				LineSection.AddressField => (AddressStart, AddressField.Length),
				LineSection.CommentField => (CommentStart, Comment.Length),
				LineSection.EntireLine => (0, Comment.Length == 0 ? AddressStart + AddressField.Length : CommentStart + Comment.Length),
				_ => default
			};
		}

		public bool IsCommentLine
			=> LocationField == null;
	}
}
