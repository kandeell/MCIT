namespace Terrasoft.Configuration {
    using System;
    using System.Data;
    using System.Runtime.Serialization;
    using System.ServiceModel;
    using System.ServiceModel.Activation;
    using System.ServiceModel.Web;
    using Terrasoft.Core;
    using Terrasoft.Core.DB;
    using Terrasoft.Core.Entities;
    using Terrasoft.Web.Common;

    [DataContract]
    public sealed class UsrMCITTechnicalApprovalResult {
        [DataMember] public bool Success { get; set; }
        [DataMember] public bool AlreadySubmitted { get; set; }
        [DataMember] public string Message { get; set; }
        [DataMember] public Guid ApprovalId { get; set; }
        [DataMember] public Guid RequestId { get; set; }
    }

    // Only advances the existing native BPMN approval. The submission process
    // remains responsible for persisting UsrRequestApproval and request status.
    [ServiceContract]
    [AspNetCompatibilityRequirements(RequirementsMode = AspNetCompatibilityRequirementsMode.Required)]
    public sealed class UsrMCITTechnicalApprovalService : BaseService {
        private static readonly Guid TechnicalStage = new Guid("49f3c5d8-4ffa-452f-872e-63309e4fcafa");
        private static readonly Guid FinanceStage = new Guid("a7999b08-2803-4b7c-b381-d66b99089cea");
        private static readonly Guid Approved = new Guid("4e327a21-b74e-4a0f-8c7c-06d4da404c43");
        private static readonly Guid TechnicalRequestStatus = new Guid("5d87de31-758b-4218-929b-2a8363d01f32");
        private static readonly Guid NativePending = new Guid("3462594d-77a7-4b0a-874a-6d8b54b293bc");
        private static readonly Guid NativePositive = new Guid("e79facb3-3c32-43e7-a59e-12ba125e6132");

        [OperationContract]
        [WebInvoke(Method = "POST", RequestFormat = WebMessageFormat.Json,
            ResponseFormat = WebMessageFormat.Json, BodyStyle = WebMessageBodyStyle.Wrapped)]
        public UsrMCITTechnicalApprovalResult Approve(Guid approvalId, Guid requestId) {
            var reply = new UsrMCITTechnicalApprovalResult {
                ApprovalId = approvalId, RequestId = requestId
            };
            try {
                if (approvalId == Guid.Empty || requestId == Guid.Empty ||
                        UserConnection == null || UserConnection.CurrentUser == null ||
                        UserConnection.CurrentUser.Id == Guid.Empty ||
                        UserConnection.CurrentUser.ContactId == Guid.Empty) {
                    throw new UnauthorizedAccessException("A signed-in reviewer and saved review are required.");
                }
                var actor = UserConnection.CurrentUser.Id;
                var contact = UserConnection.CurrentUser.ContactId;
                Guid contractId;
                using (var check = UserConnection.EnsureDBConnection()) {
                    using (var row = new CustomQuery(UserConnection, @"
SELECT r.UsrContractId
FROM dbo.UsrRequestApproval a
JOIN dbo.UsrVMRequest r ON r.Id=a.UsrRequestId
WHERE a.Id=@ApprovalId AND a.UsrRequestId=@RequestId AND
 a.UsrStageId=@TechnicalStage AND r.UsrContractId IS NOT NULL")
                            .WithParameter("ApprovalId", approvalId)
                            .WithParameter("RequestId", requestId)
                            .WithParameter("TechnicalStage", TechnicalStage).ExecuteReader(check)) {
                        if (!row.Read() || row.IsDBNull(0))
                            throw new InvalidOperationException("The Technical Review task is unavailable.");
                        contractId = row.GetGuid(0);
                        if (row.Read()) throw new InvalidOperationException("Duplicate Technical Review task.");
                    }
                }
                if (!UsrMCITDataScopeRuntime.ReadAuthorizedContractIds(UserConnection).Contains(contractId))
                    throw new UnauthorizedAccessException("This contract is outside your authorized scope.");
                // The recorded contact, Creatio record access and native visa owner
                // must all agree. A request ID supplied by the browser grants nothing.
                if ((UserConnection.DBSecurityEngine.GetEntitySchemaRecordRightLevel(
                        actor, "UsrVMRequest", requestId) &
                        SchemaRecordRightLevels.CanRead) == 0 ||
                    (UserConnection.DBSecurityEngine.GetEntitySchemaRecordRightLevel(
                        actor, "UsrRequestApproval", approvalId) &
                        SchemaRecordRightLevels.CanRead) == 0)
                    throw new UnauthorizedAccessException("Review record access is required.");

                using (var db = UserConnection.EnsureDBConnection()) {
                    db.StartTransaction(IsolationLevel.Serializable);
                    try {
                        var lockResult = new CustomQuery(UserConnection, @"
DECLARE @result int;
EXEC @result=sys.sp_getapplock @Resource=@Key,
 @LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=15000;
SELECT @result")
                            .WithParameter("Key", "MCIT-TechnicalApproval-" + requestId)
                            .ExecuteScalar<int>(db);
                        if (lockResult < 0)
                            throw new InvalidOperationException("Review is busy. Please retry.");

                        Guid reviewRequestId, reviewStageId, reviewDecisionId;
                        bool completed;
                        Guid requestStatusId, lockedContractId;
                        using (var row = new CustomQuery(UserConnection, @"
SELECT a.UsrRequestId,a.UsrStageId,a.UsrDecisionId,a.UsrIsCompleted,
 r.UsrStatusId,r.UsrContractId
FROM dbo.UsrRequestApproval a WITH (UPDLOCK,HOLDLOCK)
JOIN dbo.UsrVMRequest r WITH (UPDLOCK,HOLDLOCK) ON r.Id=a.UsrRequestId
WHERE a.Id=@ApprovalId AND r.Id=@RequestId")
                            .WithParameter("ApprovalId", approvalId)
                            .WithParameter("RequestId", requestId).ExecuteReader(db)) {
                            if (!row.Read() || row.IsDBNull(0) || row.IsDBNull(1) ||
                                row.IsDBNull(4) || row.IsDBNull(5))
                                throw new InvalidOperationException("Technical Review task or request not found.");
                            reviewRequestId = row.GetGuid(0);
                            reviewStageId = row.GetGuid(1);
                            reviewDecisionId = row.IsDBNull(2) ? Guid.Empty : row.GetGuid(2);
                            completed = row.GetBoolean(3);
                            requestStatusId = row.GetGuid(4);
                            lockedContractId = row.GetGuid(5);
                        }
                        if (reviewRequestId != requestId || reviewStageId != TechnicalStage ||
                            lockedContractId != contractId)
                            throw new UnauthorizedAccessException("Review linkage or contract changed.");
                        if (completed) {
                            if (reviewDecisionId != Approved)
                                throw new InvalidOperationException("This review has another decision.");
                            reply.Success = true;
                            reply.AlreadySubmitted = true;
                            reply.Message = "Technical approval was already completed.";
                            db.CommitTransaction();
                            return reply;
                        }
                        if (reviewDecisionId != Guid.Empty || requestStatusId != TechnicalRequestStatus)
                            throw new InvalidOperationException("The request is no longer pending Technical Review.");
                        if (new CustomQuery(UserConnection, @"
SELECT COUNT(*) FROM dbo.UsrRequestApproval WITH (UPDLOCK,HOLDLOCK)
WHERE UsrRequestId=@RequestId AND UsrStageId=@TechnicalStage AND UsrIsCompleted=0")
                            .WithParameter("RequestId", requestId)
                            .WithParameter("TechnicalStage", TechnicalStage).ExecuteScalar<int>(db) != 1)
                            throw new InvalidOperationException("Exactly one pending Technical Review is required.");
                        if (new CustomQuery(UserConnection, @"
SELECT COUNT(*) FROM dbo.UsrRequestApproval WITH (UPDLOCK,HOLDLOCK)
WHERE UsrRequestId=@RequestId AND UsrStageId=@FinanceStage AND
 UsrIsCompleted=1 AND UsrDecisionId=@Approved")
                            .WithParameter("RequestId", requestId)
                            .WithParameter("FinanceStage", FinanceStage)
                            .WithParameter("Approved", Approved).ExecuteScalar<int>(db) != 1)
                            throw new InvalidOperationException("Completed Financial Review approval is required.");

                        Guid nativeId, nativeStatus, nativeOwner;
                        using (var row = new CustomQuery(UserConnection, @"
SELECT Id,StatusId,VisaOwnerId
FROM dbo.SysApproval WITH (UPDLOCK,HOLDLOCK)
WHERE EntityId=@RequestId AND ReferenceSchemaName=N'UsrVMRequest'
 AND Objective=N'MCIT Technical Review' AND IsCanceled=0")
                            .WithParameter("RequestId", requestId).ExecuteReader(db)) {
                            if (!row.Read() || row.IsDBNull(1) || row.IsDBNull(2))
                                throw new InvalidOperationException("Native Technical Approval is unavailable.");
                            nativeId = row.GetGuid(0);
                            nativeStatus = row.GetGuid(1);
                            nativeOwner = row.GetGuid(2);
                            if (row.Read()) throw new InvalidOperationException("Multiple native Technical Approvals exist.");
                        }
                        if (new CustomQuery(UserConnection, @"
SELECT COUNT(*) FROM dbo.SysUserInRole m
JOIN dbo.SysAdminUnit role ON role.Id=m.SysRoleId AND role.Active=1
WHERE m.SysUserId=@Actor AND m.SysRoleId=@RoleId")
                            .WithParameter("Actor", actor)
                            .WithParameter("RoleId", nativeOwner).ExecuteScalar<int>(db) != 1)
                            throw new UnauthorizedAccessException("You are not the assigned Technical approver.");
                        if (nativeStatus == NativePositive) {
                            reply.Success = true;
                            reply.AlreadySubmitted = true;
                            reply.Message = "Technical approval was submitted; the workflow is updating.";
                            db.CommitTransaction();
                            return reply;
                        }
                        if (nativeStatus != NativePending)
                            throw new InvalidOperationException("The native approval has already been decided.");

                        var schema = UserConnection.EntitySchemaManager.GetInstanceByName("SysApproval");
                        var native = schema.CreateEntity(UserConnection);
                        if (!native.FetchFromDB(nativeId))
                            throw new InvalidOperationException("Native approval was removed.");
                        // Entity.Save runs Creatio's native approval listeners. SQL UPDATE
                        // would skip them and leave the BPMN suspended.
                        native.SetColumnValue("StatusId", NativePositive);
                        native.SetColumnValue("SetById", contact);
                        native.SetColumnValue("SetDate", DateTime.UtcNow);
                        if (!native.Save(false))
                            throw new InvalidOperationException("Creatio rejected the approval update.");
                        db.CommitTransaction();
                        reply.Success = true;
                        reply.Message = "Technical approval submitted. The existing workflow is advancing.";
                        return reply;
                    } catch { db.RollbackTransaction(); throw; }
                }
            } catch (Exception ex) {
                reply.Success = false;
                reply.Message = ex.Message;
                return reply;
            }
        }
    }
}
