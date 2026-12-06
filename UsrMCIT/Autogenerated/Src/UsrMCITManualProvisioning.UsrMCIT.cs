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

	#region Class: UsrMCITManualProvisioningMethodsWrapper

	/// <exclude/>
	public class UsrMCITManualProvisioningMethodsWrapper : ProcessModel
	{

		public UsrMCITManualProvisioningMethodsWrapper(Process process)
			: base(process) {
			AddScriptTaskMethod("CommitApprovedProvisioningExecute", CommitApprovedProvisioningExecute);
			AddScriptTaskMethod("RetryApprovedCommitmentExecute", RetryApprovedCommitmentExecute);
			AddScriptTaskMethod("CommitApprovedExistingVMResizeExecute", CommitApprovedExistingVMResizeExecute);
			AddScriptTaskMethod("ValidateProvisioningRecoveryExecute", ValidateProvisioningRecoveryExecute);
			AddScriptTaskMethod("ApplyApprovedDowngradeRestorationExecute", ApplyApprovedDowngradeRestorationExecute);
			AddScriptTaskMethod("CommitApprovedLifecycleUpgradeExecute", CommitApprovedLifecycleUpgradeExecute);
			AddScriptTaskMethod("FinalizeApprovedTerminationExecute", FinalizeApprovedTerminationExecute);
			AddScriptTaskMethod("RecoverApprovedLifecycleUpgradeExecute", RecoverApprovedLifecycleUpgradeExecute);
			AddScriptTaskMethod("ScriptTask1Execute", ScriptTask1Execute);
			AddScriptTaskMethod("ActivityUserTask1Execute", ActivityUserTask1Execute);
			AddScriptTaskMethod("ScriptTask2Execute", ScriptTask2Execute);
			AddScriptTaskMethod("ScriptTask3Execute", ScriptTask3Execute);
			AddScriptTaskMethod("ValidateTerminationRecoveryExecute", ValidateTerminationRecoveryExecute);
			AddScriptTaskMethod("ScriptTask4Execute", ScriptTask4Execute);
		}

		#region Methods: Private

		private bool CommitApprovedProvisioningExecute(ProcessExecutingContext context) {
			Set<bool>("CommitmentSucceeded", false);
			Set<string>("CommitmentError", "");
			
			try
			{
			    var requestId = Get<Guid>("ProvisioningRequestId");
			
			    var initiatorContact =
			        Get<Guid>("CommitmentInitiatorContact");
			
			    if (requestId == Guid.Empty)
			    {
			        throw new InvalidOperationException(
			            "Provisioning request ID is missing.");
			    }
			
			    if (UserConnection.CurrentUser == null ||
			        initiatorContact == Guid.Empty ||
			        initiatorContact != UserConnection.CurrentUser.ContactId)
			    {
			        throw new UnauthorizedAccessException(
			            "Commitment initiator cannot be verified.");
			    }
			
			    var committed =
			        new Terrasoft.Configuration
			            .UsrMCITAtomicCommitmentService(UserConnection)
			            .CommitProvisionedRequest(
			                requestId,
			                initiatorContact);
			
			    Set<bool>("CommitmentSucceeded", committed);
			
			    if (!committed)
			    {
			        Set<string>("CommitmentError",
			            "Commitment unsuccessful. Safe retry required.");
			    }
			}
			catch (Exception ex)
			{
			    global::Common.Logging.LogManager
			        .GetLogger("UsrMCITManualProvisioning")
			        .Error("Atomic commitment rejected for request " +
			            Get<Guid>("ProvisioningRequestId") + ": " + ex);
			
			    Set<string>("CommitmentError",
			        "Posting failed; provisioning remains complete for safe retry.");
			}
			
			return true;
		}

		private bool RetryApprovedCommitmentExecute(ProcessExecutingContext context) {
			Set<bool>("RetryCommitmentSucceeded", false);
			
			try
			{
			    var requestId = Get<Guid>("RetryRequestId");
			
			    var initiatorContact =
			        Get<Guid>("CommitmentInitiatorContact");
			
			    if (requestId == Guid.Empty)
			    {
			        throw new InvalidOperationException(
			            "Retry request ID is missing.");
			    }
			
			    if (UserConnection.CurrentUser == null ||
			        initiatorContact == Guid.Empty ||
			        initiatorContact != UserConnection.CurrentUser.ContactId)
			    {
			        throw new UnauthorizedAccessException(
			            "Commitment initiator cannot be verified.");
			    }
			
			    var committed =
			        new Terrasoft.Configuration
			            .UsrMCITAtomicCommitmentService(UserConnection)
			            .CommitProvisionedRequest(
			                requestId,
			                initiatorContact);
			
			    Set<bool>("RetryCommitmentSucceeded", committed);
			}
			catch (Exception ex)
			{
			    global::Common.Logging.LogManager
			        .GetLogger("UsrMCITManualProvisioning")
			        .Error("Atomic commitment retry rejected for request " +
			            Get<Guid>("RetryRequestId") + ": " + ex);
			}
			
			return true;
		}

		private bool CommitApprovedExistingVMResizeExecute(ProcessExecutingContext context) {
			Set<bool>("RetryCommitmentSucceeded", false);
			Set<string>("CommitmentError", string.Empty);
			try {
			    var requestId=Get<Guid>("RetryRequestId");
			    var allowedContractId=Get<Guid>("AllowedResizeTestContractId");
			    Guid instanceId;
			    if(requestId==Guid.Empty || allowedContractId==Guid.Empty ||
			       context==null || context.Process==null ||
			       !Guid.TryParse(context.Process.InstanceUId,out instanceId) ||
			       instanceId==Guid.Empty || UserConnection.CurrentUser==null)
			        throw new UnauthorizedAccessException("Resize execution identity cannot be verified.");
			    Guid ownerId;
			    string ownerName;
			    Guid contractId=Guid.Empty,vmId=Guid.Empty,itemId=Guid.Empty;
			    decimal additional=0,reduction=0;
			    using(var db=UserConnection.EnsureDBConnection()) {
			        ownerId=new Terrasoft.Core.DB.CustomQuery(UserConnection,
			            "SELECT OwnerId FROM dbo.SysProcessLog WHERE Id=@Id")
			            .WithParameter("Id",instanceId).ExecuteScalar<Guid>(db);
			        if(ownerId==Guid.Empty || new Terrasoft.Core.DB.CustomQuery(UserConnection,
			            "SELECT COUNT(*) FROM dbo.SysAdminUnit WHERE ContactId=@Owner AND Active=1 AND SysAdminUnitTypeValue=4")
			            .WithParameter("Owner",ownerId).ExecuteScalar<int>(db)!=1)
			            throw new UnauthorizedAccessException("Active process owner identity is unavailable.");
			        ownerName=new Terrasoft.Core.DB.CustomQuery(UserConnection,
			            "SELECT Name FROM dbo.SysAdminUnit WHERE ContactId=@Owner AND Active=1 AND SysAdminUnitTypeValue=4")
			            .WithParameter("Owner",ownerId).ExecuteScalar<string>(db);
			        using(var reader=new Terrasoft.Core.DB.CustomQuery(UserConnection,"SELECT r.UsrContractId,r.UsrTargetVirtualMachineId, r.UsrResizeAdditionalPointsPreview,r.UsrResizeReductionPointsPreview,i.Id FROM dbo.UsrVMRequest r JOIN dbo.UsrVMRequestItem i ON i.UsrRequestId=r.Id WHERE r.Id=@RequestId AND r.UsrTargetVirtualMachineId IS NOT NULL AND r.UsrTargetVirtualMachineId<>@Zero AND (SELECT COUNT(*) FROM dbo.UsrVMRequestItem WHERE UsrRequestId=r.Id)=1")
			            .WithParameter("RequestId",requestId)
			            .WithParameter("Zero",Guid.Empty).ExecuteReader(db)) {
			            if(!reader.Read() || reader.IsDBNull(0) || reader.IsDBNull(1) ||
			               reader.IsDBNull(2) || reader.IsDBNull(3) || reader.IsDBNull(4))
			                throw new InvalidOperationException("Exactly one existing VM request item is required.");
			            contractId=reader.GetGuid(0);vmId=reader.GetGuid(1);
			            additional=reader.GetDecimal(2);reduction=reader.GetDecimal(3);
			            itemId=reader.GetGuid(4);
			        }
			    }
			    if(string.IsNullOrWhiteSpace(ownerName) || allowedContractId!=contractId)
			        throw new UnauthorizedAccessException("Resize owner or isolated contract mismatch.");
			    using(var initiator=new Terrasoft.Core.UserConnection(UserConnection.AppConnection)) {
			        initiator.Initialize();
			        initiator.Login(ownerName,System.TimeZoneInfo.Utc,false);
			        if(initiator.CurrentUser==null || initiator.CurrentUser.ContactId!=ownerId)
			            throw new UnauthorizedAccessException("Process owner login did not match the recorded initiator.");
			        var service=new Terrasoft.Configuration.UsrMCITAtomicCommitmentService(initiator);
			        bool done;
			        if(additional>0 && reduction==0)
			            done=service.CommitApprovedResize(requestId,ownerId,vmId,itemId,
			                allowedContractId,Get<bool>("ResizeMonetaryPostingEnabled"));
			        else if(reduction>0 && additional==0)
			            done=service.ApplyApprovedDowngrade(requestId,ownerId,vmId,itemId,
			                allowedContractId,Get<bool>("DowngradeRestorationEnabled"));
			        else
			            throw new InvalidOperationException("Approved upgrade or downgrade preview is required.");
			        Set<bool>("RetryCommitmentSucceeded",done);
			    }
			} catch(Exception ex) {
			    Set<string>("CommitmentError", ex.Message);
			    global::Common.Logging.LogManager.GetLogger("UsrMCITManualProvisioning")
			        .Error("Existing-VM resize retry rejected for request "+
			            Get<Guid>("RetryRequestId")+": "+ex);
			}
			return true;
		}

		private bool ValidateProvisioningRecoveryExecute(ProcessExecutingContext context) {
			Set<bool>("RecoveryValidated", false);
			Set<string>("RecoveryError", string.Empty);
			var requestId = Get<Guid>("RecoveryRequestId");
			var allowedRequest = new Guid("0A539C8B-3099-4F4F-8CDE-8F819577E668");
			var allowedContract = new Guid("753D448E-06C8-41BA-B8DF-61B39ADE71B7");
			Guid processId;
			if (!Get<bool>("EnableProvisioningRecovery") || requestId != allowedRequest ||
			    context == null || context.Process == null ||
			    !Guid.TryParse(context.Process.InstanceUId, out processId) || processId == Guid.Empty) {
			    Set<string>("RecoveryError", "Recovery is disabled or the request is outside the isolated test scope.");
			    return true;
			}
			try {
			    using (var db = UserConnection.EnsureDBConnection()) {
			        db.StartTransaction(System.Data.IsolationLevel.Serializable);
			        try {
			            var actorContact = Get<Guid>("InitiatorContact");
			            if (actorContact == Guid.Empty || UserConnection.CurrentUser == null ||
			                UserConnection.CurrentUser.ContactId != actorContact)
			                throw new UnauthorizedAccessException("Recovery initiator cannot be verified.");
			            var actorUser = UserConnection.CurrentUser.Id;
			            var activeUsers = new Terrasoft.Core.DB.CustomQuery(UserConnection,
			                "SELECT COUNT(*) FROM dbo.SysAdminUnit WHERE Id=@UserId AND ContactId=@ContactId AND Active=1")
			                .WithParameter("UserId", actorUser).WithParameter("ContactId", actorContact)
			                .ExecuteScalar<int>(db);
			            if (activeUsers != 1) throw new UnauthorizedAccessException("Recovery initiator is not an active user.");
			            Terrasoft.Configuration.UsrMCITScreenAccess.Demand(UserConnection, "REQUEST_QUEUE", "Edit");
			            var security = UserConnection.DBSecurityEngine;
			            if ((security.GetEntitySchemaOperationsRightLevel(actorUser, "UsrVMRequest") &
			                Terrasoft.Core.DB.SchemaOperationRightLevels.CanEdit) == 0 ||
			                (security.GetEntitySchemaRecordRightLevel(actorUser, "UsrVMRequest", requestId) &
			                Terrasoft.Core.DB.SchemaRecordRightLevels.CanEdit) == 0)
			                throw new UnauthorizedAccessException("Request edit access denied.");
			            var lockResult = new Terrasoft.Core.DB.CustomQuery(UserConnection,
			                "DECLARE @r int; EXEC @r=sys.sp_getapplock @Resource=@LockName,@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=15000; SELECT @r")
			                .WithParameter("LockName", "MCIT-Provision-Recover-" + requestId)
			                .ExecuteScalar<int>(db);
			            if (lockResult < 0) throw new InvalidOperationException("Recovery lock unavailable.");
			            Guid contractId = Guid.Empty, statusId = Guid.Empty;
			            using (var reader = new Terrasoft.Core.DB.CustomQuery(UserConnection,
			                "SELECT UsrContractId,UsrStatusId FROM dbo.UsrVMRequest WITH (UPDLOCK,HOLDLOCK) WHERE Id=@RequestId AND UsrTargetVirtualMachineId IS NULL")
			                .WithParameter("RequestId", requestId).ExecuteReader(db)) {
			                if (!reader.Read() || reader.IsDBNull(0) || reader.IsDBNull(1))
			                    throw new InvalidOperationException("Request is not eligible for new VM provisioning.");
			                contractId = reader.GetGuid(0); statusId = reader.GetGuid(1);
			            }
			            if (contractId != allowedContract ||
			                !Terrasoft.Configuration.UsrMCITDataScopeRuntime.ReadAuthorizedContractIds(UserConnection).Contains(contractId))
			                throw new UnauthorizedAccessException("Recovery contract scope denied.");
			            if (statusId != new Guid("d16b6935-b617-41c3-9acd-08b4034ab2a8"))
			                throw new InvalidOperationException("Recovery requires Pending Provisioning.");
			            var approved = new Terrasoft.Core.DB.CustomQuery(UserConnection, @"
			WITH latest AS (
			 SELECT UsrStageId,UsrDecisionId,UsrIsCompleted,UsrDecidedById,
			 ROW_NUMBER() OVER(PARTITION BY UsrStageId ORDER BY UsrReviewRound DESC,UsrDecidedOn DESC,Id DESC) rn
			 FROM dbo.UsrRequestApproval WITH (UPDLOCK,HOLDLOCK)
			 WHERE UsrRequestId=@RequestId AND UsrStageId IN (@Finance,@Technical))
			SELECT COUNT(*) FROM latest WHERE rn=1 AND UsrIsCompleted=1
			 AND UsrDecisionId=@Approved AND UsrDecidedById IS NOT NULL")
			                .WithParameter("RequestId",requestId)
			                .WithParameter("Finance",new Guid("a7999b08-2803-4b7c-b381-d66b99089cea"))
			                .WithParameter("Technical",new Guid("49f3c5d8-4ffa-452f-872e-63309e4fcafa"))
			                .WithParameter("Approved",new Guid("4e327a21-b74e-4a0f-8c7c-06d4da404c43"))
			                .ExecuteScalar<int>(db);
			            if (approved != 2) throw new InvalidOperationException("Both current approvals are required.");
			            var existing = new Terrasoft.Core.DB.CustomQuery(UserConnection, @"
			SELECT
			 (SELECT COUNT(*) FROM dbo.UsrVMRequestItem i WITH (UPDLOCK,HOLDLOCK) WHERE i.UsrRequestId=@RequestId),
			 (SELECT COUNT(*) FROM dbo.UsrVirtualMachine v JOIN dbo.UsrVMRequestItem i ON i.Id=v.UsrSourceRequestItemId WHERE i.UsrRequestId=@RequestId),
			 (SELECT COUNT(*) FROM dbo.UsrPointTransaction WHERE UsrRequestId=@RequestId),
			 (SELECT COUNT(*) FROM dbo.UsrFinancialTransaction WHERE UsrRequestId=@RequestId)")
			                .WithParameter("RequestId",requestId);
			            using (var reader = existing.ExecuteReader(db)) {
			                if (!reader.Read() || reader.GetInt32(0)!=1 || reader.GetInt32(1)!=0 ||
			                    reader.GetInt32(2)!=0 || reader.GetInt32(3)!=0)
			                    throw new InvalidOperationException("Recovery requires one unprovisioned item and no prior commitment.");
			            }
			            var otherRuns = new Terrasoft.Core.DB.CustomQuery(UserConnection, @"
			SELECT COUNT(*) FROM dbo.SysProcessEntity e JOIN dbo.SysProcessLog p ON p.Id=e.SysProcessId
			WHERE e.EntityId=@RequestId AND p.Id<>@InstanceId AND p.CompleteDate IS NULL
			")
			                .WithParameter("RequestId",requestId).WithParameter("InstanceId",processId)
			                .ExecuteScalar<int>(db);
			            if (otherRuns != 0) throw new InvalidOperationException("Another provisioning execution is active.");
			            var claimed = new Terrasoft.Core.DB.Update(UserConnection,"UsrVMRequest")
			                .Set("UsrStatusId",Terrasoft.Core.DB.Column.Parameter(new Guid("6a672c37-8140-45c6-aea7-a2e82a7e55e3")))
			                .Where("Id").IsEqual(Terrasoft.Core.DB.Column.Parameter(requestId))
			                .And("UsrStatusId").IsEqual(Terrasoft.Core.DB.Column.Parameter(statusId))
			                .Execute(db);
			            if (claimed != 1) throw new InvalidOperationException("Recovery request was claimed concurrently.");
			            db.CommitTransaction();
			            Set<bool>("RecoveryValidated",true);
			        } catch { db.RollbackTransaction(); throw; }
			    }
			} catch(Exception ex) {
			    Set<string>("RecoveryError",ex.Message);
			    global::Common.Logging.LogManager.GetLogger("UsrMCITManualProvisioning").Error("Recovery validation rejected: "+ex);
			}
			return true;
		}

		private bool ApplyApprovedDowngradeRestorationExecute(ProcessExecutingContext context) {
			var requestId=Get<System.Guid>("ProvisioningRequestId");
			if(requestId==System.Guid.Empty) throw new System.InvalidOperationException("Approved downgrade request is missing.");
			System.Guid vmId=System.Guid.Empty,itemId=System.Guid.Empty,requester=System.Guid.Empty;
			string login=null;
			using(var db=UserConnection.EnsureDBConnection())
			using(var reader=new Terrasoft.Core.DB.CustomQuery(UserConnection,@"
			SELECT r.UsrTargetVirtualMachineId,i.Id,r.UsrRequesterId,u.Name
			FROM dbo.UsrVMRequest r
			JOIN dbo.UsrVMRequestItem i ON i.UsrRequestId=r.Id
			JOIN dbo.SysAdminUnit u ON u.ContactId=r.UsrRequesterId
			 AND u.Active=1 AND u.SysAdminUnitTypeValue=4
			WHERE r.Id=@RequestId AND r.UsrLifecycleAction=N'downgrade'
			 AND (SELECT COUNT(*) FROM dbo.UsrVMRequestItem WHERE UsrRequestId=r.Id)=1")
			 .WithParameter("RequestId",requestId).ExecuteReader(db)) {
			 if(!reader.Read() || reader.IsDBNull(0) || reader.IsDBNull(1) ||
			    reader.IsDBNull(2) || reader.IsDBNull(3))
			  throw new System.UnauthorizedAccessException("Downgrade requester or item cannot be verified.");
			 vmId=reader.GetGuid(0);itemId=reader.GetGuid(1);
			 requester=reader.GetGuid(2);login=reader.GetString(3);
			 if(reader.Read()) throw new System.InvalidOperationException("Ambiguous downgrade requester.");
			}
			using(var actor=new Terrasoft.Core.UserConnection(UserConnection.AppConnection)) {
			 actor.Initialize();
			 actor.Login(login,System.TimeZoneInfo.Utc,false);
			 if(actor.CurrentUser==null || actor.CurrentUser.ContactId!=requester ||
			    !new Terrasoft.Configuration.UsrMCITApprovedDowngradeRestorationService(actor)
			      .Apply(requestId,vmId,itemId,requester))
			  throw new System.InvalidOperationException("Approved downgrade restoration failed.");
			}
			return true;
		}

		private bool CommitApprovedLifecycleUpgradeExecute(ProcessExecutingContext context) {
			var requestId=Get<System.Guid>("ProvisioningRequestId");
			if(requestId==System.Guid.Empty) throw new System.InvalidOperationException("Approved upgrade request is missing.");
			System.Guid vmId=System.Guid.Empty,itemId=System.Guid.Empty,requester=System.Guid.Empty,contractId=System.Guid.Empty;
			string login=null;
			using(var db=UserConnection.EnsureDBConnection())
			using(var reader=new Terrasoft.Core.DB.CustomQuery(UserConnection,@"
			SELECT r.UsrTargetVirtualMachineId,i.Id,r.UsrRequesterId,u.Name,r.UsrContractId
			FROM dbo.UsrVMRequest r
			JOIN dbo.UsrVMRequestItem i ON i.UsrRequestId=r.Id
			JOIN dbo.SysAdminUnit u ON u.ContactId=r.UsrRequesterId
			 AND u.Active=1 AND u.SysAdminUnitTypeValue=4
			WHERE r.Id=@RequestId AND r.UsrLifecycleAction=N'upgrade'
			 AND (SELECT COUNT(*) FROM dbo.UsrVMRequestItem WHERE UsrRequestId=r.Id)=1")
			 .WithParameter("RequestId",requestId).ExecuteReader(db)) {
			if (!reader.Read() ||
			    reader.IsDBNull(0) ||
			    reader.IsDBNull(1) ||
			    reader.IsDBNull(2) ||
			    reader.IsDBNull(3) ||
			    reader.IsDBNull(4))
			    throw new System.UnauthorizedAccessException("Upgrade requester or item cannot be verified.");
			 vmId=reader.GetGuid(0);itemId=reader.GetGuid(1);
			 requester=reader.GetGuid(2);login=reader.GetString(3);contractId=reader.GetGuid(4);
			 if(reader.Read()) throw new System.InvalidOperationException("Ambiguous upgrade requester.");
			}
			using(var actor=new Terrasoft.Core.UserConnection(UserConnection.AppConnection)) {
			 actor.Initialize();
			 actor.Login(login,System.TimeZoneInfo.Utc,false);
			 if(actor.CurrentUser==null || actor.CurrentUser.ContactId!=requester ||
			    !new Terrasoft.Configuration.UsrMCITAtomicCommitmentService(actor)
			      .CommitApprovedLifecycleUpgrade(requestId,requester,vmId,itemId,contractId))
			  throw new System.InvalidOperationException("Approved upgrade commitment failed.");
			}
			return true;
		}

		private bool FinalizeApprovedTerminationExecute(ProcessExecutingContext context) {
			var requestId=Get<System.Guid>("ProvisioningRequestId");
			if(requestId==System.Guid.Empty) throw new System.InvalidOperationException("Approved termination request is missing.");
			var pending=new System.Guid("d16b6935-b617-41c3-9acd-08b4034ab2a8");
			var completed=new System.Guid("6fd13800-6f13-4515-b803-8b86d4a5ee6d");
			using(var db=UserConnection.EnsureDBConnection()) {
			 db.StartTransaction(System.Data.IsolationLevel.Serializable);
			 try {
			  var lockResult=new Terrasoft.Core.DB.CustomQuery(UserConnection,
			   "DECLARE @Result int; EXEC @Result=sys.sp_getapplock @Resource=@Resource,@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=15000; SELECT @Result")
			   .WithParameter("Resource","MCIT-LifecycleTermination-"+requestId).ExecuteScalar<int>(db);
			  if(lockResult<0) throw new System.InvalidOperationException("Termination completion is busy.");
			  var request=UserConnection.EntitySchemaManager.GetInstanceByName("UsrVMRequest").CreateEntity(UserConnection);
			  request.UseAdminRights=false;
			  if(!request.FetchFromDB(requestId,false) ||
			     request.GetTypedColumnValue<System.Guid>("UsrStatusId")!=pending ||
			     request.GetTypedColumnValue<string>("UsrLifecycleAction")!="terminate" ||
			     !(request.GetTypedColumnValue<string>("UsrLifecycleDetails")??"").Contains("\"origin\":\"VM_LIFECYCLE_V5_DRAFT\""))
			   throw new System.InvalidOperationException("Termination request is not in approved execution.");
			  var vmId=request.GetTypedColumnValue<System.Guid>("UsrTargetVirtualMachineId");
			  var contractId=request.GetTypedColumnValue<System.Guid>("UsrContractId");
			  if(vmId==System.Guid.Empty || contractId==System.Guid.Empty)
			   throw new System.InvalidOperationException("Termination VM or contract is missing.");
			  var confirmed=new Terrasoft.Core.DB.CustomQuery(UserConnection,@"
			SELECT COUNT(*) FROM dbo.UsrVirtualMachine v WITH(UPDLOCK,HOLDLOCK)
			WHERE v.Id=@VmId AND v.UsrContractId=@ContractId
			AND v.UsrStatusId=@Terminated
			AND v.UsrDecommissionConfirmed=1
			AND v.UsrAllocatedPoints=0
			AND (
			    SELECT COUNT(*)
			    FROM dbo.UsrVMRequestItem
			    WHERE UsrRequestId=@RequestId
			)=0
			
			AND EXISTS (
			    SELECT 1
			    FROM dbo.UsrMCITTerminationConfirmation c
			    JOIN dbo.Activity a ON a.Id=c.UsrActivityId
			    WHERE c.UsrRequestId=@RequestId
			    AND c.UsrVirtualMachineId=v.Id
			    AND c.UsrState=N'Processed'
			    AND c.UsrConfirmedById IS NOT NULL
			    AND c.UsrConfirmedOn IS NOT NULL
			    AND a.UsrMCITVMRequestId=@RequestId
			    AND a.UsrMCITConfirmationActorId=c.UsrConfirmedById
			    AND a.UsrMCITConfirmationOn=c.UsrConfirmedOn
			    AND a.StatusId='4BDBB88F-58E6-DF11-971B-001D60E938C6'
			    AND a.ResultId='632AFDD2-F616-4EA6-87D2-8ED38EED8AFF'
			)
			 AND EXISTS(SELECT 1 FROM dbo.UsrPointTransaction t WITH(UPDLOCK,HOLDLOCK)
			  WHERE t.UsrVirtualMachineId=v.Id AND t.UsrContractId=v.UsrContractId
			  AND t.UsrTransactionTypeId=@Restoration
			  AND t.UsrName=@Operation)")
			   .WithParameter("VmId",vmId).WithParameter("ContractId",contractId)
			   .WithParameter("RequestId",requestId)
			   .WithParameter("Terminated",new System.Guid("8e596e69-3281-447f-ab09-13bb75309260"))
			   .WithParameter("Restoration",new System.Guid("65a9c955-4b2a-4e70-9bac-4af75f1e0aed"))
			   .WithParameter("Operation","MCIT-VM-TERMINATE-"+vmId).ExecuteScalar<int>(db);
			  if(confirmed!=1) throw new System.InvalidOperationException("Operator confirmation and atomic termination restoration are not complete.");
			  var approvals=new Terrasoft.Core.DB.CustomQuery(UserConnection,@"
			WITH latest AS (
			 SELECT UsrStageId,UsrDecisionId,UsrIsCompleted,UsrDecidedById,
			 ROW_NUMBER() OVER(PARTITION BY UsrStageId ORDER BY UsrReviewRound DESC,UsrDecidedOn DESC,Id DESC) rn
			 FROM dbo.UsrRequestApproval WITH(UPDLOCK,HOLDLOCK)
			 WHERE UsrRequestId=@RequestId AND UsrStageId IN(@Finance,@Technical))
			SELECT COUNT(*) FROM latest WHERE rn=1 AND UsrIsCompleted=1
			 AND UsrDecisionId=@Approved AND UsrDecidedById IS NOT NULL")
			   .WithParameter("RequestId",requestId)
			   .WithParameter("Finance",new System.Guid("a7999b08-2803-4b7c-b381-d66b99089cea"))
			   .WithParameter("Technical",new System.Guid("49f3c5d8-4ffa-452f-872e-63309e4fcafa"))
			   .WithParameter("Approved",new System.Guid("4e327a21-b74e-4a0f-8c7c-06d4da404c43"))
			   .ExecuteScalar<int>(db);
			  if(approvals!=2) throw new System.InvalidOperationException("Termination approvals are missing.");
			  request.SetColumnValue("UsrStatusId",completed);
			  using(Terrasoft.Configuration.UsrVMLifecycleV5DraftGuard.AuthorizeWorkflowTransition(requestId,pending,completed))
			   if(!request.Save()) throw new System.InvalidOperationException("Termination request completion failed.");
			  db.CommitTransaction();
			 } catch {db.RollbackTransaction();throw;}
			}
			return true;
		}

		private bool RecoverApprovedLifecycleUpgradeExecute(ProcessExecutingContext context) {
			var requestId=Get<System.Guid>("LifecycleUpgradeRecoveryRequestId");
			if(requestId==System.Guid.Empty || !Get<bool>("EnableLifecycleUpgradeCommitRecovery") ||
			   Get<bool>("EnableProvisioningRecovery") ||
			   UserConnection.CurrentUser==null ||
			   UserConnection.CurrentUser.ContactId==System.Guid.Empty)
			    throw new System.UnauthorizedAccessException("Lifecycle recovery entry is unavailable.");
			var contact=UserConnection.CurrentUser.ContactId;
			System.Guid vmId=System.Guid.Empty,itemId=System.Guid.Empty,contractId=System.Guid.Empty;
			using(var db=UserConnection.EnsureDBConnection()) {
			    using(var reader=new Terrasoft.Core.DB.CustomQuery(UserConnection,@"
			SELECT r.UsrTargetVirtualMachineId,i.Id,r.UsrContractId
			FROM dbo.UsrVMRequest r JOIN dbo.UsrVMRequestItem i ON i.UsrRequestId=r.Id
			WHERE r.Id=@Request AND r.UsrRequesterId=@Contact
			 AND r.UsrLifecycleAction=N'upgrade'
			 AND r.UsrStatusId=@Pending AND r.UsrSubmittedOn IS NOT NULL
			 AND i.UsrProvisioningStatusId IS NULL
			 AND (SELECT COUNT(*) FROM dbo.UsrVMRequestItem WHERE UsrRequestId=r.Id)=1
			 AND EXISTS (
			 SELECT 1 FROM dbo.SysProcessEntity link
			 JOIN dbo.SysProcessLog p ON p.Id=link.SysProcessId
			 JOIN dbo.SysSchema s ON s.Id=p.SysSchemaId
			 JOIN dbo.SysProcessElementLog confirmed ON confirmed.SysProcessId=p.Id
			 JOIN dbo.SysProcessElementLog failed ON failed.SysProcessId=p.Id
			 WHERE link.EntityId=r.Id AND s.UId=@ProcessSchema AND p.CreatedById=@Contact
			 AND confirmed.SchemaElementUId=@ConfirmedElement AND confirmed.StatusId=@Completed
			 AND failed.SchemaElementUId=@CommitElement AND failed.StatusId=@Failed
			 AND failed.CreatedOn>=confirmed.CreatedOn)")
			      .WithParameter("Request",requestId).WithParameter("Contact",contact)
			      .WithParameter("Pending",new System.Guid("d16b6935-b617-41c3-9acd-08b4034ab2a8"))
			      .WithParameter("ProcessSchema",new System.Guid("0085c37f-a9d8-4df9-9f99-77eda2f3a3c9"))
			      .WithParameter("ConfirmedElement",new System.Guid("ec090c45-7413-44d2-9bd0-12e855ec727d"))
			      .WithParameter("CommitElement",new System.Guid("ebdd2f5d-b954-420a-b2c6-6bdc427c4952"))
			      .WithParameter("Completed",new System.Guid("815c9586-b6e2-df11-971b-001d60e938c6"))
			      .WithParameter("Failed",new System.Guid("f942c08d-b6e2-df11-971b-001d60e938c6"))
			      .ExecuteReader(db)) {
			       if(!reader.Read() || reader.IsDBNull(0) || reader.IsDBNull(1) || reader.IsDBNull(2))
			          throw new System.UnauthorizedAccessException("No confirmed, failed lifecycle upgrade is eligible for recovery.");
			       vmId=reader.GetGuid(0);itemId=reader.GetGuid(1);contractId=reader.GetGuid(2);
			       if(reader.Read()) throw new System.InvalidOperationException("Lifecycle recovery request has ambiguous items.");
			    }
			}
			if(!new Terrasoft.Configuration.UsrMCITAtomicCommitmentService(UserConnection)
			      .CommitApprovedLifecycleUpgrade(requestId,contact,vmId,itemId,contractId))
			    throw new System.InvalidOperationException("Approved lifecycle upgrade recovery did not commit.");
			return true;
		}

		private bool ScriptTask1Execute(ProcessExecutingContext context) {
			var requestId = Get<System.Guid>(
			    "LifecycleDowngradeRecoveryRequestId");
			
			var allowedRequest = new System.Guid(
			    "F580EA9F-6705-A268-873F-6491FAB8A5BE");
			
			var failedProcess = new System.Guid(
			    "04C1C9AE-04F9-457C-BCD4-3C36D18E468F");
			
			if (!Get<bool>("EnableLifecycleDowngradeRecovery") ||
			    Get<bool>("EnableProvisioningRecovery") ||
			    Get<bool>("EnableLifecycleUpgradeCommitRecovery") ||
			    requestId != allowedRequest ||
			    UserConnection.CurrentUser == null ||
			    UserConnection.CurrentUser.ContactId == System.Guid.Empty)
			{
			    throw new System.UnauthorizedAccessException(
			        "Downgrade recovery entry is unavailable.");
			}
			
			if (Terrasoft.Configuration
			    .UsrMCITLifecycleApprovalDispatch
			    .IsEnabled(UserConnection))
			{
			    throw new System.InvalidOperationException(
			        "Disable the lifecycle dispatcher before recovery.");
			}
			
			var contact = UserConnection.CurrentUser.ContactId;
			
			System.Guid vmId = System.Guid.Empty;
			System.Guid itemId = System.Guid.Empty;
			
			using (var db = UserConnection.EnsureDBConnection())
			{
			    using (var reader =
			        new Terrasoft.Core.DB.CustomQuery(
			            UserConnection, @"
			
			SELECT r.UsrTargetVirtualMachineId, i.Id
			FROM dbo.UsrVMRequest r
			JOIN dbo.UsrVMRequestItem i
			    ON i.UsrRequestId = r.Id
			WHERE r.Id = @Request
			AND r.UsrRequesterId = @Contact
			AND r.UsrLifecycleAction = N'downgrade'
			AND r.UsrStatusId = @Pending
			AND r.UsrSubmittedOn IS NOT NULL
			AND ISNULL(r.UsrIsArchived,0) = 0
			
			AND r.UsrTargetVirtualMachineId = @Vm
			
			AND (
			    SELECT COUNT(*)
			    FROM dbo.UsrVMRequestItem
			    WHERE UsrRequestId = r.Id
			) = 1
			
			AND (
			    i.UsrProvisioningStatusId IS NULL
			    OR i.UsrProvisioningStatusId <> @Provisioned
			)
			
			AND EXISTS (
			    SELECT 1
			    FROM dbo.SysProcessEntity link
			    JOIN dbo.SysProcessLog p
			        ON p.Id = link.SysProcessId
			    JOIN dbo.SysSchema sc
			        ON sc.Id = p.SysSchemaId
			    JOIN dbo.SysProcessElementLog confirmed
			        ON confirmed.SysProcessId = p.Id
			    JOIN dbo.SysProcessElementLog failed
			        ON failed.SysProcessId = p.Id
			    WHERE link.EntityId = r.Id
			    AND p.Id = @FailedProcess
			    AND sc.UId = @ProcessSchema
			    AND p.CreatedById = @Contact
			    AND p.OwnerId = @Contact
			    AND p.StatusId = @Error
			    AND confirmed.SchemaElementUId = @ConfirmedElement
			    AND confirmed.StatusId = @Completed
			    AND confirmed.CompleteDate IS NOT NULL
			    AND failed.SchemaElementUId = @RestorationElement
			    AND failed.StatusId = @Error
			    AND failed.StartDate >= confirmed.CompleteDate
			)
			
			AND NOT EXISTS (
			    SELECT 1
			    FROM dbo.SysProcessEntity link
			    JOIN dbo.SysProcessLog p
			        ON p.Id = link.SysProcessId
			    WHERE link.EntityId = r.Id
			    AND p.CompleteDate IS NULL
			    AND p.Id <> @FailedProcess
			)
			
			AND NOT EXISTS (
			    SELECT 1
			    FROM dbo.UsrPointTransaction t
			    WHERE t.UsrRequestId = r.Id
			    OR t.UsrRequestItemId = i.Id
			)
			
			AND NOT EXISTS (
			    SELECT 1
			    FROM dbo.UsrFinancialTransaction t
			    WHERE t.UsrRequestId = r.Id
			    OR t.UsrRequestItemId = i.Id
			)")
			
			        .WithParameter("Request", requestId)
			        .WithParameter("Contact", contact)
			        .WithParameter("FailedProcess", failedProcess)
			
			        .WithParameter("Vm", new System.Guid(
			            "04D199AF-E37C-4D8E-9126-C70CEF71BFFC"))
			
			        .WithParameter("Pending", new System.Guid(
			            "D16B6935-B617-41C3-9ACD-08B4034AB2A8"))
			
			        .WithParameter("Provisioned", new System.Guid(
			            "BF38CE52-DD76-41F3-8338-A78B42C3DAA4"))
			
			        .WithParameter("ProcessSchema", new System.Guid(
			            "0085C37F-A9D8-4DF9-9F99-77EDA2F3A3C9"))
			
			        .WithParameter("ConfirmedElement", new System.Guid(
			            "EC090C45-7413-44D2-9BD0-12E855EC727D"))
			
			        .WithParameter("RestorationElement", new System.Guid(
			            "FA29B1A9-1B02-4F2F-86C7-B790F501C7C1"))
			
			        .WithParameter("Completed", new System.Guid(
			            "815C9586-B6E2-DF11-971B-001D60E938C6"))
			
			        .WithParameter("Error", new System.Guid(
			            "F942C08D-B6E2-DF11-971B-001D60E938C6"))
			
			        .ExecuteReader(db))
			    {
			        if (!reader.Read() ||
			            reader.IsDBNull(0) ||
			            reader.IsDBNull(1))
			        {
			            throw new System.InvalidOperationException(
			                "No confirmed failed downgrade is eligible for recovery.");
			        }
			
			        vmId = reader.GetGuid(0);
			        itemId = reader.GetGuid(1);
			
			        if (reader.Read())
			        {
			            throw new System.InvalidOperationException(
			                "Downgrade recovery contains ambiguous items.");
			        }
			    }
			}
			
			var service = new Terrasoft.Configuration
			    .UsrMCITApprovedDowngradeRestorationService(
			        UserConnection);
			
			if (!service.Apply(requestId, vmId, itemId, contact))
			{
			    throw new System.InvalidOperationException(
			        "Approved downgrade recovery did not commit.");
			}
			
			Set<System.Guid>("ProvisioningRequestId", requestId);
			
			global::Common.Logging.LogManager
			    .GetLogger("UsrMCITManualProvisioning")
			    .Info("Approved downgrade recovery succeeded. Request="
			        + requestId + "; OriginalProcess=" + failedProcess);
			
			return true;
		}

		private void ActivityUserTask1Execute(Entity activity) {
			var activityId = activity.PrimaryColumnValue;
			
			var requestId =
			    this.Get<System.Guid>("ProvisioningRequestId");
			
			var processId =
			    this.Get<System.Guid>("TerminationProcessInstanceId");
			
			if (activityId == System.Guid.Empty ||
			    requestId == System.Guid.Empty ||
			    processId == System.Guid.Empty)
			{
			    throw new System.InvalidOperationException(
			        "Termination activity correlation is missing.");
			}
			
			if (activity.GetTypedColumnValue<System.Guid>(
			        "UsrMCITVMRequestId") != requestId)
			{
			    throw new System.InvalidOperationException(
			        "Termination activity request mismatch.");
			}
			
			Terrasoft.Configuration.UsrMCITVerifiedTermination
			    .RegisterTask(
			        activity.UserConnection,
			        processId,
			        requestId,
			        activityId);
		}

		private bool ScriptTask2Execute(ProcessExecutingContext context) {
			System.Guid processId;
			if (context == null || context.Process == null ||
			    !System.Guid.TryParse(context.Process.InstanceUId, out processId) || processId == System.Guid.Empty)
			 throw new System.InvalidOperationException("Termination process identity is missing.");
			Terrasoft.Configuration.UsrMCITVerifiedTermination.Execute(UserConnection, processId,
			 Get<System.Guid>("ProvisioningRequestId"), Get<System.Guid>("TerminationConfirmationActivityId"));
			return true;
		}

		private bool ScriptTask3Execute(ProcessExecutingContext context) {
			System.Guid terminationProcessId;
			
			if (context == null ||
			    context.Process == null ||
			    !System.Guid.TryParse(
			        context.Process.InstanceUId,
			        out terminationProcessId) ||
			    terminationProcessId == System.Guid.Empty)
			{
			    throw new System.InvalidOperationException(
			        "Termination process identity is missing.");
			}
			
			Set<System.Guid>(
			    "TerminationProcessInstanceId",
			    terminationProcessId);
			var requestId = Get<System.Guid>("ProvisioningRequestId");
			
			var pending = new System.Guid(
			    "D16B6935-B617-41C3-9ACD-08B4034AB2A8");
			
			var active = new System.Guid(
			    "41BB88E4-90BF-4A7E-8544-0AF669AB6CBE");
			
			var terminating = new System.Guid(
			    "F70A3E1A-DED5-40CC-B75D-0F8B659BF3A1");
			
			if (requestId == System.Guid.Empty)
			    throw new System.InvalidOperationException(
			        "Termination request is missing.");
			
			using (var db = UserConnection.EnsureDBConnection())
			{
			    db.StartTransaction(System.Data.IsolationLevel.Serializable);
			
			    try
			    {
			        var locked = new Terrasoft.Core.DB.CustomQuery(UserConnection,
			            "DECLARE @R int; EXEC @R=sys.sp_getapplock @Resource=@Key,"+
			            "@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=15000; SELECT @R")
			            .WithParameter("Key", "MCIT-VM-Termination-" + requestId)
			            .ExecuteScalar<int>(db);
			        if (locked < 0) throw new System.InvalidOperationException("Termination reservation busy.");
			        var prior = new Terrasoft.Core.DB.CustomQuery(UserConnection, @"
			SELECT COUNT(*) FROM dbo.UsrMCITTerminationConfirmation WITH(UPDLOCK,HOLDLOCK)
			WHERE UsrRequestId=@Request AND UsrState IN(N'Pending',N'Confirmed',N'Processed')")
			            .WithParameter("Request",requestId).ExecuteScalar<int>(db);
			        if (prior != 0) throw new System.InvalidOperationException("A termination task is already reserved; reconcile its execution first.");
			        var nativeTasks = new Terrasoft.Core.DB.CustomQuery(UserConnection,
			            "SELECT COUNT(*) FROM dbo.Activity WITH(UPDLOCK,HOLDLOCK) WHERE UsrMCITVMRequestId=@Request")
			            .WithParameter("Request",requestId).ExecuteScalar<int>(db);
			        if (nativeTasks != 0) throw new System.InvalidOperationException("Existing operator task must be reconciled before retry.");
			        var request = UserConnection.EntitySchemaManager
			            .GetInstanceByName("UsrVMRequest")
			            .CreateEntity(UserConnection);
			
			        request.UseAdminRights = false;
			
			        if (!request.FetchFromDB(requestId, false) ||
			            request.GetTypedColumnValue<System.Guid>("UsrStatusId") != pending ||
			            request.GetTypedColumnValue<string>("UsrLifecycleAction") != "terminate" ||
			            request.GetTypedColumnValue<bool>("UsrIsArchived") ||
			            request.GetTypedColumnValue<System.DateTime>("UsrSubmittedOn") == System.DateTime.MinValue ||
			            !(request.GetTypedColumnValue<string>("UsrLifecycleDetails") ?? "")
			                .Contains("\"origin\":\"VM_LIFECYCLE_V5_DRAFT\""))
			        {
			            throw new System.InvalidOperationException(
			                "Request is not an approved termination.");
			        }
			
			        var vmId = request.GetTypedColumnValue<System.Guid>(
			            "UsrTargetVirtualMachineId");
			
			        var contractId = request.GetTypedColumnValue<System.Guid>(
			            "UsrContractId");
			
			        if (vmId == System.Guid.Empty ||
			            contractId == System.Guid.Empty)
			            throw new System.InvalidOperationException(
			                "VM or contract is missing.");
			
			        if (!System.Linq.Enumerable.Contains(
			                Terrasoft.Configuration.UsrMCITDataScopeRuntime
			                    .ReadAuthorizedContractIds(UserConnection), contractId) ||
			            !System.Linq.Enumerable.Contains(
			                Terrasoft.Configuration.UsrMCITDataScopeRuntime
			                    .ReadAuthorizedOperationalRecordIds(
			                        UserConnection, "UsrVirtualMachine"), vmId) ||
			            !System.Linq.Enumerable.Contains(
			                Terrasoft.Configuration.UsrMCITDataScopeRuntime
			                    .ReadAuthorizedOperationalRecordIds(
			                        UserConnection, "UsrVMRequest"), requestId))
			        {
			            throw new System.UnauthorizedAccessException(
			                "Termination is outside the authorized scope.");
			        }
			
			        var approvals = new Terrasoft.Core.DB.CustomQuery(
			            UserConnection, @"
			WITH latest AS (
			    SELECT UsrStageId, UsrDecisionId,
			           UsrIsCompleted, UsrDecidedById,
			           ROW_NUMBER() OVER (
			               PARTITION BY UsrStageId
			               ORDER BY UsrReviewRound DESC,
			                        UsrDecidedOn DESC, Id DESC
			           ) rn
			    FROM dbo.UsrRequestApproval WITH(UPDLOCK,HOLDLOCK)
			    WHERE UsrRequestId=@RequestId
			      AND UsrStageId IN(@Finance,@Technical)
			)
			SELECT COUNT(*)
			FROM latest
			WHERE rn=1
			  AND UsrIsCompleted=1
			  AND UsrDecisionId=@Approved
			  AND UsrDecidedById IS NOT NULL")
			            .WithParameter("RequestId", requestId)
			            .WithParameter("Finance", new System.Guid(
			                "A7999B08-2803-4B7C-B381-D66B99089CEA"))
			            .WithParameter("Technical", new System.Guid(
			                "49F3C5D8-4FFA-452F-872E-63309E4FCAFA"))
			            .WithParameter("Approved", new System.Guid(
			                "4E327A21-B74E-4A0F-8C7C-06D4DA404C43"))
			            .ExecuteScalar<int>(db);
			
			        if (approvals != 2)
			            throw new System.InvalidOperationException(
			                "Both termination approvals are required.");
			
			        var eligible = new Terrasoft.Core.DB.CustomQuery(
			            UserConnection, @"
			SELECT COUNT(*)
			FROM dbo.UsrVirtualMachine v WITH(UPDLOCK,HOLDLOCK)
			WHERE v.Id=@VmId
			  AND v.UsrContractId=@ContractId
			  AND v.UsrDecommissionConfirmed=0
			  AND v.UsrAllocatedPoints>0
			  AND v.UsrStatusId IN(@Active,@Terminating)
			  AND NOT EXISTS (
			      SELECT 1 FROM dbo.UsrPointTransaction t
			      WHERE t.UsrVirtualMachineId=v.Id AND t.UsrRequestId=@RequestId
			        AND t.UsrTransactionTypeId=@Restoration
			  )
			  AND NOT EXISTS (
			      SELECT 1 FROM dbo.UsrVMRequestItem i
			      WHERE i.UsrRequestId=@RequestId
			  )
			  AND (
			      SELECT COUNT(*)
			      FROM dbo.UsrVMRequest r WITH(UPDLOCK,HOLDLOCK)
			      WHERE r.UsrTargetVirtualMachineId=v.Id
			        AND r.UsrContractId=v.UsrContractId
			        AND r.UsrStatusId=@Pending
			        AND r.UsrLifecycleAction=N'terminate'
			        AND r.UsrSubmittedOn IS NOT NULL
			        AND ISNULL(r.UsrIsArchived,0)=0
			  )=1")
			            .WithParameter("VmId", vmId)
			            .WithParameter("ContractId", contractId)
			            .WithParameter("RequestId", requestId)
			            .WithParameter("Pending", pending)
			            .WithParameter("Active", active)
			            .WithParameter("Terminating", terminating)
			            .WithParameter("Restoration", new System.Guid(
			                "65A9C955-4B2A-4E70-9BAC-4AF75F1E0AED"))
			            .ExecuteScalar<int>(db);
			
			        if (eligible != 1)
			            throw new System.InvalidOperationException(
			                "VM is not eligible for termination preparation.");
			
			        var vm = UserConnection.EntitySchemaManager
			            .GetInstanceByName("UsrVirtualMachine")
			            .CreateEntity(UserConnection);
			
			        vm.UseAdminRights = false;
			
			        if (!vm.FetchFromDB(vmId, false))
			            throw new System.InvalidOperationException(
			                "Target VM is unavailable.");
			
			        if (vm.GetTypedColumnValue<System.Guid>("UsrStatusId") == active)
			        {
			            vm.SetColumnValue("UsrStatusId", terminating);
			
			            if (!vm.Save())
			                throw new System.InvalidOperationException(
			                    "Could not prepare VM termination.");
			        }
			
			        var reserved = new Terrasoft.Core.DB.CustomQuery(UserConnection, @"
			INSERT INTO dbo.UsrMCITTerminationConfirmation
			(Id,CreatedOn,CreatedById,ModifiedOn,ModifiedById,ProcessListeners,
			 UsrRequestId,UsrVirtualMachineId,UsrProcessInstanceId,UsrState)
			SELECT NEWID(),SYSUTCDATETIME(),@Actor,SYSUTCDATETIME(),@Actor,0,
			 @Request,@Vm,@Process,N'Pending'
			WHERE NOT EXISTS(SELECT 1 FROM dbo.UsrMCITTerminationConfirmation WITH(UPDLOCK,HOLDLOCK)
			 WHERE UsrRequestId=@Request AND UsrState IN(N'Pending',N'Confirmed',N'Processed'));
			SELECT @@ROWCOUNT;")
			            .WithParameter("Actor",UserConnection.CurrentUser.ContactId)
			            .WithParameter("Request",requestId).WithParameter("Vm",vmId)
			            .WithParameter("Process",terminationProcessId).ExecuteScalar<int>(db);
			        if (reserved != 1) throw new System.InvalidOperationException("Duplicate termination reservation.");
			        db.CommitTransaction();
			    }
			    catch
			    {
			        db.RollbackTransaction();
			        throw;
			    }
			}
			
			return true;
		}

		private bool ValidateTerminationRecoveryExecute(ProcessExecutingContext context) {
			Set<bool>("TerminationRecoveryValidated", false);
			Set<string>("TerminationRecoveryError", string.Empty);
			var requestId = Get<System.Guid>("LifecycleTerminationRecoveryRequestId");
			System.Guid processId;
			if (!Get<bool>("EnableLifecycleTerminationRecovery") ||
			    requestId != new System.Guid("7C800AA0-4AD0-8B73-99D1-081B85B98C92") ||
			    context == null || context.Process == null ||
			    !System.Guid.TryParse(context.Process.InstanceUId, out processId) ||
			    processId == System.Guid.Empty) {
			    Set<string>("TerminationRecoveryError", "Recovery is disabled or the request is outside the approved scope.");
			    return true;
			}
			try {
			    var actor = Get<System.Guid>("InitiatorContact");
			    if (actor == System.Guid.Empty || UserConnection.CurrentUser == null ||
			        actor != UserConnection.CurrentUser.ContactId)
			        throw new System.UnauthorizedAccessException("Authenticated recovery initiator is required.");
			    Terrasoft.Configuration.UsrMCITScreenAccess.Demand(UserConnection,"REQUEST_QUEUE","Edit");
			    UserConnection.DBSecurityEngine.CheckCanExecuteOperation("UsrMCITConfirmVMDecommission");
			    var actorUser = UserConnection.CurrentUser.Id;
			    var security = UserConnection.DBSecurityEngine;
			    if ((security.GetEntitySchemaOperationsRightLevel(actorUser,"UsrVMRequest") &
			         Terrasoft.Core.DB.SchemaOperationRightLevels.CanEdit) == 0 ||
			        (security.GetEntitySchemaOperationsRightLevel(actorUser,"UsrVirtualMachine") &
			         Terrasoft.Core.DB.SchemaOperationRightLevels.CanEdit) == 0 ||
			        (security.GetEntitySchemaRecordRightLevel(actorUser,"UsrVMRequest",requestId) &
			         Terrasoft.Core.DB.SchemaRecordRightLevels.CanEdit) == 0)
			        throw new System.UnauthorizedAccessException("Native request edit permission denied.");
			    using (var db = UserConnection.EnsureDBConnection()) {
			        db.StartTransaction(System.Data.IsolationLevel.Serializable);
			        try {
			            var activeActor = new Terrasoft.Core.DB.CustomQuery(UserConnection,
			                "SELECT COUNT(*) FROM dbo.SysAdminUnit WHERE Id=@User AND ContactId=@Contact AND Active=1")
			                .WithParameter("User",actorUser).WithParameter("Contact",actor).ExecuteScalar<int>(db);
			            if (activeActor != 1) throw new System.UnauthorizedAccessException("Initiator is inactive.");
			            var lockValue = new Terrasoft.Core.DB.CustomQuery(UserConnection,
			                "DECLARE @Result int; EXEC @Result=sys.sp_getapplock @Resource=@Key,"+
			                "@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=15000; SELECT @Result")
			                .WithParameter("Key","MCIT-VM-Termination-04d199af-e37c-4d8e-9126-c70cef71bffc")
			                .ExecuteScalar<int>(db);
			            if (lockValue < 0) throw new System.InvalidOperationException("VM termination is busy.");
			            var request = UserConnection.EntitySchemaManager.GetInstanceByName("UsrVMRequest").CreateEntity(UserConnection);
			            request.UseAdminRights = true;
			            if (!request.FetchFromDB(requestId,false) ||
			                request.GetTypedColumnValue<System.Guid>("UsrStatusId") !=
			                    new System.Guid("D16B6935-B617-41C3-9ACD-08B4034AB2A8") ||
			                request.GetTypedColumnValue<string>("UsrLifecycleAction") != "terminate" ||
			                request.GetTypedColumnValue<System.DateTime>("UsrSubmittedOn") == System.DateTime.MinValue ||
			                request.GetTypedColumnValue<bool>("UsrIsArchived") ||
			                !(request.GetTypedColumnValue<string>("UsrLifecycleDetails")??"")
			                    .Contains("\"origin\":\"VM_LIFECYCLE_V5_DRAFT\"") ||
			                request.GetTypedColumnValue<System.Guid>("UsrContractId") !=
			                    new System.Guid("753D448E-06C8-41BA-B8DF-61B39ADE71B7") ||
			                request.GetTypedColumnValue<System.Guid>("UsrTargetVirtualMachineId") !=
			                    new System.Guid("04D199AF-E37C-4D8E-9126-C70CEF71BFFC"))
			                throw new System.InvalidOperationException("Approved termination request changed.");
			            var vmId = request.GetTypedColumnValue<System.Guid>("UsrTargetVirtualMachineId");
			            var contractId = request.GetTypedColumnValue<System.Guid>("UsrContractId");
			            if (!System.Linq.Enumerable.Contains(Terrasoft.Configuration.UsrMCITDataScopeRuntime
			                    .ReadAuthorizedContractIds(UserConnection),contractId) ||
			                !System.Linq.Enumerable.Contains(Terrasoft.Configuration.UsrMCITDataScopeRuntime
			                    .ReadAuthorizedOperationalRecordIds(UserConnection,"UsrVMRequest"),requestId) ||
			                !System.Linq.Enumerable.Contains(Terrasoft.Configuration.UsrMCITDataScopeRuntime
			                    .ReadAuthorizedOperationalRecordIds(UserConnection,"UsrVirtualMachine"),vmId) ||
			                (security.GetEntitySchemaRecordRightLevel(actorUser,"UsrVirtualMachine",vmId) &
			                    Terrasoft.Core.DB.SchemaRecordRightLevels.CanEdit) == 0)
			                throw new System.UnauthorizedAccessException("Contract, request or VM scope denied.");
			            var approved = new Terrasoft.Core.DB.CustomQuery(UserConnection,@"
			WITH latest AS (SELECT UsrStageId,UsrDecisionId,UsrIsCompleted,UsrDecidedById,
			 ROW_NUMBER() OVER(PARTITION BY UsrStageId ORDER BY UsrReviewRound DESC,UsrDecidedOn DESC,Id DESC) rn
			 FROM dbo.UsrRequestApproval WITH(UPDLOCK,HOLDLOCK)
			 WHERE UsrRequestId=@Request AND UsrStageId IN(@Financial,@Technical))
			SELECT COUNT(*) FROM latest WHERE rn=1 AND UsrIsCompleted=1 AND UsrDecidedById IS NOT NULL
			 AND UsrDecisionId=@Approved")
			                .WithParameter("Request",requestId)
			                .WithParameter("Financial",new System.Guid("A7999B08-2803-4B7C-B381-D66B99089CEA"))
			                .WithParameter("Technical",new System.Guid("49F3C5D8-4FFA-452F-872E-63309E4FCAFA"))
			                .WithParameter("Approved",new System.Guid("4E327A21-B74E-4A0F-8C7C-06D4DA404C43"))
			                .ExecuteScalar<int>(db);
			            if (approved != 2) throw new System.InvalidOperationException("Both approvals are required.");
			            var history = new Terrasoft.Core.DB.CustomQuery(UserConnection,@"
			SELECT COUNT(*) FROM dbo.SysProcessEntity e
			JOIN dbo.SysProcessLog p ON p.Id=e.SysProcessId
			WHERE e.EntityId=@Request AND p.Id=@Failed
			 AND p.StatusId=@Error AND p.CompleteDate IS NULL")
			                .WithParameter("Request",requestId)
			                .WithParameter("Failed",new System.Guid("65ED333C-84AE-4285-8C16-C929F5254A4E"))
			                .WithParameter("Error",new System.Guid("F942C08D-B6E2-DF11-971B-001D60E938C6"))
			                .ExecuteScalar<int>(db);
			            if (history != 1) throw new System.InvalidOperationException("Expected failed execution history is missing.");
			            var conflicts = new Terrasoft.Core.DB.CustomQuery(UserConnection,@"
			SELECT
			 (SELECT COUNT(*) FROM dbo.SysProcessEntity e JOIN dbo.SysProcessLog p ON p.Id=e.SysProcessId
			   WHERE e.EntityId=@Request AND p.Id NOT IN(@Failed,@Current) AND p.CompleteDate IS NULL),
			 (SELECT COUNT(*) FROM dbo.Activity a WITH(UPDLOCK,HOLDLOCK) WHERE a.UsrMCITVMRequestId=@Request),
			 (SELECT COUNT(*) FROM dbo.UsrVMRequestItem WHERE UsrRequestId=@Request),
			 (SELECT COUNT(*) FROM dbo.UsrPointTransaction WHERE UsrRequestId=@Request
			    AND UsrTransactionTypeId=@Restoration),
			 (SELECT COUNT(*) FROM dbo.UsrFinancialTransaction WHERE UsrRequestId=@Request),
			 (SELECT COUNT(*) FROM dbo.UsrMCITTerminationConfirmation c WITH(UPDLOCK,HOLDLOCK)
			  WHERE c.UsrRequestId=@Request AND c.UsrState IN(N'Pending',N'Confirmed',N'Processed'))")
			                .WithParameter("Request",requestId)
			                .WithParameter("Current",processId)
			                .WithParameter("Failed",new System.Guid("65ED333C-84AE-4285-8C16-C929F5254A4E"))
			                .WithParameter("Restoration",new System.Guid("65A9C955-4B2A-4E70-9BAC-4AF75F1E0AED"));
			            using(var reader=conflicts.ExecuteReader(db)) {
			                if(!reader.Read() || reader.GetInt32(0)!=0 || reader.GetInt32(1)!=0 ||
			                    reader.GetInt32(2)!=0 || reader.GetInt32(3)!=0 || reader.GetInt32(4)!=0 || reader.GetInt32(5)!=0)
			                    throw new System.InvalidOperationException("Another execution, activity, item or posting exists.");
			            }
			            var vm = UserConnection.EntitySchemaManager.GetInstanceByName("UsrVirtualMachine").CreateEntity(UserConnection);
			            vm.UseAdminRights = true;
			            if (!vm.FetchFromDB(vmId,false) || vm.GetTypedColumnValue<System.Guid>("UsrContractId")!=contractId ||
			                vm.GetTypedColumnValue<System.Guid>("UsrStatusId")!=
			                    new System.Guid("41BB88E4-90BF-4A7E-8544-0AF669AB6CBE") ||
			                vm.GetTypedColumnValue<bool>("UsrDecommissionConfirmed") ||
			                vm.GetTypedColumnValue<decimal>("UsrAllocatedPoints")!=2m)
			                throw new System.InvalidOperationException("VM is not in the isolated active two-point state.");
			            db.CommitTransaction();
			            Set<System.Guid>("ProvisioningRequestId",requestId);
			            Set<bool>("TerminationRecoveryValidated",true);
			        } catch { db.RollbackTransaction(); throw; }
			    }
			} catch (System.Exception ex) {
			    Set<string>("TerminationRecoveryError",ex.Message);
			    global::Common.Logging.LogManager.GetLogger("UsrMCITManualProvisioning")
			        .Warn("Termination recovery rejected for " + requestId + ": " + ex);
			}
			return true;
		}

		private bool ScriptTask4Execute(ProcessExecutingContext context) {
			Set<bool>("ConfirmedTerminationRecoveryValidated", false);
			Set<string>("ConfirmedTerminationRecoveryError", string.Empty);
			
			var requestId = Get<System.Guid>(
			    "ConfirmedTerminationRecoveryRequestId");
			
			bool recoverNewTwoPointVM =
			    requestId == new System.Guid(
			        "0EA16F7A-39BE-A996-0B0C-9EEC646296E3");
			
			var approvedRequest = new System.Guid(
			    recoverNewTwoPointVM
			    ? "0EA16F7A-39BE-A996-0B0C-9EEC646296E3"
			    : "7C800AA0-4AD0-8B73-99D1-081B85B98C92");
			
			var originalProcess = new System.Guid(
			    recoverNewTwoPointVM
			    ? "3B55F6AD-F147-4147-BF46-3120180E64DF"
			    : "E1DE034F-A1D1-4399-B3FD-702B8698F189");
			
			var activityId = new System.Guid(
			    recoverNewTwoPointVM
			    ? "2756DD06-5468-4BD4-857C-708B27860DC9"
			    : "EDD2B353-0030-47D9-BB28-37DC52A00AE1");
			
			var confirmationId = new System.Guid(
			    recoverNewTwoPointVM
			    ? "4D7EC84E-7929-4382-9AEC-3862AE858AC7"
			    : "5F311E95-0C4F-44CE-86AE-A96D3692ED79");
			
			var vmId = new System.Guid(
			    recoverNewTwoPointVM
			    ? "1C2C4C04-CD4A-401D-9550-CC39BF8E5CA8"
			    : "04D199AF-E37C-4D8E-9126-C70CEF71BFFC");
			
			var contractId = new System.Guid(
			    "753D448E-06C8-41BA-B8DF-61B39ADE71B7");
			
			var origin1 = new System.Guid(
			    recoverNewTwoPointVM
			    ? "AA78F643-A017-49F7-84B6-2C9FB73712F3"
			    : "C9788C42-2EE6-40D2-84AF-5FFB493108D2");
			
			var origin2 = new System.Guid(
			    recoverNewTwoPointVM
			    ? "B75C7A84-70ED-4376-B4B3-853E3582C0E7"
			    : "37BDBB88-1359-4813-94E1-099A36ECA56D");
			
			System.Guid continuationProcess;
			
			try
			{
			    if (!Get<bool>("EnableConfirmedTerminationRecovery") ||
			        requestId != approvedRequest ||
			        Get<bool>("EnableProvisioningRecovery") ||
			        Get<bool>("EnableLifecycleUpgradeCommitRecovery") ||
			        Get<bool>("EnableLifecycleDowngradeRecovery") ||
			        Get<bool>("EnableLifecycleTerminationRecovery"))
			    {
			        throw new System.UnauthorizedAccessException(
			            "Confirmed termination recovery is unavailable.");
			    }
			
			    if (context == null || context.Process == null ||
			        !System.Guid.TryParse(
			            context.Process.InstanceUId,
			            out continuationProcess) ||
			        continuationProcess == System.Guid.Empty ||
			        continuationProcess == originalProcess)
			    {
			        throw new System.InvalidOperationException(
			            "Invalid continuation process identity.");
			    }
			
			    var actor = Get<System.Guid>("InitiatorContact");
			
			    if (UserConnection.CurrentUser == null ||
			        actor == System.Guid.Empty ||
			        UserConnection.CurrentUser.ContactId != actor)
			    {
			        throw new System.UnauthorizedAccessException(
			            "Authenticated recovery initiator required.");
			    }
			
			    Terrasoft.Configuration.UsrMCITScreenAccess.Demand(
			        UserConnection, "REQUEST_QUEUE", "Edit");
			
			    var security = UserConnection.DBSecurityEngine;
			
			    security.CheckCanExecuteOperation(
			        "UsrMCITConfirmVMDecommission");
			
			    var userId = UserConnection.CurrentUser.Id;
			
			    if (!System.Linq.Enumerable.Contains(
			            Terrasoft.Configuration.UsrMCITDataScopeRuntime
			                .ReadAuthorizedContractIds(UserConnection),
			            contractId) ||
			        !System.Linq.Enumerable.Contains(
			            Terrasoft.Configuration.UsrMCITDataScopeRuntime
			                .ReadAuthorizedOperationalRecordIds(
			                    UserConnection, "UsrVMRequest"),
			            requestId) ||
			        !System.Linq.Enumerable.Contains(
			            Terrasoft.Configuration.UsrMCITDataScopeRuntime
			                .ReadAuthorizedOperationalRecordIds(
			                    UserConnection, "UsrVirtualMachine"),
			            vmId))
			    {
			        throw new System.UnauthorizedAccessException(
			            "Recovery scope denied.");
			    }
			
			    if ((security.GetEntitySchemaOperationsRightLevel(
			            userId, "Activity") &
			            Terrasoft.Core.DB.SchemaOperationRightLevels.CanEdit) == 0 ||
			        (security.GetEntitySchemaRecordRightLevel(
			            userId, "Activity", activityId) &
			            Terrasoft.Core.DB.SchemaRecordRightLevels.CanEdit) == 0 ||
			        (security.GetEntitySchemaOperationsRightLevel(
			            userId, "UsrVMRequest") &
			            Terrasoft.Core.DB.SchemaOperationRightLevels.CanEdit) == 0 ||
			        (security.GetEntitySchemaRecordRightLevel(
			            userId, "UsrVMRequest", requestId) &
			            Terrasoft.Core.DB.SchemaRecordRightLevels.CanEdit) == 0 ||
			        (security.GetEntitySchemaOperationsRightLevel(
			            userId, "UsrVirtualMachine") &
			            Terrasoft.Core.DB.SchemaOperationRightLevels.CanEdit) == 0 ||
			        (security.GetEntitySchemaRecordRightLevel(
			            userId, "UsrVirtualMachine", vmId) &
			            Terrasoft.Core.DB.SchemaRecordRightLevels.CanEdit) == 0)
			    {
			        throw new System.UnauthorizedAccessException(
			            "Native recovery permissions denied.");
			    }
			
			    string evidenceState;
			
			    using (var db = UserConnection.EnsureDBConnection())
			    {
			        evidenceState = new Terrasoft.Core.DB.CustomQuery(
			            UserConnection, @"
			
			SELECT c.UsrState
			FROM dbo.UsrMCITTerminationConfirmation c
			
			JOIN dbo.Activity a
			    ON a.Id=c.UsrActivityId
			
			JOIN dbo.UsrVMRequest r
			    ON r.Id=c.UsrRequestId
			
			JOIN dbo.UsrVirtualMachine v
			    ON v.Id=c.UsrVirtualMachineId
			
			JOIN dbo.SysProcessLog p
			    ON p.Id=c.UsrProcessInstanceId
			
			JOIN dbo.SysSchema s
			    ON s.Id=p.SysSchemaId
			
			WHERE c.Id=@Confirmation
			AND c.UsrRequestId=@Request
			AND c.UsrActivityId=@Activity
			AND c.UsrVirtualMachineId=@VM
			AND c.UsrProcessInstanceId=@OriginalProcess
			
			AND c.UsrConfirmedById=@Actor
			AND c.UsrConfirmedOn IS NOT NULL
			AND c.UsrConfirmedOn=a.UsrMCITConfirmationOn
			AND a.UsrMCITConfirmationActorId=@Actor
			AND a.UsrMCITVMRequestId=r.Id
			
			AND a.StatusId=
			    '4BDBB88F-58E6-DF11-971B-001D60E938C6'
			AND a.ResultId=
			    '632AFDD2-F616-4EA6-87D2-8ED38EED8AFF'
			AND a.OwnerRoleId=
			    'A2C5BBB3-76CC-45AD-9BB5-9D11668F4B18'
			AND (a.OwnerId IS NULL OR a.OwnerId=@Actor)
			
			AND r.UsrContractId=@Contract
			AND r.UsrTargetVirtualMachineId=@VM
			AND r.UsrLifecycleAction=N'terminate'
			AND r.UsrSubmittedOn IS NOT NULL
			AND ISNULL(r.UsrIsArchived,0)=0
			AND r.UsrStatusId=
			    'D16B6935-B617-41C3-9ACD-08B4034AB2A8'
			
			AND v.UsrContractId=@Contract
			
			AND s.UId=
			    '0085C37F-A9D8-4DF9-9F99-77EDA2F3A3C9'
			
			AND p.StatusId=
			    'F942C08D-B6E2-DF11-971B-001D60E938C6'
			
			AND EXISTS (
			    SELECT 1
			    FROM dbo.SysProcessElementLog e
			    WHERE e.SysProcessId=p.Id
			    AND e.SchemaElementUId=
			        '2986861B-95B1-4C29-A0B4-33B796833FFA'
			    AND e.StatusId=
			        'F942C08D-B6E2-DF11-971B-001D60E938C6'
			)
			
			AND EXISTS (
			    SELECT 1
			    FROM dbo.SysAdminUnit u
			    JOIN dbo.SysUserInRole m ON m.SysUserId=u.Id
			    WHERE u.Id=@UserId
			    AND u.ContactId=@Actor
			    AND u.Active=1
			    AND m.SysRoleId=a.OwnerRoleId
			)
			
			AND (
			    SELECT COUNT(*)
			    FROM dbo.Activity x
			    WHERE x.UsrMCITVMRequestId=@Request
			)=1
			
			AND NOT EXISTS (
			    SELECT 1 FROM dbo.UsrVMRequestItem
			    WHERE UsrRequestId=@Request
			)
			
			AND NOT EXISTS (
			    SELECT 1 FROM dbo.UsrFinancialTransaction
			    WHERE UsrRequestId=@Request
			)
			
			AND (
			    (
			        c.UsrState=N'Confirmed'
			        AND v.UsrStatusId=
			            'F70A3E1A-DED5-40CC-B75D-0F8B659BF3A1'
			        AND v.UsrAllocatedPoints=2
			        AND v.UsrDecommissionConfirmed=0
			        AND NOT EXISTS (
			            SELECT 1 FROM dbo.UsrPointTransaction t
			            WHERE t.UsrRequestId=@Request
			            OR t.UsrName=@Operation
			        )
			    )
			    OR
			    (
			        c.UsrState=N'Processed'
			        AND v.UsrStatusId=
			            '8E596E69-3281-447F-AB09-13BB75309260'
			        AND v.UsrAllocatedPoints=0
			        AND v.UsrDecommissionConfirmed=1
			    )
			)")
			            .WithParameter("Confirmation", confirmationId)
			            .WithParameter("Request", requestId)
			            .WithParameter("Activity", activityId)
			            .WithParameter("VM", vmId)
			            .WithParameter("Contract", contractId)
			            .WithParameter("OriginalProcess", originalProcess)
			            .WithParameter("Actor", actor)
			            .WithParameter("UserId", userId)
			            .WithParameter(
			                "Operation", "MCIT-VM-TERMINATE-" + vmId)
			            .ExecuteScalar<string>(db);
			    }
			
			    if (evidenceState != "Confirmed" &&
			        evidenceState != "Processed")
			    {
			        throw new System.UnauthorizedAccessException(
			            "Existing termination evidence is invalid.");
			    }
			
			    // Only restore points when confirmation has not
			    // already been processed.
			    if (evidenceState == "Confirmed")
			    {
			        Terrasoft.Configuration.UsrMCITVerifiedTermination.Execute(
			            UserConnection,
			            originalProcess,
			            requestId,
			            activityId);
			    }
			
			    // Reconcile the committed restoration before
			    // completing the termination request.
			    using (var db = UserConnection.EnsureDBConnection())
			    {
			        var verified = new Terrasoft.Core.DB.CustomQuery(
			            UserConnection, @"
			
			SELECT COUNT(*)
			FROM dbo.UsrMCITTerminationConfirmation c
			JOIN dbo.UsrVirtualMachine v
			    ON v.Id=c.UsrVirtualMachineId
			
			WHERE c.Id=@Confirmation
			AND c.UsrRequestId=@Request
			AND c.UsrProcessInstanceId=@OriginalProcess
			AND c.UsrActivityId=@Activity
			AND c.UsrState=N'Processed'
			AND c.UsrConfirmedById=@Actor
			
			AND v.Id=@VM
			AND v.UsrContractId=@Contract
			AND v.UsrDecommissionConfirmed=1
			AND v.UsrAllocatedPoints=0
			AND v.UsrStatusId=
			    '8E596E69-3281-447F-AB09-13BB75309260'
			
			AND (
			    SELECT COUNT(*)
			    FROM dbo.UsrPointTransaction t
			    WHERE t.UsrRequestId=@Request
			    OR t.UsrName=@Operation
			)=2
			
			AND (
			    SELECT COUNT(DISTINCT t.UsrOriginTransactionId)
			    FROM dbo.UsrPointTransaction t
			
			    JOIN dbo.UsrPointTransaction origin
			        ON origin.Id=t.UsrOriginTransactionId
			
			    WHERE t.UsrRequestId=origin.UsrRequestId
			    AND t.UsrRequestItemId=origin.UsrRequestItemId
			    AND origin.UsrVirtualMachineId=@VM
			    AND origin.UsrContractId=@Contract
			    AND t.UsrName=@Operation
			    AND t.UsrVirtualMachineId=@VM
			    AND t.UsrContractId=@Contract
			    AND t.UsrQuantity=1
			    AND t.UsrTransactionTypeId=
			        '65A9C955-4B2A-4E70-9BAC-4AF75F1E0AED'
			    AND t.UsrOriginTransactionId IN (
			        @Origin1,
			        @Origin2
			    )
			)=2
			
			AND NOT EXISTS (
			    SELECT 1 FROM dbo.UsrFinancialTransaction
			    WHERE UsrRequestId=@Request
			)")
			            .WithParameter("Confirmation", confirmationId)
			            .WithParameter("Request", requestId)
			            .WithParameter("Activity", activityId)
			            .WithParameter("OriginalProcess", originalProcess)
			            .WithParameter("Actor", actor)
			            .WithParameter("VM", vmId)
			            .WithParameter("Contract", contractId)
			            .WithParameter(
			                "Operation", "MCIT-VM-TERMINATE-" + vmId)
			            .WithParameter("Origin1", origin1)
			            .WithParameter("Origin2", origin2)
			            .ExecuteScalar<int>(db);
			
			        if (verified != 1)
			        {
			            throw new System.InvalidOperationException(
			                "Committed termination reconciliation failed.");
			        }
			    }
			
			    Set<System.Guid>("ProvisioningRequestId", requestId);
			
			    Set<bool>(
			        "ConfirmedTerminationRecoveryValidated", true);
			
			    global::Common.Logging.LogManager
			        .GetLogger("UsrMCITManualProvisioning")
			        .Info("Confirmed termination continuation: " +
			            continuationProcess +
			            "; original process: " + originalProcess +
			            "; request: " + requestId);
			
			    return true;
			}
			catch (System.Exception ex)
			{
			    Set<bool>(
			        "ConfirmedTerminationRecoveryValidated", false);
			
			    Set<string>(
			        "ConfirmedTerminationRecoveryError", ex.Message);
			
			    throw;
			}
		}

		#endregion

	}

	#endregion

}

