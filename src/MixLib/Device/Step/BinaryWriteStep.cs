using System;
using System.IO;
using MixLib.Events;
using MixLib.Misc;
using MixLib.Type;

namespace MixLib.Device.Step
{
	public class BinaryWriteStep(int recordWordCount) : StreamStep
	{
		private const string MyStatusDescription = "Writing binary data";

		public override string StatusDescription
			=> MyStatusDescription;

		public override StreamStep.Instance CreateStreamInstance(StreamStatus streamStatus)
			=> new Instance(streamStatus, recordWordCount);

		public static void WriteWords(Stream stream, int wordCount, IFullWord[] writeWords)
		{
			var buffer = BinaryRecord.CreateBuffer(wordCount);
			int count = Math.Min(wordCount, writeWords.Length);
			int offset = 0;
			for (int i = 0; i < count; i++)
			{
				var word = writeWords[i];
				buffer[offset++] = new MixByte(word.Sign.ToChar());
				for (int j = 0; j < FullWord.ByteCount; j++)
					buffer[offset++] = word[j];
			}

			BinaryRecord.Write(stream, buffer);
		}

		public static void WriteBytes(Stream stream, int wordCount, MixByte[] writeBytes)
		{
			var buffer = BinaryRecord.CreateBuffer(wordCount);
			int count = Math.Min(buffer.Length, writeBytes.Length);
			for (int i = 0; i < count; i++)
				buffer[i] = writeBytes[i];

			BinaryRecord.Write(stream, buffer);
		}

		private new class Instance(StreamStatus streamStatus, int recordWordCount) : StreamStep.Instance(streamStatus)
		{
			private MixByte[] writeBytes;

			public override bool Tick()
			{
				if (StreamStatus.Stream == null || this.writeBytes == null)
					return true;

				try
				{
					WriteBytes(StreamStatus.Stream, recordWordCount, this.writeBytes);
					StreamStatus.UpdatePosition();
				}
				catch (Exception exception)
				{
					OnReportingEvent(new ReportingEventArgs(Severity.Error, "exception while writing file " + StreamStatus.FileName + ": " + exception.Message));
				}

				return true;
			}

			public override object InputFromPreviousStep
			{
				set => this.writeBytes = (MixByte[])value;
			}
		}
	}
}
