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

	#region Class: UsrMCITSubmitVMRequestMethodsWrapper

	/// <exclude/>
	public class UsrMCITSubmitVMRequestMethodsWrapper : ProcessModel
	{

		public UsrMCITSubmitVMRequestMethodsWrapper(Process process)
			: base(process) {
			AddScriptTaskMethod("EnterUpgradeReviewExecute", EnterUpgradeReviewExecute);
			AddScriptTaskMethod("EnterDowngradeReviewExecute", EnterDowngradeReviewExecute);
			AddScriptTaskMethod("EnterTerminateReviewExecute", EnterTerminateReviewExecute);
			AddScriptTaskMethod("RejectLifecycleFinancialExecute", RejectLifecycleFinancialExecute);
			AddScriptTaskMethod("RejectLifecycleTechnicalExecute", RejectLifecycleTechnicalExecute);
			AddScriptTaskMethod("ApproveLifecycleExecute", ApproveLifecycleExecute);
			AddScriptTaskMethod("ValidateLifecycleApprovalRecoveryExecute", ValidateLifecycleApprovalRecoveryExecute);
			AddScriptTaskMethod("ValidateLifecycleDispatchClaimExecute", ValidateLifecycleDispatchClaimExecute);
		}

		#region Methods: Private

		private bool EnterUpgradeReviewExecute(ProcessExecutingContext context) {
			var requestId = Get<System.Guid>("RequestId");
			if (requestId == System.Guid.Empty) throw new System.InvalidOperationException("Lifecycle request ID is missing.");
			var request = UserConnection.EntitySchemaManager.GetInstanceByName("UsrVMRequest").CreateEntity(UserConnection);
			request.UseAdminRights = false;
			using (var db = UserConnection.EnsureDBConnection()) {
			 db.StartTransaction(System.Data.IsolationLevel.Serializable);
			 try {
			  var lockResult = new Terrasoft.Core.DB.CustomQuery(UserConnection,
			   "DECLARE @Result int; EXEC @Result=sys.sp_getapplock @Resource=@Resource, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=15000; SELECT @Result")
			   .WithParameter("Resource", "MCIT-LifecycleReview-" + requestId).ExecuteScalar<int>(db);
			  if (lockResult < 0 || !request.FetchFromDB(requestId, false)) throw new System.InvalidOperationException("Lifecycle review unavailable.");
			  var submitted = new System.Guid("413c2c0c-63c6-49c1-8589-4923ced10b56");
			  var review = new System.Guid("5d87de31-758b-4218-929b-2a8363d01f32");
			  if (request.GetTypedColumnValue<System.Guid>("UsrStatusId") != submitted ||
			      request.GetTypedColumnValue<string>("UsrLifecycleAction") != "upgrade" ||
			      !(request.GetTypedColumnValue<string>("UsrLifecycleDetails") ?? "").Contains("\"origin\":\"VM_LIFECYCLE_V5_DRAFT\"") ||
			      request.GetTypedColumnValue<System.Guid>("UsrRequesterId") == System.Guid.Empty ||
			      request.GetTypedColumnValue<System.Guid>("UsrTargetVirtualMachineId") == System.Guid.Empty ||
			      request.GetTypedColumnValue<System.DateTime>("UsrSubmittedOn") == System.DateTime.MinValue)
			   throw new System.InvalidOperationException("Lifecycle draft is not eligible for upgrade review.");
			  var requester = request.GetTypedColumnValue<System.Guid>("UsrRequesterId");
			  var contractId = request.GetTypedColumnValue<System.Guid>("UsrContractId");
			  var vmId = request.GetTypedColumnValue<System.Guid>("UsrTargetVirtualMachineId");
			  var accountCount = new Terrasoft.Core.DB.CustomQuery(UserConnection,
			   "SELECT COUNT(*) FROM dbo.SysAdminUnit WHERE ContactId=@Contact AND Active=1 AND SysAdminUnitTypeValue=4")
			   .WithParameter("Contact",requester).ExecuteScalar<int>(db);
			  if(accountCount!=1) throw new System.UnauthorizedAccessException("Active lifecycle requester identity is ambiguous.");
			  var login = new Terrasoft.Core.DB.CustomQuery(UserConnection,
			   "SELECT Name FROM dbo.SysAdminUnit WHERE ContactId=@Contact AND Active=1 AND SysAdminUnitTypeValue=4")
			   .WithParameter("Contact",requester).ExecuteScalar<string>(db);
			  using(var actor=new Terrasoft.Core.UserConnection(UserConnection.AppConnection)) {
			   actor.Initialize();
			   actor.Login(login,System.TimeZoneInfo.Utc,false);
			   if(actor.CurrentUser==null || actor.CurrentUser.ContactId!=requester)
			    throw new System.UnauthorizedAccessException("Lifecycle initiator login does not match the saved requester.");
			   Terrasoft.Configuration.UsrMCITScreenAccess.Demand(actor,"REQUEST_QUEUE","Create");
			   if(!Terrasoft.Configuration.UsrMCITDataScopeRuntime.ReadAuthorizedContractIds(actor).Contains(contractId) ||
			      !Terrasoft.Configuration.UsrMCITDataScopeRuntime.ReadAuthorizedOperationalRecordIds(actor,"UsrVMRequest").Contains(requestId) ||
			      !Terrasoft.Configuration.UsrMCITDataScopeRuntime.ReadAuthorizedOperationalRecordIds(actor,"UsrVirtualMachine").Contains(vmId))
			    throw new System.UnauthorizedAccessException("Lifecycle requester no longer has contract or VM scope.");
			  }
			  var valid = new Terrasoft.Core.DB.CustomQuery(UserConnection, @"
			SELECT COUNT(*) FROM dbo.UsrVMRequest r WITH(UPDLOCK,HOLDLOCK)
			JOIN dbo.UsrVirtualMachine v WITH(UPDLOCK,HOLDLOCK)
			 ON v.Id=r.UsrTargetVirtualMachineId AND v.UsrContractId=r.UsrContractId
			JOIN dbo.UsrMCITContract c ON c.Id=r.UsrContractId
			WHERE r.Id=@RequestId AND v.UsrStatusId=@VmStatus
			 AND c.UsrCurrencyId IS NOT NULL
			 AND (SELECT COUNT(*) FROM dbo.UsrVMRequestItem WHERE UsrRequestId=r.Id)=@Items
			 AND NOT EXISTS(SELECT 1 FROM dbo.UsrRequestApproval WHERE UsrRequestId=r.Id)
			 AND NOT EXISTS(SELECT 1 FROM dbo.UsrFinancialTransaction WHERE UsrRequestId=r.Id)")
			   .WithParameter("RequestId", requestId)
			   .WithParameter("VmStatus", new System.Guid("41bb88e4-90bf-4a7e-8544-0af669ab6cbe"))
			   .WithParameter("Items", "upgrade" == "terminate" ? 0 : 1).ExecuteScalar<int>(db);
			  if (valid != 1) throw new System.InvalidOperationException("Lifecycle VM, item or approval state changed.");
			  request.SetColumnValue("UsrStatusId", review);
			  using (Terrasoft.Configuration.UsrVMLifecycleV5DraftGuard.AuthorizeWorkflowTransition(requestId, submitted, review))
			   if (!request.Save()) throw new System.InvalidOperationException("Lifecycle review status was not saved.");
			  db.CommitTransaction();
			 } catch { db.RollbackTransaction(); throw; }
			}
			return true;
		}

		private bool EnterDowngradeReviewExecute(ProcessExecutingContext context) {
			var requestId = Get<System.Guid>("RequestId");
			if (requestId == System.Guid.Empty) throw new System.InvalidOperationException("Lifecycle request ID is missing.");
			var request = UserConnection.EntitySchemaManager.GetInstanceByName("UsrVMRequest").CreateEntity(UserConnection);
			request.UseAdminRights = false;
			using (var db = UserConnection.EnsureDBConnection()) {
			 db.StartTransaction(System.Data.IsolationLevel.Serializable);
			 try {
			  var lockResult = new Terrasoft.Core.DB.CustomQuery(UserConnection,
			   "DECLARE @Result int; EXEC @Result=sys.sp_getapplock @Resource=@Resource, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=15000; SELECT @Result")
			   .WithParameter("Resource", "MCIT-LifecycleReview-" + requestId).ExecuteScalar<int>(db);
			  if (lockResult < 0 || !request.FetchFromDB(requestId, false)) throw new System.InvalidOperationException("Lifecycle review unavailable.");
			  var submitted = new System.Guid("413c2c0c-63c6-49c1-8589-4923ced10b56");
			  var review = new System.Guid("5d87de31-758b-4218-929b-2a8363d01f32");
			  if (request.GetTypedColumnValue<System.Guid>("UsrStatusId") != submitted ||
			      request.GetTypedColumnValue<string>("UsrLifecycleAction") != "downgrade" ||
			      !(request.GetTypedColumnValue<string>("UsrLifecycleDetails") ?? "").Contains("\"origin\":\"VM_LIFECYCLE_V5_DRAFT\"") ||
			      request.GetTypedColumnValue<System.Guid>("UsrRequesterId") == System.Guid.Empty ||
			      request.GetTypedColumnValue<System.Guid>("UsrTargetVirtualMachineId") == System.Guid.Empty ||
			      request.GetTypedColumnValue<System.DateTime>("UsrSubmittedOn") == System.DateTime.MinValue)
			   throw new System.InvalidOperationException("Lifecycle draft is not eligible for downgrade review.");
			  var requester = request.GetTypedColumnValue<System.Guid>("UsrRequesterId");
			  var contractId = request.GetTypedColumnValue<System.Guid>("UsrContractId");
			  var vmId = request.GetTypedColumnValue<System.Guid>("UsrTargetVirtualMachineId");
			  var accountCount = new Terrasoft.Core.DB.CustomQuery(UserConnection,
			   "SELECT COUNT(*) FROM dbo.SysAdminUnit WHERE ContactId=@Contact AND Active=1 AND SysAdminUnitTypeValue=4")
			   .WithParameter("Contact",requester).ExecuteScalar<int>(db);
			  if(accountCount!=1) throw new System.UnauthorizedAccessException("Active lifecycle requester identity is ambiguous.");
			  var login = new Terrasoft.Core.DB.CustomQuery(UserConnection,
			   "SELECT Name FROM dbo.SysAdminUnit WHERE ContactId=@Contact AND Active=1 AND SysAdminUnitTypeValue=4")
			   .WithParameter("Contact",requester).ExecuteScalar<string>(db);
			  using(var actor=new Terrasoft.Core.UserConnection(UserConnection.AppConnection)) {
			   actor.Initialize();
			   actor.Login(login,System.TimeZoneInfo.Utc,false);
			   if(actor.CurrentUser==null || actor.CurrentUser.ContactId!=requester)
			    throw new System.UnauthorizedAccessException("Lifecycle initiator login does not match the saved requester.");
			   Terrasoft.Configuration.UsrMCITScreenAccess.Demand(actor,"REQUEST_QUEUE","Create");
			   if(!Terrasoft.Configuration.UsrMCITDataScopeRuntime.ReadAuthorizedContractIds(actor).Contains(contractId) ||
			      !Terrasoft.Configuration.UsrMCITDataScopeRuntime.ReadAuthorizedOperationalRecordIds(actor,"UsrVMRequest").Contains(requestId) ||
			      !Terrasoft.Configuration.UsrMCITDataScopeRuntime.ReadAuthorizedOperationalRecordIds(actor,"UsrVirtualMachine").Contains(vmId))
			    throw new System.UnauthorizedAccessException("Lifecycle requester no longer has contract or VM scope.");
			  }
			  var valid = new Terrasoft.Core.DB.CustomQuery(UserConnection, @"
			SELECT COUNT(*) FROM dbo.UsrVMRequest r WITH(UPDLOCK,HOLDLOCK)
			JOIN dbo.UsrVirtualMachine v WITH(UPDLOCK,HOLDLOCK)
			 ON v.Id=r.UsrTargetVirtualMachineId AND v.UsrContractId=r.UsrContractId
			JOIN dbo.UsrMCITContract c ON c.Id=r.UsrContractId
			WHERE r.Id=@RequestId AND v.UsrStatusId=@VmStatus
			 AND c.UsrCurrencyId IS NOT NULL
			 AND (SELECT COUNT(*) FROM dbo.UsrVMRequestItem WHERE UsrRequestId=r.Id)=@Items
			 AND NOT EXISTS(SELECT 1 FROM dbo.UsrRequestApproval WHERE UsrRequestId=r.Id)
			 AND NOT EXISTS(SELECT 1 FROM dbo.UsrFinancialTransaction WHERE UsrRequestId=r.Id)")
			   .WithParameter("RequestId", requestId)
			   .WithParameter("VmStatus", new System.Guid("41bb88e4-90bf-4a7e-8544-0af669ab6cbe"))
			   .WithParameter("Items", "downgrade" == "terminate" ? 0 : 1).ExecuteScalar<int>(db);
			  if (valid != 1) throw new System.InvalidOperationException("Lifecycle VM, item or approval state changed.");
			  request.SetColumnValue("UsrStatusId", review);
			  using (Terrasoft.Configuration.UsrVMLifecycleV5DraftGuard.AuthorizeWorkflowTransition(requestId, submitted, review))
			   if (!request.Save()) throw new System.InvalidOperationException("Lifecycle review status was not saved.");
			  db.CommitTransaction();
			 } catch { db.RollbackTransaction(); throw; }
			}
			return true;
		}

		private bool EnterTerminateReviewExecute(ProcessExecutingContext context) {
			var requestId = Get<System.Guid>("RequestId");
			if (requestId == System.Guid.Empty) throw new System.InvalidOperationException("Lifecycle request ID is missing.");
			var request = UserConnection.EntitySchemaManager.GetInstanceByName("UsrVMRequest").CreateEntity(UserConnection);
			request.UseAdminRights = false;
			using (var db = UserConnection.EnsureDBConnection()) {
			 db.StartTransaction(System.Data.IsolationLevel.Serializable);
			 try {
			  var lockResult = new Terrasoft.Core.DB.CustomQuery(UserConnection,
			   "DECLARE @Result int; EXEC @Result=sys.sp_getapplock @Resource=@Resource, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=15000; SELECT @Result")
			   .WithParameter("Resource", "MCIT-LifecycleReview-" + requestId).ExecuteScalar<int>(db);
			  if (lockResult < 0 || !request.FetchFromDB(requestId, false)) throw new System.InvalidOperationException("Lifecycle review unavailable.");
			  var submitted = new System.Guid("413c2c0c-63c6-49c1-8589-4923ced10b56");
			  var review = new System.Guid("5d87de31-758b-4218-929b-2a8363d01f32");
			  if (request.GetTypedColumnValue<System.Guid>("UsrStatusId") != submitted ||
			      request.GetTypedColumnValue<string>("UsrLifecycleAction") != "terminate" ||
			      !(request.GetTypedColumnValue<string>("UsrLifecycleDetails") ?? "").Contains("\"origin\":\"VM_LIFECYCLE_V5_DRAFT\"") ||
			      request.GetTypedColumnValue<System.Guid>("UsrRequesterId") == System.Guid.Empty ||
			      request.GetTypedColumnValue<System.Guid>("UsrTargetVirtualMachineId") == System.Guid.Empty ||
			      request.GetTypedColumnValue<System.DateTime>("UsrSubmittedOn") == System.DateTime.MinValue)
			   throw new System.InvalidOperationException("Lifecycle draft is not eligible for terminate review.");
			  var requester = request.GetTypedColumnValue<System.Guid>("UsrRequesterId");
			  var contractId = request.GetTypedColumnValue<System.Guid>("UsrContractId");
			  var vmId = request.GetTypedColumnValue<System.Guid>("UsrTargetVirtualMachineId");
			  var accountCount = new Terrasoft.Core.DB.CustomQuery(UserConnection,
			   "SELECT COUNT(*) FROM dbo.SysAdminUnit WHERE ContactId=@Contact AND Active=1 AND SysAdminUnitTypeValue=4")
			   .WithParameter("Contact",requester).ExecuteScalar<int>(db);
			  if(accountCount!=1) throw new System.UnauthorizedAccessException("Active lifecycle requester identity is ambiguous.");
			  var login = new Terrasoft.Core.DB.CustomQuery(UserConnection,
			   "SELECT Name FROM dbo.SysAdminUnit WHERE ContactId=@Contact AND Active=1 AND SysAdminUnitTypeValue=4")
			   .WithParameter("Contact",requester).ExecuteScalar<string>(db);
			  using(var actor=new Terrasoft.Core.UserConnection(UserConnection.AppConnection)) {
			   actor.Initialize();
			   actor.Login(login,System.TimeZoneInfo.Utc,false);
			   if(actor.CurrentUser==null || actor.CurrentUser.ContactId!=requester)
			    throw new System.UnauthorizedAccessException("Lifecycle initiator login does not match the saved requester.");
			   Terrasoft.Configuration.UsrMCITScreenAccess.Demand(actor,"REQUEST_QUEUE","Create");
			   if(!Terrasoft.Configuration.UsrMCITDataScopeRuntime.ReadAuthorizedContractIds(actor).Contains(contractId) ||
			      !Terrasoft.Configuration.UsrMCITDataScopeRuntime.ReadAuthorizedOperationalRecordIds(actor,"UsrVMRequest").Contains(requestId) ||
			      !Terrasoft.Configuration.UsrMCITDataScopeRuntime.ReadAuthorizedOperationalRecordIds(actor,"UsrVirtualMachine").Contains(vmId))
			    throw new System.UnauthorizedAccessException("Lifecycle requester no longer has contract or VM scope.");
			  }
			  var valid = new Terrasoft.Core.DB.CustomQuery(UserConnection, @"
			SELECT COUNT(*) FROM dbo.UsrVMRequest r WITH(UPDLOCK,HOLDLOCK)
			JOIN dbo.UsrVirtualMachine v WITH(UPDLOCK,HOLDLOCK)
			 ON v.Id=r.UsrTargetVirtualMachineId AND v.UsrContractId=r.UsrContractId
			JOIN dbo.UsrMCITContract c ON c.Id=r.UsrContractId
			WHERE r.Id=@RequestId AND v.UsrStatusId=@VmStatus
			 AND c.UsrCurrencyId IS NOT NULL
			 AND (SELECT COUNT(*) FROM dbo.UsrVMRequestItem WHERE UsrRequestId=r.Id)=@Items
			 AND NOT EXISTS(SELECT 1 FROM dbo.UsrRequestApproval WHERE UsrRequestId=r.Id)
			 AND NOT EXISTS(SELECT 1 FROM dbo.UsrFinancialTransaction WHERE UsrRequestId=r.Id)")
			   .WithParameter("RequestId", requestId)
			   .WithParameter("VmStatus", new System.Guid("41bb88e4-90bf-4a7e-8544-0af669ab6cbe"))
			   .WithParameter("Items", "terminate" == "terminate" ? 0 : 1).ExecuteScalar<int>(db);
			  if (valid != 1) throw new System.InvalidOperationException("Lifecycle VM, item or approval state changed.");
			  request.SetColumnValue("UsrStatusId", review);
			  using (Terrasoft.Configuration.UsrVMLifecycleV5DraftGuard.AuthorizeWorkflowTransition(requestId, submitted, review))
			   if (!request.Save()) throw new System.InvalidOperationException("Lifecycle review status was not saved.");
			  db.CommitTransaction();
			 } catch { db.RollbackTransaction(); throw; }
			}
			return true;
		}

		private bool RejectLifecycleFinancialExecute(ProcessExecutingContext context) {
			Terrasoft.Configuration.UsrMCITLifecycleApprovalTransition.Finish(UserConnection, Get<System.Guid>("RequestId"), "financialRejected");
			return true;
		}

		private bool RejectLifecycleTechnicalExecute(ProcessExecutingContext context) {
			Terrasoft.Configuration.UsrMCITLifecycleApprovalTransition.Finish(UserConnection, Get<System.Guid>("RequestId"), "technicalRejected");
			return true;
		}

		private bool ApproveLifecycleExecute(ProcessExecutingContext context) {
			Terrasoft.Configuration.UsrMCITLifecycleApprovalTransition.Finish(UserConnection, Get<System.Guid>("RequestId"), "approved");
			return true;
		}

		private bool ValidateLifecycleApprovalRecoveryExecute(ProcessExecutingContext context) {
			Set<bool>("RecoveryValidated", false);
			Set<string>("RecoveryError", "Recovery was not authorized.");
			var requestId = Get<System.Guid>("RecoveryRequestId");
			var failedId = Get<System.Guid>("RecoveryFailedProcessId");
			System.Guid recoveryInstance;
			if (!Get<bool>("EnableLifecycleApprovalRecovery") ||
			    requestId == System.Guid.Empty || failedId == System.Guid.Empty ||
			    context == null || context.Process == null ||
			    !System.Guid.TryParse(context.Process.InstanceUId, out recoveryInstance))
			    return true;
			try {
			    var initiatorContact = Get<System.Guid>("RecoveryInitiatorContact");
			    if (initiatorContact == System.Guid.Empty)
			        throw new System.UnauthorizedAccessException("Recovery initiator was not captured.");
			    // CreatedBy is stored by the platform at the authenticated manual process start.
			    // Do not accept a user/contact ID from caller parameters for authorization.
			    var launcherLogin = new Terrasoft.Core.DB.CustomQuery(UserConnection, @"
			SELECT CASE WHEN COUNT(*)=1 THEN MAX(u.Name) ELSE NULL END
			FROM dbo.SysProcessLog p JOIN dbo.SysAdminUnit u ON u.Id=p.CreatedById
			WHERE p.Id=@Instance AND u.ContactId=@Contact
			 AND u.Active=1 AND u.SysAdminUnitTypeValue=4")
			        .WithParameter("Instance",recoveryInstance)
			        .WithParameter("Contact",initiatorContact).ExecuteScalar<string>();
			    if (string.IsNullOrWhiteSpace(launcherLogin))
			        throw new System.UnauthorizedAccessException("The authenticated recovery launcher cannot be verified.");
			    using (var principal = new Terrasoft.Core.UserConnection(UserConnection.AppConnection)) {
			        principal.Initialize();
			        principal.Login(launcherLogin,System.TimeZoneInfo.Utc,false);
			        var actor = principal.CurrentUser;
			        if (actor == null || actor.ContactId != initiatorContact)
			            throw new System.UnauthorizedAccessException("Recovery launcher identity changed.");
			        Terrasoft.Configuration.UsrMCITScreenAccess.Demand(principal, "REQUEST_QUEUE", "Create");
			        Terrasoft.Configuration.UsrMCITScreenAccess.Demand(principal, "REQUEST_QUEUE", "Edit");
			        var security = principal.DBSecurityEngine;
			        var requestRights = security.GetEntitySchemaOperationsRightLevel(actor.Id, "UsrVMRequest");
			        var vmRights = security.GetEntitySchemaOperationsRightLevel(actor.Id, "UsrVirtualMachine");
			        if ((requestRights & Terrasoft.Core.DB.SchemaOperationRightLevels.CanRead) == 0 ||
			            (requestRights & Terrasoft.Core.DB.SchemaOperationRightLevels.CanEdit) == 0 ||
			            (vmRights & Terrasoft.Core.DB.SchemaOperationRightLevels.CanRead) == 0 ||
			            (security.GetEntitySchemaRecordRightLevel(actor.Id,"UsrVMRequest",requestId) &
			             Terrasoft.Core.DB.SchemaRecordRightLevels.CanRead) == 0)
			            throw new System.UnauthorizedAccessException("Recovery request or VM permissions were revoked.");
			    using (var db = UserConnection.EnsureDBConnection()) {
			        db.StartTransaction(System.Data.IsolationLevel.Serializable);
			        try {
			            var lockResult = new Terrasoft.Core.DB.CustomQuery(UserConnection,
			                "DECLARE @r int; EXEC @r=sys.sp_getapplock @Resource=@Name,@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=15000; SELECT @r")
			                .WithParameter("Name","MCIT-LifecycleReview-"+requestId).ExecuteScalar<int>(db);
			            if (lockResult < 0) throw new System.InvalidOperationException("Another lifecycle review is using this request.");
			            var activeUser = new Terrasoft.Core.DB.CustomQuery(UserConnection,
			                "SELECT COUNT(*) FROM dbo.SysAdminUnit WHERE Id=@User AND ContactId=@Contact AND Active=1 AND SysAdminUnitTypeValue=4")
			                .WithParameter("User",actor.Id).WithParameter("Contact",initiatorContact).ExecuteScalar<int>(db);
			            if (activeUser != 1) throw new System.UnauthorizedAccessException("Recovery initiator is not an active user.");
			            // The persisted process creator must match the authenticated manual launcher.
			            var launcher = new Terrasoft.Core.DB.CustomQuery(UserConnection,
			                "SELECT COUNT(*) FROM dbo.SysProcessLog WHERE Id=@Instance AND CreatedById=@User")
			                .WithParameter("Instance",recoveryInstance).WithParameter("User",actor.Id).ExecuteScalar<int>(db);
			            if (launcher != 1) throw new System.UnauthorizedAccessException("Recovery was not started by this user.");
			            System.Guid requester, contractId, vmId, status, version;
			            string action, details;
			            System.DateTime submitted;
			            decimal increase, reduction;
			            using (var reader = new Terrasoft.Core.DB.CustomQuery(UserConnection, @"
			SELECT UsrRequesterId,UsrContractId,UsrTargetVirtualMachineId,UsrStatusId,
			 UsrConfigVersionId,UsrLifecycleAction,UsrLifecycleDetails,UsrSubmittedOn,
			 UsrResizeAdditionalPointsPreview,UsrResizeReductionPointsPreview
			FROM dbo.UsrVMRequest WITH(UPDLOCK,HOLDLOCK) WHERE Id=@RequestId AND ISNULL(UsrIsArchived,0)=0")
			                .WithParameter("RequestId",requestId).ExecuteReader(db)) {
			                if (!reader.Read() || reader.IsDBNull(0) || reader.IsDBNull(1) ||
			                    reader.IsDBNull(2) || reader.IsDBNull(3) || reader.IsDBNull(4) ||
			                    reader.IsDBNull(6) || reader.IsDBNull(7))
			                    throw new System.InvalidOperationException("Submitted lifecycle request is unavailable.");
			                requester=reader.GetGuid(0); contractId=reader.GetGuid(1);
			                vmId=reader.GetGuid(2); status=reader.GetGuid(3); version=reader.GetGuid(4);
			                action=reader.IsDBNull(5) ? "" : reader.GetString(5);
			                details=reader.GetString(6); submitted=reader.GetDateTime(7);
			                increase=reader.IsDBNull(8)?0:reader.GetDecimal(8);
			                reduction=reader.IsDBNull(9)?0:reader.GetDecimal(9);
			            }
			            if (status != new System.Guid("413c2c0c-63c6-49c1-8589-4923ced10b56") ||
			                submitted == System.DateTime.MinValue ||
			                requester != initiatorContact ||
			                (action!="upgrade" && action!="downgrade" && action!="terminate") ||
			                !details.Contains("\"origin\":\"VM_LIFECYCLE_V5_DRAFT\"") ||
			                !details.Contains("\"action\":\""+action+"\""))
			                throw new System.InvalidOperationException("Request is not an eligible submitted lifecycle draft.");
			            if (!Terrasoft.Configuration.UsrMCITDataScopeRuntime.ReadAuthorizedContractIds(principal).Contains(contractId) ||
			                !Terrasoft.Configuration.UsrMCITDataScopeRuntime.ReadAuthorizedOperationalRecordIds(principal,"UsrVMRequest").Contains(requestId) ||
			                !Terrasoft.Configuration.UsrMCITDataScopeRuntime.ReadAuthorizedOperationalRecordIds(principal,"UsrVirtualMachine").Contains(vmId) ||
			                (security.GetEntitySchemaRecordRightLevel(actor.Id,"UsrVirtualMachine",vmId) &
			                 Terrasoft.Core.DB.SchemaRecordRightLevels.CanRead) == 0)
			                throw new System.UnauthorizedAccessException("Request, contract or VM scope was revoked.");
			            var failedElement = action=="upgrade" ?
			                new System.Guid("249ccacd-b553-4c1d-9751-09f6a09e1c5a") :
			                action=="downgrade" ? new System.Guid("741d03fd-f71c-431f-bdaf-47a00b86c61e") :
			                new System.Guid("4bc95183-86b5-498f-b5f2-ae1488aa7282");
			            var compatibleFailure = new Terrasoft.Core.DB.CustomQuery(UserConnection, @"
			SELECT COUNT(*) FROM dbo.SysProcessLog p
			JOIN dbo.SysProcessEntity link ON link.SysProcessId=p.Id AND link.EntityId=@RequestId
			JOIN dbo.SysProcessElementLog step ON step.SysProcessId=p.Id
			WHERE p.Id=@Failed AND p.Name=N'MCIT VM Request Submission'
			 AND p.StatusId=@Error AND step.StatusId=@Error
			 AND step.SchemaElementUId=@Element
			 AND step.ErrorDescription LIKE N'%UserConnection.EnsureDBConnection%'")
			                .WithParameter("RequestId",requestId).WithParameter("Failed",failedId)
			                .WithParameter("Error",new System.Guid("f942c08d-b6e2-df11-971b-001d60e938c6"))
			                .WithParameter("Element",failedElement).ExecuteScalar<int>(db);
			            if (compatibleFailure != 1)
			                throw new System.InvalidOperationException("The linked failure is not the expected lifecycle review entry.");
			            var otherRuns = new Terrasoft.Core.DB.CustomQuery(UserConnection, @"
			SELECT COUNT(*) FROM dbo.SysProcessEntity link
			JOIN dbo.SysProcessLog p ON p.Id=link.SysProcessId
			WHERE link.EntityId=@RequestId AND p.Id<>@Failed AND p.Id<>@Current
			 AND p.CompleteDate IS NULL")
			                .WithParameter("RequestId",requestId).WithParameter("Failed",failedId)
			                .WithParameter("Current",recoveryInstance).ExecuteScalar<int>(db);
			            if (otherRuns != 0) throw new System.InvalidOperationException("Another request process is unfinished.");
			            int vmCount;
			            decimal currentPoints, currentCpu, currentRam, currentStorage;
			            using (var reader = new Terrasoft.Core.DB.CustomQuery(UserConnection, @"
			SELECT v.UsrAllocatedPoints,v.UsrCPU,v.UsrRAMGB,v.UsrStorageGB
			FROM dbo.UsrVirtualMachine v WITH(UPDLOCK,HOLDLOCK)
			JOIN dbo.UsrVMRequest r ON r.UsrTargetVirtualMachineId=v.Id
			JOIN dbo.UsrMCITContract c ON c.Id=r.UsrContractId
			WHERE r.Id=@RequestId AND v.Id=@Vm AND v.UsrContractId=@Contract
			 AND v.UsrProjectId=r.UsrProjectId AND v.UsrStatusId=@Active
			 AND c.UsrCurrencyId IS NOT NULL")
			                .WithParameter("RequestId",requestId).WithParameter("Vm",vmId)
			                .WithParameter("Contract",contractId)
			                .WithParameter("Active",new System.Guid("41bb88e4-90bf-4a7e-8544-0af669ab6cbe"))
			                .ExecuteReader(db)) {
			                vmCount=reader.Read()?1:0;
			                currentPoints=vmCount==1?reader.GetDecimal(0):0;
			                currentCpu=vmCount==1?System.Convert.ToDecimal(reader.GetValue(1)):0;
			                currentRam=vmCount==1?reader.GetDecimal(2):0;
			                currentStorage=vmCount==1?reader.GetDecimal(3):0;
			                if (vmCount==1 && reader.Read()) vmCount=2;
			            }
			            if (vmCount!=1) throw new System.InvalidOperationException("Existing VM or contract/project mapping changed.");
			            System.Func<string,decimal> oldSnapshot = key => {
			                var match=System.Text.RegularExpressions.Regex.Match(details,
			                    "\""+key+"\"\\s*:\\s*([0-9]+(?:\\.[0-9]+)?)");
			                decimal value;
			                if(!match.Success || !decimal.TryParse(match.Groups[1].Value,
			                    System.Globalization.NumberStyles.AllowDecimalPoint,
			                    System.Globalization.CultureInfo.InvariantCulture,out value))
			                    throw new System.InvalidOperationException("Original VM snapshot is missing.");
			                return value;
			            };
			            if (currentCpu!=oldSnapshot("currentCpu") ||
			                currentRam!=oldSnapshot("currentRam") ||
			                currentStorage!=oldSnapshot("currentStorage") ||
			                currentPoints!=oldSnapshot("currentPoints"))
			                throw new System.InvalidOperationException("VM changed since the lifecycle request was submitted.");
			            if (details.IndexOf("\"configId\":\""+version.ToString("D")+"\"",
			                    System.StringComparison.OrdinalIgnoreCase)<0 ||
			                (action=="upgrade" && increase!=oldSnapshot("points")))
			                throw new System.InvalidOperationException("Saved lifecycle configuration or point delta changed.");
			            var itemCount = new Terrasoft.Core.DB.CustomQuery(UserConnection, @"
			SELECT COUNT(*) FROM dbo.UsrVMRequestItem i WITH(UPDLOCK,HOLDLOCK)
			JOIN dbo.UsrVMRequest r ON r.Id=i.UsrRequestId
			JOIN dbo.UsrMCITContract c ON c.Id=r.UsrContractId
			JOIN dbo.UsrVirtualMachine v ON v.Id=r.UsrTargetVirtualMachineId
			WHERE i.UsrRequestId=@RequestId AND i.UsrConfigVersionId=@Version
			 AND i.UsrCurrencyId=c.UsrCurrencyId AND i.UsrCPU>0 AND i.UsrRAMGB>0
			 AND i.UsrStorageGB>0 AND i.UsrCPU=@Cpu AND i.UsrRAMGB=@Ram
			 AND i.UsrStorageGB=@Storage AND i.UsrTotalPointsSnapshot>0
			 AND i.UsrTotalPointsSnapshot=i.UsrBillableUnits*i.UsrPointsPerUnitSnapshot
			 AND i.UsrTotalAmountSnapshot=i.UsrBillableUnits*i.UsrAmountPerUnitSnapshot
			 AND i.UsrTotalAmountSnapshot>=0
			 AND ((@Action=N'upgrade' AND i.UsrTotalPointsSnapshot=v.UsrAllocatedPoints+r.UsrResizeAdditionalPointsPreview)
			      OR (@Action=N'downgrade' AND i.UsrTotalPointsSnapshot=v.UsrAllocatedPoints-r.UsrResizeReductionPointsPreview))
			")
			                .WithParameter("RequestId",requestId).WithParameter("Version",version)
			                .WithParameter("Action",action)
			                .WithParameter("Cpu",oldSnapshot("cpu"))
			                .WithParameter("Ram",oldSnapshot("ram"))
			                .WithParameter("Storage",oldSnapshot("storage")).ExecuteScalar<int>(db);
			            var allItems = new Terrasoft.Core.DB.CustomQuery(UserConnection,
			                "SELECT COUNT(*) FROM dbo.UsrVMRequestItem WITH(UPDLOCK,HOLDLOCK) WHERE UsrRequestId=@RequestId")
			                .WithParameter("RequestId",requestId).ExecuteScalar<int>(db);
			            if (action=="terminate" ? (allItems!=0 || increase!=0 || reduction!=0) :
			                (allItems!=1 || itemCount!=1 ||
			                 (action=="upgrade" ? (increase<=0 || reduction!=0) : (reduction<=0 || increase!=0))))
			                throw new System.InvalidOperationException("Lifecycle item or pricing snapshots are inconsistent.");
			            var badAddOns = new Terrasoft.Core.DB.CustomQuery(UserConnection, @"
			SELECT COUNT(*) FROM dbo.UsrVMRequestItemAddOn a WITH(UPDLOCK,HOLDLOCK)
			JOIN dbo.UsrVMRequestItem i ON i.Id=a.UsrRequestItemId
			LEFT JOIN dbo.UsrConfigAddOnRate rate ON rate.Id=a.UsrConfigAddOnRateId
			WHERE i.UsrRequestId=@RequestId AND
			 (a.UsrConfigAddOnRateId IS NULL OR rate.Id IS NULL
			  OR a.UsrConfigVersionId<>i.UsrConfigVersionId
			  OR a.UsrCurrencyId<>i.UsrCurrencyId
			  OR a.UsrQuantity<=0 OR a.UsrUnitPriceSnapshot<0
			  OR a.UsrTotalAmountSnapshot<>a.UsrQuantity*a.UsrUnitPriceSnapshot)")
			                .WithParameter("RequestId",requestId).ExecuteScalar<int>(db);
			            if (badAddOns!=0)
			                throw new System.InvalidOperationException("Saved add-on price snapshots are inconsistent.");
			            var prior = new Terrasoft.Core.DB.CustomQuery(UserConnection, @"
			SELECT (SELECT COUNT(*) FROM dbo.UsrRequestApproval WITH(UPDLOCK,HOLDLOCK) WHERE UsrRequestId=@RequestId)
			 +(SELECT COUNT(*) FROM dbo.UsrPointTransaction WITH(UPDLOCK,HOLDLOCK) WHERE UsrRequestId=@RequestId)
			 +(SELECT COUNT(*) FROM dbo.UsrFinancialTransaction WITH(UPDLOCK,HOLDLOCK) WHERE UsrRequestId=@RequestId)
			 +(SELECT COUNT(*) FROM dbo.UsrVirtualMachine WHERE UsrSourceRequestItemId IN
			    (SELECT Id FROM dbo.UsrVMRequestItem WHERE UsrRequestId=@RequestId))")
			                .WithParameter("RequestId",requestId).ExecuteScalar<int>(db);
			            if (prior!=0) throw new System.InvalidOperationException("Prior approval, posting or VM creation prevents recovery.");
			            var queuedDispatch = new Terrasoft.Core.DB.CustomQuery(UserConnection,
			                "SELECT COUNT(*) FROM dbo.UsrMCITLifecycleApprovalOutbox WITH(UPDLOCK,HOLDLOCK) WHERE UsrRequestId=@RequestId")
			                .WithParameter("RequestId",requestId).ExecuteScalar<int>(db);
			            if (queuedDispatch!=0)
			                throw new System.InvalidOperationException("A durable approval dispatch exists for this request. Use its reconciliation path.");
			            db.CommitTransaction();
			            Set<bool>("RecoveryValidated",true);
			            Set<string>("RecoveryError","Recovery validated; lifecycle review may proceed.");
			        } catch { db.RollbackTransaction(); throw; }
			    }
			    }
			} catch (System.Exception ex) {
			    Set<bool>("RecoveryValidated",false);
			    Set<string>("RecoveryError",ex.Message);
			    global::Common.Logging.LogManager.GetLogger("UsrMCITSubmitVMRequest")
			        .Error("Lifecycle approval recovery denied: "+ex);
			}
			return true;
		}

		private bool ValidateLifecycleDispatchClaimExecute(ProcessExecutingContext context) {
			var requestId = Get<System.Guid>("DispatchRequestId");
			var token = Get<System.Guid>("DispatchClaimToken");
			var proof = Get<string>("DispatchProof");
			System.Guid executionId;
			if (context == null || context.Process == null ||
			    !System.Guid.TryParse(context.Process.InstanceUId, out executionId))
			    throw new System.UnauthorizedAccessException("Approval dispatch execution cannot be verified.");
			Terrasoft.Configuration.UsrMCITLifecycleApprovalDispatch.VerifyClaim(
			    UserConnection, executionId, requestId, token, proof);
			return true;
		}

		#endregion

	}

	#endregion

}

