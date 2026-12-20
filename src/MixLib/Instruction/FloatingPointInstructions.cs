using System;
using MixLib.Modules;
using MixLib.Type;

namespace MixLib.Instruction
{
	public static class FloatingPointInstructions
	{
		private const int FADD_Opcode = 1;
		private const int FSUB_Opcode = 2;
		private const int FMUL_Opcode = 3;
		private const int FDIV_Opcode = 4;
		private const int FCMP_Opcode = 56;
		public const string FCMP_Mnemonic = "FCMP";

		private static readonly int[] prenormOpcodes = [FADD_Opcode, FSUB_Opcode, FMUL_Opcode, FDIV_Opcode];

		public static bool DoFloatingPoint(ModuleBase module, MixInstruction.Instance instance)
		{
			if (module is not Mix mix)
			{
				module.ReportRuntimeError($"Floating point instruction {instance.Instruction.Mnemonic} is only available within Mix");
				return false;
			}

			FloatingPointModule floatingPointModule = mix.FloatingPointModule;
			if (floatingPointModule == null)
			{
				module.ReportRuntimeError($"Instruction {instance.Instruction.Mnemonic} requires floating point module to be enabled");
				return false;
			}

			var executionStatus = floatingPointModule.PendingCall;
			if (executionStatus == null)
			{
				executionStatus = new ExecutionStatus(module.Mode, instance);
				if (!InitializeInstruction(module, instance, floatingPointModule, executionStatus))
					return false;
			}

			executionStatus.OverflowDetected |= floatingPointModule.Tick();

			switch (floatingPointModule.Status)
			{
				case ModuleBase.RunStatus.Idle:
					return ProcessStep(module, floatingPointModule, executionStatus);

				case ModuleBase.RunStatus.BreakpointReached:
					module.ReportBreakpointReached();

					break;

				case ModuleBase.RunStatus.InvalidInstruction:
				case ModuleBase.RunStatus.RuntimeError:
					module.ReportRuntimeError($"Floating point module failed to execute instruction {executionStatus.Mnemonic}");
					floatingPointModule.RestoreCaller();

					break;
			}

			return false;
		}

		private static bool ProcessStep(ModuleBase module, FloatingPointModule floatingPointModule, ExecutionStatus executionStatus)
		{
			switch (executionStatus.CurrentStep)
			{
				case ExecutionStatus.Step.PrenormRA:
					executionStatus.RAValue = floatingPointModule.Registers.RA.FullWordValue;
					executionStatus.CurrentStep = ExecutionStatus.Step.PrenormParameter;

					if (floatingPointModule.PreparePrenorm(executionStatus.ParameterValue))
						module.ReportBreakpointReached();

					break;

				case ExecutionStatus.Step.PrenormParameter:
					executionStatus.ParameterValue = floatingPointModule.Registers.RA.FullWordValue;
					executionStatus.CurrentStep = ExecutionStatus.Step.ExecuteInstruction;

					if (floatingPointModule.PrepareCall(executionStatus.Mnemonic, executionStatus.RAValue, executionStatus.ParameterValue))
						module.ReportBreakpointReached();

					break;

				case ExecutionStatus.Step.ExecuteInstruction:
					executionStatus.RAValue = floatingPointModule.Registers.RA.FullWordValue;
					Registers.CompValues comparatorValue = floatingPointModule.Registers.CompareIndicator;
					floatingPointModule.RestoreCaller();
					module.Registers.OverflowIndicator = executionStatus.OverflowDetected;

					if (executionStatus.Mnemonic == FCMP_Mnemonic)
						module.Registers.CompareIndicator = comparatorValue;

					else
						module.Registers.RA.CopyValueFrom(executionStatus.RAValue);

					return true;
			}

			return false;
		}

		private static bool InitializeInstruction(ModuleBase module, MixInstruction.Instance instance, FloatingPointModule floatingPointModule, ExecutionStatus executionStatus)
		{
			executionStatus.RAValue = module.Registers.RA.FullWordValue;

			bool prenormInstruction = Array.IndexOf(prenormOpcodes, instance.MixInstruction.Opcode) != -1;
			bool fcmpInstruction = !prenormInstruction && instance.MixInstruction.Opcode == FCMP_Opcode;

			if (prenormInstruction || fcmpInstruction)
			{
				var indexedAddress = InstructionHelpers.GetValidIndexedAddress(module, instance.AddressValue, instance.Index);
				if (indexedAddress == int.MinValue)
					return false;

				executionStatus.ParameterValue = module.Memory[indexedAddress];
			}

			if (!floatingPointModule.ValidateCall(executionStatus.Mnemonic))
			{
				module.ReportRuntimeError("Unable to initialize floating point module");
				return false;
			}

			floatingPointModule.BeginCall(executionStatus);

			if (prenormInstruction)
			{
				executionStatus.CurrentStep = ExecutionStatus.Step.PrenormRA;

				if (floatingPointModule.PreparePrenorm(executionStatus.RAValue))
				{
					module.ReportBreakpointReached();
					return false;
				}
			}
			else
			{
				executionStatus.CurrentStep = ExecutionStatus.Step.ExecuteInstruction;

				if (fcmpInstruction
					? floatingPointModule.PrepareCall(executionStatus.Mnemonic, executionStatus.RAValue, executionStatus.ParameterValue)
					: floatingPointModule.PrepareCall(executionStatus.Mnemonic, executionStatus.RAValue))
				{
					module.ReportBreakpointReached();
					return false;
				}
			}

			return true;
		}

		internal sealed class ExecutionStatus(ModuleBase.RunMode mode, MixInstruction.Instance instance)
		{
			public ModuleBase.RunMode Mode => mode;
			public string Mnemonic { get; } = instance.Instruction.Mnemonic;
			public long InstructionValue { get; } = instance.InstructionWord.LongValue;
			public Step CurrentStep { get; set; }
			public IFullWord ParameterValue { get; set; }
			public IFullWord RAValue { get; set; }
			public bool OverflowDetected { get; set; } = false;

			public enum Step
			{
				PrenormRA,
				PrenormParameter,
				ExecuteInstruction
			}
		}
	}
}
