using System;
using MixLib.Type;

namespace MixLib
{
	public class Registers
	{
		public const int MaxOffset = 7;
		public const int RegisterCount = MaxOffset + 2;

		private const int AddressByteIndex = 0;
		private const int FlagsByteIndex = 2;
		private const int RJByteIndex = 3;

		private readonly Register[] registers = new Register[RegisterCount - 1];
		private readonly Register rJ;

		internal Action Edited { get; set; }
		public CompValues CompareIndicator { get; set { if (field != value) Edited?.Invoke(); field = value; } }
		public bool OverflowIndicator { get; set { if (field != value) Edited?.Invoke(); field = value; } }

		public Registers()
		{
			this.registers[(int)Offset.rA] = new FullWordRegister();
			this.registers[(int)Offset.rX] = new FullWordRegister();

			this.rJ = new AddressRegister();
			CompareIndicator = CompValues.Equal;
			OverflowIndicator = false;

			for (int i = (int)Offset.rI1; i <= (int)Offset.rI6; i++)
			{
				this.registers[i] = new IndexRegister();
			}
		}

		public Register this[int offset]
			=> this.registers[offset];

		public Register this[Offset offset]
			=> this[(int)offset];

		public Register RI1
			=> this.registers[(int)Offset.rI1];

		public Register RI2
			=> this.registers[(int)Offset.rI2];

		public Register RI3
			=> this.registers[(int)Offset.rI3];

		public Register RI4
			=> this.registers[(int)Offset.rI4];

		public Register RI5
			=> this.registers[(int)Offset.rI5];

		public Register RI6
			=> this.registers[(int)Offset.rI6];

		public Register RA
			=> this.registers[(int)Offset.rA];

		public Register RJ
			=> this.rJ;

		public Register RX
			=> this.registers[(int)Offset.rX];

		public int GetIndexedAddress(int mValue, int index)
		{
			if (index == 0)
				return mValue;

			if (index < (int)Offset.rI1 || index > (int)Offset.rI6)
				throw new ArgumentException("index must be between 0 and " + (int)Offset.rI6, nameof(index));

			return mValue + (int)this.registers[index].LongValue;
		}

		public void SaveToMemory(IMemory memory, int firstAddress, int addressValue)
		{
			for (int i = 0; i < this.registers.Length; i++)
				memory[firstAddress + i].CopyValueFrom(this.registers[i]);

			// The ninth word packs the signed address, indicators and rJ.
			var status = memory[firstAddress + this.registers.Length];
			int magnitude = addressValue.GetMagnitude();
			status.Sign = addressValue < 0 ? Word.Signs.Negative : Word.Signs.Positive;
			status[AddressByteIndex] = (magnitude >> MixByte.BitCount) & MixByte.MaxValue;
			status[AddressByteIndex + 1] = magnitude & MixByte.MaxValue;
			status[FlagsByteIndex] = (byte)PackFlags();
			status[RJByteIndex] = RJ[0];
			status[RJByteIndex + 1] = RJ[1];
		}

		public int LoadFromMemory(IMemory memory, int firstAddress)
		{
			for (int i = 0; i < this.registers.Length; i++)
				this.registers[i].CopyValueFrom(memory[firstAddress + i]);

			var status = memory[firstAddress + this.registers.Length];
			UnpackFlags((FlagValues)status[FlagsByteIndex].ByteValue);
			RJ[0] = status[RJByteIndex];
			RJ[1] = status[RJByteIndex + 1];

			int magnitude = (status[AddressByteIndex].ByteValue << MixByte.BitCount) | status[AddressByteIndex + 1].ByteValue;
			return status.Sign.IsNegative() ? -magnitude : magnitude;
		}

		private FlagValues PackFlags()
		{
			var comparison = CompareIndicator switch
			{
				CompValues.Less => FlagValues.Less,
				CompValues.Greater => FlagValues.Greater,
				_ => FlagValues.None
			};

			return OverflowIndicator ? comparison | FlagValues.Overflow : comparison;
		}

		private void UnpackFlags(FlagValues flags)
		{
			OverflowIndicator = (flags & FlagValues.Overflow) != 0;
			CompareIndicator = flags switch
			{
				_ when (flags & FlagValues.Greater) != 0 => CompValues.Greater,
				_ when (flags & FlagValues.Less) != 0 => CompValues.Less,
				_ => CompValues.Equal
			};
		}

		internal void CopySelectedFrom(Registers source, ExtensionResource selected)
		{
			for (int i = 0; i < this.registers.Length; i++)
				if ((selected & (ExtensionResource)(1 << i)) != 0)
					this[i].CopyValueFrom(source[i]);

			if (selected.HasFlag(ExtensionResource.J))
				RJ.CopyValueFrom(source.RJ);
			if (selected.HasFlag(ExtensionResource.CI))
				CompareIndicator = source.CompareIndicator;
			if (selected.HasFlag(ExtensionResource.OV))
				OverflowIndicator = source.OverflowIndicator;
		}

		public void Reset()
		{
			foreach (Register register in this.registers)
			{
				register.MagnitudeLongValue = 0L;
				register.Sign = Word.Signs.Positive;
			}

			this.rJ.MagnitudeLongValue = 0L;
			this.rJ.Sign = Word.Signs.Positive;
			CompareIndicator = CompValues.Equal;
			OverflowIndicator = false;
		}

		public enum CompValues
		{
			Less,
			Equal,
			Greater
		}

		public enum Offset
		{
			rA = 0,
			rI1 = 1,
			rI2 = 2,
			rI3 = 3,
			rI4 = 4,
			rI5 = 5,
			rI6 = 6,
			rX = 7
		}

		[Flags]
		private enum FlagValues : byte
		{
			None = 0,
			Less = 1,
			Greater = 2,
			Overflow = 4
		}
	}
}
