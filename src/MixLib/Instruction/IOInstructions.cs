using MixLib.Device;
using MixLib.Interrupts;
using MixLib.Modules;
using MixLib.Type;

namespace MixLib.Instruction;

public static class IOInstructions
{
	public const byte INOpCode = 36;

	public static InstanceValidationError[] InstanceValid(MixInstruction.Instance instance)
	{
		var errors = InstructionHelpers.ValidateIndex(instance);
		if (instance.FieldSpec.MixByteValue.ByteValue < Devices.DeviceCount)
			return errors;

		var deviceError = new InstanceValidationError(InstanceValidationError.Sources.FieldSpec, 0, Devices.DeviceCount - 1);
		return errors == null ? [deviceError] : [.. errors, deviceError];
	}

	private static MixDevice GetDevice(ModuleBase module, MixInstruction.Instance instance)
	{
		if (module.Devices != null)
			return module.Devices[instance.FieldSpec.MixByteValue.ByteValue];

		module.ReportRuntimeError("Module does not provide devices");
		return null;
	}

	private static InterruptQueueCallback GetInterruptCallback(ModuleBase module)
		=> module is Mix { Mode: ModuleBase.RunMode.Control } mix ? mix.QueueInterrupt : null;

	private static int GetSector(Register x)
		=> (x[3].ByteValue << MixByte.BitCount) | x[4].ByteValue;

	public static bool Input(ModuleBase module, MixInstruction.Instance instance)
		=> Transfer(module, instance, input: true);

	public static bool Output(ModuleBase module, MixInstruction.Instance instance)
		=> Transfer(module, instance, input: false);

	private static bool Transfer(ModuleBase module, MixInstruction.Instance instance, bool input)
	{
		var device = GetDevice(module, instance);
		if (device == null)
			return false;

		int address = InstructionHelpers.GetValidIndexedAddress(module, instance.AddressValue, instance.Index);
		if (address == InstructionHelpers.InvalidAddress)
			return false;

		if (input ? !device.SupportsInput : !device.SupportsOutput)
		{
			string operation = input ? "input" : "output";
			module.ReportRuntimeError($"Device {device.Id} doesn't support {operation}");
			return false;
		}

		if (device.TransferBlocked)
		{
			device.ObserveWait("Transfer waiting");
			return false;
		}

		int sector = GetSector(module.Registers.RX);
		var callback = GetInterruptCallback(module);
		// A validated Control-mode transfer can outlive the return to Normal mode.
		var memory = module.Mode == ModuleBase.RunMode.Control ? module.FullMemory : module.Memory;
		if (input)
			device.StartInput(memory, address, sector, callback);
		else
			device.StartOutput(memory, address, sector, callback);

		return true;
	}

	public static bool IOControl(ModuleBase module, MixInstruction.Instance instance)
	{
		var device = GetDevice(module, instance);
		if (device == null || device.TransferBlocked)
		{
			device?.ObserveWait("IOC waiting");
			return false;
		}

		// IOC uses the indexed value as a device command, which can be negative.
		int command = module.Registers.GetIndexedAddress(instance.AddressValue, instance.Index);
		device.StartIoc(command, GetSector(module.Registers.RX), GetInterruptCallback(module));
		return true;
	}

	public static bool JumpIfBusy(ModuleBase module, MixInstruction.Instance instance)
		=> JumpIf(module, instance, busy: true);

	public static bool JumpIfReady(ModuleBase module, MixInstruction.Instance instance)
		=> JumpIf(module, instance, busy: false);

	private static bool JumpIf(ModuleBase module, MixInstruction.Instance instance, bool busy)
	{
		var device = GetDevice(module, instance);
		if (device == null)
			return false;

		int target = InstructionHelpers.GetValidIndexedAddress(module, instance.AddressValue, instance.Index);
		if (target == InstructionHelpers.InvalidAddress)
			return false;

		if (device.Busy != busy)
			return true;

		JumpInstructions.Jump(module, target);
		return false;
	}
}
