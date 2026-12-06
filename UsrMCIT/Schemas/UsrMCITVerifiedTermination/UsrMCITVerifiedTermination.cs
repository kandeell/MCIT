using System;
using System.Data;
using System.Linq;
using Terrasoft.Core;
using Terrasoft.Core.DB;
using Terrasoft.Core.Entities;

namespace Terrasoft.Configuration {
    /// <summary>Executes only the decommission task created by this process instance.</summary>
    public static class UsrMCITVerifiedTermination {
        private static readonly Guid Pending = new Guid("D16B6935-B617-41C3-9ACD-08B4034AB2A8");
        private static readonly Guid Completed = new Guid("4BDBB88F-58E6-DF11-971B-001D60E938C6");
        private static readonly Guid Successful = new Guid("632AFDD2-F616-4EA6-87D2-8ED38EED8AFF");
        private static readonly Guid TaskElement = new Guid("2986861B-95B1-4C29-A0B4-33B796833FFA");
        private static readonly Guid OperatorRole = new Guid("A2C5BBB3-76CC-45AD-9BB5-9D11668F4B18");
        private static readonly Guid Terminating = new Guid("F70A3E1A-DED5-40CC-B75D-0F8B659BF3A1");
        private static readonly Guid Terminated = new Guid("8E596E69-3281-447F-AB09-13BB75309260");
internal static void RegisterTask(
    UserConnection uc,
    Guid processId,
    Guid requestId,
    Guid activityId)
{
    if (uc == null ||
        processId == Guid.Empty ||
        requestId == Guid.Empty ||
        activityId == Guid.Empty)
    {
        throw new InvalidOperationException(
            "Termination registration context is missing.");
    }

    if (uc.CurrentUser == null ||
        uc.CurrentUser.ContactId == Guid.Empty)
    {
        throw new UnauthorizedAccessException(
            "Trusted workflow identity is required.");
    }

    const string sql = @"
SET NOCOUNT ON;

UPDATE c SET UsrActivityId=@Activity,
    ModifiedOn=SYSUTCDATETIME(), ModifiedById=@Actor
FROM dbo.UsrMCITTerminationConfirmation c WITH (UPDLOCK, HOLDLOCK)
JOIN dbo.UsrVMRequest r WITH (UPDLOCK, HOLDLOCK)
    ON r.Id=c.UsrRequestId

JOIN dbo.Activity a WITH (UPDLOCK, HOLDLOCK)
    ON a.Id = @Activity
    AND a.UsrMCITVMRequestId = r.Id

JOIN dbo.UsrVirtualMachine v WITH (UPDLOCK, HOLDLOCK)
    ON v.Id = r.UsrTargetVirtualMachineId
    AND v.UsrContractId = r.UsrContractId

WHERE c.UsrRequestId=@Request AND c.UsrProcessInstanceId=@Process
    AND c.UsrState=N'Pending' AND c.UsrActivityId IS NULL
    AND c.UsrVirtualMachineId=v.Id AND r.Id = @Request
    AND r.UsrStatusId = @Pending
    AND r.UsrLifecycleAction = N'terminate'
    AND r.UsrSubmittedOn IS NOT NULL
    AND ISNULL(r.UsrIsArchived, 0) = 0
    AND r.UsrLifecycleDetails LIKE N'%VM_LIFECYCLE_V5_DRAFT%'
    AND v.UsrStatusId = @Terminating
    AND v.UsrDecommissionConfirmed = 0
    AND a.OwnerRoleId = @OperatorRole
    AND a.StatusId <> @Completed
    AND a.UsrMCITConfirmationActorId IS NULL
    AND a.UsrMCITConfirmationOn IS NULL

    AND EXISTS (SELECT 1 FROM dbo.SysProcessLog p
        JOIN dbo.SysSchema s ON s.Id=p.SysSchemaId
        WHERE p.Id=@Process AND s.UId=@ProcessSchema
          AND p.CompleteDate IS NULL)
    AND NOT EXISTS (SELECT 1 FROM dbo.UsrMCITTerminationConfirmation other
        WITH (UPDLOCK,HOLDLOCK) WHERE other.UsrActivityId=@Activity
          AND other.Id<>c.Id);

SELECT @@ROWCOUNT;
";

    using (var db = uc.EnsureDBConnection())
    {
        int attached = new CustomQuery(uc, sql)
            .WithParameter("Actor",
                uc.CurrentUser.ContactId)
            .WithParameter("Process", processId)
            .WithParameter("Request", requestId)
            .WithParameter("Activity", activityId)
            .WithParameter("Pending", Pending)
            .WithParameter("Terminating", Terminating)
            .WithParameter("Completed", Completed)
            .WithParameter("OperatorRole", OperatorRole)
            .WithParameter("TaskElement", TaskElement)
            .WithParameter("ProcessSchema",
                new Guid(
                    "0085C37F-A9D8-4DF9-9F99-77EDA2F3A3C9"))
            .ExecuteScalar<int>(db);

        if (attached != 1)
        {
            throw new InvalidOperationException(
                "Termination reservation attachment rejected: wrong process, state or duplicate task.");
        }
    }
}
        public static void Execute(UserConnection processConnection, Guid processId,
            Guid requestId, Guid taskId) {
            if (processConnection == null || processId == Guid.Empty ||
                requestId == Guid.Empty || taskId == Guid.Empty)
                throw new InvalidOperationException("Termination task correlation is missing.");

            Guid vmId, contractId, actorId;
            string login;
            using (var db = processConnection.EnsureDBConnection()) {
                db.StartTransaction(IsolationLevel.Serializable);
                try {
                    var lockResult = new CustomQuery(processConnection,
                        "DECLARE @R int; EXEC @R=sys.sp_getapplock @Resource=@Key," +
                        "@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=15000; SELECT @R")
                        .WithParameter("Key", "MCIT-VerifiedTermination-" + requestId)
                        .ExecuteScalar<int>(db);
                    if (lockResult < 0) throw new InvalidOperationException("Termination execution is busy.");
                    const string sql = @"
SELECT r.UsrTargetVirtualMachineId,r.UsrContractId,a.UsrMCITConfirmationActorId,u.Name
FROM dbo.UsrVMRequest r WITH(UPDLOCK,HOLDLOCK)
JOIN dbo.Activity a WITH(UPDLOCK,HOLDLOCK) ON a.UsrMCITVMRequestId=r.Id AND a.Id=@Task
JOIN dbo.UsrMCITTerminationConfirmation c WITH(UPDLOCK,HOLDLOCK)
 ON c.UsrActivityId=a.Id AND c.UsrRequestId=r.Id
 AND c.UsrProcessInstanceId=@Process AND c.UsrVirtualMachineId=r.UsrTargetVirtualMachineId
 AND c.UsrState=N'Confirmed' AND c.UsrConfirmedById=a.UsrMCITConfirmationActorId
 AND c.UsrConfirmedOn=a.UsrMCITConfirmationOn
JOIN dbo.SysProcessLog p ON p.Id=c.UsrProcessInstanceId
JOIN dbo.SysSchema s ON s.Id=p.SysSchemaId AND s.UId=@ProcessSchema
JOIN dbo.SysAdminUnit u ON u.ContactId=a.UsrMCITConfirmationActorId
 AND u.Active=1 AND u.SysAdminUnitTypeValue=4
WHERE r.Id=@Request AND r.UsrStatusId=@Pending AND r.UsrLifecycleAction=N'terminate'
 AND r.UsrSubmittedOn IS NOT NULL AND ISNULL(r.UsrIsArchived,0)=0
 AND r.UsrLifecycleDetails LIKE N'%VM_LIFECYCLE_V5_DRAFT%'
 AND a.StatusId=@Completed AND a.ResultId=@Successful
 AND a.OwnerRoleId=@OperatorRole AND a.UsrMCITConfirmationOn IS NOT NULL
 AND a.UsrMCITConfirmationActorId IS NOT NULL
 AND (SELECT COUNT(*) FROM dbo.Activity x WITH(UPDLOCK,HOLDLOCK)
      WHERE x.UsrMCITVMRequestId=r.Id AND x.UsrMCITConfirmationActorId IS NOT NULL)=1
 AND (SELECT COUNT(*) FROM dbo.UsrVMRequestItem i WHERE i.UsrRequestId=r.Id)=0
 AND (SELECT COUNT(*) FROM dbo.SysUserInRole m
      WHERE m.SysUserId=u.Id AND m.SysRoleId=@OperatorRole)=1";
                    using (var reader = new CustomQuery(processConnection, sql)
                        .WithParameter("Task", taskId).WithParameter("Process", processId)
                        .WithParameter("TaskElement", TaskElement)
                        .WithParameter("ProcessSchema", new Guid("0085C37F-A9D8-4DF9-9F99-77EDA2F3A3C9"))
                        .WithParameter("Request", requestId).WithParameter("Pending", Pending)
                        .WithParameter("Completed", Completed).WithParameter("Successful", Successful)
                        .WithParameter("OperatorRole", OperatorRole).ExecuteReader(db)) {
                        if (!reader.Read()) throw new UnauthorizedAccessException(
                            "Approved termination and exact operator task evidence required.");
                        vmId = reader.GetGuid(0);
                        contractId = reader.GetGuid(1);
                        actorId = reader.GetGuid(2);
                        login = reader.GetString(3);
                        if (reader.Read()) throw new InvalidOperationException("Ambiguous termination task.");
                    }
                    int approvals = new CustomQuery(processConnection, @"
WITH lastReview AS (
 SELECT UsrStageId,UsrDecisionId,UsrIsCompleted,UsrDecidedById,
 ROW_NUMBER() OVER(PARTITION BY UsrStageId ORDER BY UsrReviewRound DESC,UsrDecidedOn DESC,Id DESC) rn
 FROM dbo.UsrRequestApproval WITH(UPDLOCK,HOLDLOCK)
 WHERE UsrRequestId=@Request AND UsrStageId IN(@Finance,@Technical))
SELECT COUNT(*) FROM lastReview WHERE rn=1 AND UsrIsCompleted=1
 AND UsrDecisionId=@Approved AND UsrDecidedById IS NOT NULL")
                        .WithParameter("Request", requestId)
                        .WithParameter("Finance", new Guid("A7999B08-2803-4B7C-B381-D66B99089CEA"))
                        .WithParameter("Technical", new Guid("49F3C5D8-4FFA-452F-872E-63309E4FCAFA"))
                        .WithParameter("Approved", new Guid("4E327A21-B74E-4A0F-8C7C-06D4DA404C43"))
                        .ExecuteScalar<int>(db);
                    if (approvals != 2) throw new InvalidOperationException("Approved reviews are missing.");
                    db.CommitTransaction();
                } catch { db.RollbackTransaction(); throw; }
            }

            // Reconstitute the authenticated human who completed the immutable task;
            // the process's SYSTEM connection never grants itself decommission rights.
            using (var actor = new UserConnection(processConnection.AppConnection)) {
                actor.Initialize();
                actor.Login(login, TimeZoneInfo.Utc, false);
                if (actor.CurrentUser == null || actor.CurrentUser.ContactId != actorId)
                    throw new UnauthorizedAccessException("Operator identity is no longer valid.");
                actor.DBSecurityEngine.CheckCanExecuteOperation("UsrMCITConfirmVMDecommission");
                if (!UsrMCITDataScopeRuntime.ReadAuthorizedContractIds(actor).Contains(contractId) ||
                    !UsrMCITDataScopeRuntime.ReadAuthorizedOperationalRecordIds(actor,"UsrVMRequest").Contains(requestId) ||
                    !UsrMCITDataScopeRuntime.ReadAuthorizedOperationalRecordIds(actor,"UsrVirtualMachine").Contains(vmId))
                    throw new UnauthorizedAccessException("Operator no longer has termination scope.");
                var task = actor.EntitySchemaManager.GetInstanceByName("Activity").CreateEntity(actor);
                task.UseAdminRights = true;
                if (!task.FetchFromDB(taskId, false) ||
                    task.GetTypedColumnValue<Guid>("UsrMCITConfirmationActorId") != actorId)
                    throw new UnauthorizedAccessException("Native activity read access or evidence denied.");
                var vm = actor.EntitySchemaManager.GetInstanceByName("UsrVirtualMachine").CreateEntity(actor);
                vm.UseAdminRights = true;
                if (!vm.FetchFromDB(vmId, false) ||
                    vm.GetTypedColumnValue<Guid>("UsrContractId") != contractId)
                    throw new UnauthorizedAccessException("Native VM access denied.");
                var security = actor.DBSecurityEngine;
                if ((security.GetEntitySchemaOperationsRightLevel(actor.CurrentUser.Id,
                        "Activity") & SchemaOperationRightLevels.CanEdit) == 0 ||
                    (security.GetEntitySchemaRecordRightLevel(actor.CurrentUser.Id,
                        "Activity", taskId) & SchemaRecordRightLevels.CanEdit) == 0)
                    throw new UnauthorizedAccessException("Native Activity edit permission denied.");
                if ((security.GetEntitySchemaOperationsRightLevel(actor.CurrentUser.Id,
                        "UsrVirtualMachine") & SchemaOperationRightLevels.CanEdit) == 0 ||
                    (security.GetEntitySchemaRecordRightLevel(actor.CurrentUser.Id,
                        "UsrVirtualMachine", vmId) & SchemaRecordRightLevels.CanEdit) == 0)
                    throw new UnauthorizedAccessException("Native VM edit permission denied.");
                var status = vm.GetTypedColumnValue<Guid>("UsrStatusId");
                if (status != Terminating && status != Terminated)
                    throw new InvalidOperationException("VM termination state changed.");
                var result = new UsrMCITVMTerminationRestorationService(actor)
                    .FinalizeConfirmedTermination(vmId, contractId, vmId,
                        requestId, taskId, processId);
                if (result == null || !result.Success)
                    throw new InvalidOperationException("Verified atomic termination failed.");
            }
        }
    }
}
