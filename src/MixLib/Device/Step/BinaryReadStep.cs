using System;
using System.IO;
using MixLib.Events;
using MixLib.Misc;
using MixLib.Type;

namespace MixLib.Device.Step
{
	public class BinaryReadStep(int recordWordCount) : StreamStep
	{
		private readonly int recordWordCount = recordWordCount;

		private const string MyStatusDescription = "Reading binary data";

		public override string StatusDescription
			=> MyStatusDescription;

		public override StreamStep.Instance CreateStreamInstance(StreamStatus streamStatus) => new Instance(streamStatus, this.recordWordCount);

		public static MixByte[] ReadBytes(Stream stream, int wordCount)
			=> Array.ConvertAll(BinaryRecord.Read(stream, wordCount), value => new MixByte(value));

		public static IFullWord[] ReadWords(Stream stream, int wordCount)
		{
			var buffer = BinaryRecord.Read(stream, wordCount);
			var words = new IFullWord[wordCount];
			int offset = 0;
			for (int i = 0; i < words.Length; i++)
			{
				var word = new FullWord { Sign = new MixByte(buffer[offset++]).ToSign() };
				for (int j = 0; j < FullWord.ByteCount; j++)
					word[j] = buffer[offset++];

				words[i] = word;
			}

			return words;
		}

		private new class Instance(StreamStatus streamStatus, int recordWordCount) : StreamStep.Instance(streamStatus)
		{
			private MixByte[] mReadBytes;

			public override object OutputForNextStep
				=> mReadBytes;

			public override bool Tick()
			{
				if (StreamStatus.Stream == null)
					return true;

				try
				{
					mReadBytes = ReadBytes(StreamStatus.Stream, recordWordCount);
					StreamStatus.UpdatePosition();
				}
				catch (Exception exception)
				{
					OnReportingEvent(new ReportingEventArgs(Severity.Error, "exception while reading file " + StreamStatus.FileName + ": " + exception.Message));
					mReadBytes = [];
				}

				return true;
			}
		}
	}
}
