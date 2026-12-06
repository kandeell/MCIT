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

	#region Class: UsrMCITCloseProvisionedRequestMethodsWrapper

	/// <exclude/>
	public class UsrMCITCloseProvisionedRequestMethodsWrapper : ProcessModel
	{

		public UsrMCITCloseProvisionedRequestMethodsWrapper(Process process)
			: base(process) {
			AddScriptTaskMethod("CommitProvisionedRequestExecute", CommitProvisionedRequestExecute);
		}

		#region Methods: Private

		private bool CommitProvisionedRequestExecute(ProcessExecutingContext context) {
			Set<bool>("CommitmentSucceeded", false);
			Set<string>("ResultMessage", "Commitment was not performed.");
			
			try
			{
			    var requestId = Get<Guid>("RequestId");
			    var initiator = Get<Guid>("InitiatorContact");
			
			    if (requestId == Guid.Empty)
			        throw new InvalidOperationException(
			            "Request ID is missing.");
			
			    Guid instanceId;
			
			    if (context == null ||
			        context.Process == null ||
			        !Guid.TryParse(context.Process.InstanceUId, out instanceId) ||
			        instanceId == Guid.Empty)
			    {
			        throw new UnauthorizedAccessException(
			            "Cannot verify process context.");
			    }
			
			    if (initiator == Guid.Empty ||
			        UserConnection.CurrentUser == null ||
			        initiator != UserConnection.CurrentUser.ContactId)
			    {
			        throw new UnauthorizedAccessException(
			            "Cannot verify commitment initiator.");
			    }
			
			    Guid statusId;
			
			    using (var db = UserConnection.EnsureDBConnection())
			    {
			        statusId = new Terrasoft.Core.DB.CustomQuery(
			            UserConnection,
			            "SELECT UsrStatusId FROM dbo.UsrVMRequest WHERE Id=@RequestId")
			            .WithParameter("RequestId", requestId)
			            .ExecuteScalar<Guid>(db);
			    }
			
			    if (statusId != new Guid(
			        "6A672C37-8140-45C6-AEA7-A2E82A7E55E3"))
			    {
			        throw new InvalidOperationException(
			            "Request is not eligible for completion.");
			    }
			
			    var committed =
			        new Terrasoft.Configuration
			            .UsrMCITAtomicCommitmentService(UserConnection)
			            .CommitProvisionedRequest(requestId, initiator);
			
			    if (!committed)
			    {
			        throw new InvalidOperationException(
			            "Atomic commitment did not succeed.");
			    }
			
			    Set<bool>("CommitmentSucceeded", true);
			
			    Set<string>("ResultMessage",
			        "Atomic commitment succeeded; request completion is next.");
			}
			catch (Exception ex)
			{
			    Set<bool>("CommitmentSucceeded", false);
			
			    Set<string>("ResultMessage", ex.Message);
			
			    throw;
			}
			return true;
		}

		#endregion

	}

	#endregion

}

