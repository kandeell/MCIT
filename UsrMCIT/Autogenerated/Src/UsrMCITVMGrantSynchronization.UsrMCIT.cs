namespace Terrasoft.Core.Process
{

	using System;
	using System.Collections.Generic;
	using System.Collections.ObjectModel;
	using System.Drawing;
	using System.Globalization;
	using System.Text;
	using Terrasoft.Common;
	using Terrasoft.Core;
	using Terrasoft.Core.Configuration;
	using Terrasoft.Core.DB;
	using Terrasoft.Core.Entities;
	using Terrasoft.Core.Process;
	using Terrasoft.Core.Process.Configuration;

	#region Class: UsrMCITVMGrantSynchronizationMethodsWrapper

	/// <exclude/>
	public class UsrMCITVMGrantSynchronizationMethodsWrapper : ProcessModel
	{

		public UsrMCITVMGrantSynchronizationMethodsWrapper(Process process)
			: base(process) {
			AddScriptTaskMethod("ScriptTask1Execute", ScriptTask1Execute);
		}

		#region Methods: Private

		private bool ScriptTask1Execute(ProcessExecutingContext context) {
			var raw = Terrasoft.Core.Configuration.SysSettings.GetValue(UserConnection,
			    "UsrMCITVMGrantSyncEnabled");
			bool enabled;
			if (!System.Boolean.TryParse(System.Convert.ToString(raw), out enabled) || !enabled)
			    return true;
			// VM record-event starts remain in this process for event traceability.
			// Privileged reconciliation is performed ONLY by the persisted SystemUser
			// outbox dispatcher. A direct ProcessEngineService launch must never grant rights.
			return true;
		}

		#endregion

	}

	#endregion

}

