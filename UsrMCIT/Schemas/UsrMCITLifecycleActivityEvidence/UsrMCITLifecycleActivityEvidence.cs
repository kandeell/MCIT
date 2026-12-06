using System;
using System.Linq;
using System.Web;
using Terrasoft.Core;
using Terrasoft.Core.DB;
using Terrasoft.Core.Entities;
using Terrasoft.Core.Entities.Events;

namespace Terrasoft.Configuration {
    // Runs on the native Activity save, with that save's authenticated UserConnection.
    // No BPMN parameter, task owner or ModifiedBy value is accepted as the operator.
    [EntityEventListener(SchemaName = "Activity")]
    public sealed class UsrMCITLifecycleActivityEvidence : BaseEntityEventListener {
        private static readonly Guid Completed =
            new Guid("4BDBB88F-58E6-DF11-971B-001D60E938C6");
        private static readonly Guid Successful =
            new Guid("632AFDD2-F616-4EA6-87D2-8ED38EED8AFF");
        private static readonly Guid OperatorRole =
            new Guid("A2C5BBB3-76CC-45AD-9BB5-9D11668F4B18");
        private static readonly Guid Pending =
            new Guid("D16B6935-B617-41C3-9ACD-08B4034AB2A8");
        private static readonly Guid Terminating =
            new Guid("F70A3E1A-DED5-40CC-B75D-0F8B659BF3A1");
        private static readonly Guid TaskElement =
            new Guid("2986861B-95B1-4C29-A0B4-33B796833FFA");
        private static readonly Guid ProcessSchema =
            new Guid("0085C37F-A9D8-4DF9-9F99-77EDA2F3A3C9");

        public override void OnInserting(object sender, EntityBeforeEventArgs e) {
            base.OnInserting(sender, e);
            var task = (Entity)sender;
            if (task.GetTypedColumnValue<Guid>("UsrMCITConfirmationActorId") != Guid.Empty ||
                task.GetTypedColumnValue<DateTime>("UsrMCITConfirmationOn") != DateTime.MinValue)
                throw new UnauthorizedAccessException("Confirmation evidence cannot be supplied on task creation.");
            var requestId = task.GetTypedColumnValue<Guid>("UsrMCITVMRequestId");
            if (requestId == Guid.Empty) return;
            var uc = task.UserConnection;
            using (var db = uc.EnsureDBConnection()) {
                var isTermination = new CustomQuery(uc,
                    "SELECT COUNT(*) FROM dbo.UsrVMRequest WHERE Id=@Request AND UsrLifecycleAction=N'terminate'")
                    .WithParameter("Request", requestId).ExecuteScalar<int>(db);
                if (isTermination == 0) return;
                var eligible = new CustomQuery(uc, @"
SELECT COUNT(*) FROM dbo.UsrMCITTerminationConfirmation c WITH(UPDLOCK,HOLDLOCK)
WHERE c.UsrRequestId=@Request AND c.UsrState=N'Pending' AND c.UsrActivityId IS NULL
 AND NOT EXISTS(SELECT 1 FROM dbo.Activity a WITH(UPDLOCK,HOLDLOCK)
 WHERE a.UsrMCITVMRequestId=@Request)")
                    .WithParameter("Request",requestId).ExecuteScalar<int>(db);
                if (eligible != 1)
                    throw new UnauthorizedAccessException("Termination task reservation or duplicate check failed.");
            }
        }

        public override void OnDeleting(object sender, EntityBeforeEventArgs e) {
            base.OnDeleting(sender, e);
            var task = (Entity)sender;
            if (task.GetTypedColumnValue<Guid>("UsrMCITConfirmationActorId") != Guid.Empty)
                throw new UnauthorizedAccessException("Completed decommission evidence cannot be deleted.");
            using (var db = task.UserConnection.EnsureDBConnection()) {
                var protectedRow = new CustomQuery(task.UserConnection, @"
SELECT COUNT(*) FROM dbo.UsrMCITTerminationConfirmation WITH(UPDLOCK,HOLDLOCK)
WHERE UsrActivityId=@Activity AND UsrState IN(N'Pending',N'Confirmed',N'Processed')")
                    .WithParameter("Activity",task.PrimaryColumnValue).ExecuteScalar<int>(db);
                if (protectedRow != 0)
                    throw new UnauthorizedAccessException("Registered termination tasks cannot be deleted.");
            }
        }

        public override void OnUpdating(object sender, EntityBeforeEventArgs e) {
            base.OnUpdating(sender, e);
            var task = (Entity)sender;
            var requestId = task.GetTypedColumnValue<Guid>("UsrMCITVMRequestId");
            var oldRequest = task.GetTypedOldColumnValue<Guid>("UsrMCITVMRequestId");
            if (oldRequest != requestId)
                throw new UnauthorizedAccessException("MCIT activity request correlation is immutable.");
            var oldActor = task.GetTypedOldColumnValue<Guid>("UsrMCITConfirmationActorId");
            var oldTime = task.GetTypedOldColumnValue<DateTime>("UsrMCITConfirmationOn");
            if (oldActor != task.GetTypedColumnValue<Guid>("UsrMCITConfirmationActorId") ||
                oldTime != task.GetTypedColumnValue<DateTime>("UsrMCITConfirmationOn"))
                throw new UnauthorizedAccessException("MCIT confirmation evidence is server managed.");
            if (requestId == Guid.Empty) return;
            var uc = task.UserConnection;
            var request = uc.EntitySchemaManager.GetInstanceByName("UsrVMRequest").CreateEntity(uc);
            request.UseAdminRights = true;
            if (!request.FetchFromDB(requestId, false))
                throw new UnauthorizedAccessException("MCIT request is inaccessible.");
            if (!String.Equals(request.GetTypedColumnValue<string>("UsrLifecycleAction"),
                    "terminate", StringComparison.Ordinal)) return;
            using (var db = uc.EnsureDBConnection()) {
                var registered = new CustomQuery(uc,
                    "SELECT COUNT(*) FROM dbo.UsrMCITTerminationConfirmation WHERE UsrActivityId=@Activity")
                    .WithParameter("Activity",task.PrimaryColumnValue).ExecuteScalar<int>(db);
                if (registered != 0) {
                    if (task.GetTypedOldColumnValue<Guid>("OwnerRoleId") !=
                        task.GetTypedColumnValue<Guid>("OwnerRoleId"))
                        throw new UnauthorizedAccessException("Registered task role is immutable.");
                    var priorOwner = task.GetTypedOldColumnValue<Guid>("OwnerId");
                    var nextOwner = task.GetTypedColumnValue<Guid>("OwnerId");
                    if (priorOwner != nextOwner) {
                        // A role member may claim an unassigned task personally once.
                        // Another operator cannot reassign or replace the claim.
                        if (priorOwner != Guid.Empty || uc.CurrentUser == null ||
                            nextOwner != uc.CurrentUser.ContactId ||
                            task.GetTypedColumnValue<Guid>("OwnerRoleId") != OperatorRole)
                            throw new UnauthorizedAccessException("Protected task reassignment denied.");
                        uc.DBSecurityEngine.CheckCanExecuteOperation("UsrMCITConfirmVMDecommission");
                        var member = new CustomQuery(uc,
                            "SELECT COUNT(*) FROM dbo.SysUserInRole WHERE SysUserId=@User AND SysRoleId=@Role")
                            .WithParameter("User",uc.CurrentUser.Id)
                            .WithParameter("Role",OperatorRole).ExecuteScalar<int>(db);
                        if (member != 1)
                            throw new UnauthorizedAccessException("Operator role required to claim task.");
                        var claimContractId = request.GetTypedColumnValue<Guid>("UsrContractId");
                        var claimVmId = request.GetTypedColumnValue<Guid>("UsrTargetVirtualMachineId");
                        var security = uc.DBSecurityEngine;
                        if (!UsrMCITDataScopeRuntime.ReadAuthorizedContractIds(uc).Contains(claimContractId) ||
                            !UsrMCITDataScopeRuntime.ReadAuthorizedOperationalRecordIds(uc,"UsrVMRequest").Contains(requestId) ||
                            !UsrMCITDataScopeRuntime.ReadAuthorizedOperationalRecordIds(uc,"UsrVirtualMachine").Contains(claimVmId) ||
                            (security.GetEntitySchemaOperationsRightLevel(uc.CurrentUser.Id,"Activity") &
                                SchemaOperationRightLevels.CanEdit)==0 ||
                            (security.GetEntitySchemaRecordRightLevel(uc.CurrentUser.Id,"Activity",
                                task.PrimaryColumnValue) & SchemaRecordRightLevels.CanEdit)==0)
                            throw new UnauthorizedAccessException("Task claim scope or native edit permission denied.");
                    }
                }
            }
            var before = task.GetTypedOldColumnValue<Guid>("StatusId");
            var after = task.GetTypedColumnValue<Guid>("StatusId");
           if (before == Completed) {
    var previousOwner =
        task.GetTypedOldColumnValue<Guid>("OwnerId");

    var currentOwner =
        task.GetTypedColumnValue<Guid>("OwnerId");

    var previousResult =
        task.GetTypedOldColumnValue<Guid>("ResultId");

    var currentResult =
        task.GetTypedColumnValue<Guid>("ResultId");

    var previousRole =
        task.GetTypedOldColumnValue<Guid>("OwnerRoleId");

    var currentRole =
        task.GetTypedColumnValue<Guid>("OwnerRoleId");

    // Permit only a previously authorized claim by the
    // same operator who already confirmed decommissioning.
    bool validOwner =
        previousOwner == currentOwner ||
        (
            previousOwner == Guid.Empty &&
            oldActor != Guid.Empty &&
            currentOwner == oldActor &&
            uc.CurrentUser != null &&
            uc.CurrentUser.ContactId == oldActor
        );

    if (after != Completed ||
        previousResult != currentResult ||
        previousRole != currentRole ||
        currentRole != OperatorRole ||
        !validOwner)
    {
        throw new UnauthorizedAccessException(
            "Completed confirmation cannot be changed. " +
            "StatusChanged=" + (after != Completed) +
            "; ResultChanged=" +
                (previousResult != currentResult) +
            "; RoleChanged=" +
                (previousRole != currentRole) +
            "; OwnerChanged=" +
                (previousOwner != currentOwner) +
            "; ValidOwner=" + validOwner);
    }

    using (var db = uc.EnsureDBConnection()) {
        var evidenceCount = new CustomQuery(uc, @"
SELECT COUNT(*)
FROM dbo.UsrMCITTerminationConfirmation c
JOIN dbo.Activity a
    ON a.Id = c.UsrActivityId
    AND a.UsrMCITVMRequestId = c.UsrRequestId
WHERE c.UsrActivityId = @Activity
  AND c.UsrRequestId = @Request
  AND (
      (
          @Result = @Successful
          AND c.UsrState IN (N'Confirmed', N'Processed')
          AND c.UsrConfirmedById = @Actor
AND c.UsrConfirmedOn IS NOT NULL
AND c.UsrConfirmedOn = a.UsrMCITConfirmationOn
AND c.UsrConfirmedById = a.UsrMCITConfirmationActorId
			)
      OR
      (
          @Result <> @Successful
          AND c.UsrState = N'Canceled'
          AND c.UsrConfirmedById IS NULL
          AND c.UsrConfirmedOn IS NULL
          AND @Actor = @Empty
      )
  )")
            .WithParameter("Activity", task.PrimaryColumnValue)
            .WithParameter("Request", requestId)
            .WithParameter("Result", currentResult)
            .WithParameter("Successful", Successful)
            .WithParameter("Actor", oldActor)
        
            .WithParameter("Empty", Guid.Empty)
            .ExecuteScalar<int>(db);

        if (evidenceCount != 1)
            throw new UnauthorizedAccessException(
                "Persisted confirmation evidence mismatch.");
    }

    return;
}
            if (after != Completed) return;
            if (task.GetTypedColumnValue<Guid>("OwnerRoleId") != OperatorRole ||
                request.GetTypedColumnValue<Guid>("UsrStatusId") != Pending ||
                request.GetTypedColumnValue<Guid>("UsrTargetVirtualMachineId") == Guid.Empty ||
                oldActor != Guid.Empty || oldTime != DateTime.MinValue)
                throw new UnauthorizedAccessException("Invalid decommission task completion.");
            var context = HttpContext.Current;
            var identity = context == null ? null : context.User == null ? null : context.User.Identity;
            if (identity == null || !identity.IsAuthenticated ||
                uc.CurrentUser == null || uc.CurrentUser.ContactId == Guid.Empty ||
                !String.Equals(identity.Name, uc.CurrentUser.Name, StringComparison.OrdinalIgnoreCase))
                throw new UnauthorizedAccessException("Authenticated operator session required.");
            var actor = uc.CurrentUser.ContactId;
            var assigned = task.GetTypedColumnValue<Guid>("OwnerId");
            if (assigned != Guid.Empty && assigned != actor)
                throw new UnauthorizedAccessException("Task is assigned to a different operator.");
            uc.DBSecurityEngine.CheckCanExecuteOperation("UsrMCITConfirmVMDecommission");
            var rights = uc.DBSecurityEngine;
            if ((rights.GetEntitySchemaOperationsRightLevel(uc.CurrentUser.Id, "Activity") &
                    SchemaOperationRightLevels.CanEdit) == 0 ||
                (rights.GetEntitySchemaRecordRightLevel(uc.CurrentUser.Id, "Activity",
                    task.PrimaryColumnValue) & SchemaRecordRightLevels.CanEdit) == 0)
                throw new UnauthorizedAccessException("Native Activity edit permission denied.");
            var contractId = request.GetTypedColumnValue<Guid>("UsrContractId");
            var vmId = request.GetTypedColumnValue<Guid>("UsrTargetVirtualMachineId");
            if (!UsrMCITDataScopeRuntime.ReadAuthorizedContractIds(uc).Contains(contractId) ||
                !UsrMCITDataScopeRuntime.ReadAuthorizedOperationalRecordIds(uc, "UsrVMRequest").Contains(requestId) ||
                !UsrMCITDataScopeRuntime.ReadAuthorizedOperationalRecordIds(uc, "UsrVirtualMachine").Contains(vmId))
                throw new UnauthorizedAccessException("Operator contract or VM scope denied.");
            using (var db = uc.EnsureDBConnection()) {
                var valid = new CustomQuery(uc, @"
SELECT COUNT(*) FROM dbo.SysAdminUnit u
JOIN dbo.SysUserInRole m ON m.SysUserId=u.Id
JOIN dbo.UsrMCITTerminationConfirmation c WITH(UPDLOCK,HOLDLOCK)
 ON c.UsrRequestId=@Request AND c.UsrActivityId=@TaskId
 AND c.UsrVirtualMachineId=@Vm AND c.UsrState=N'Pending'
JOIN dbo.SysProcessLog pl ON pl.Id=c.UsrProcessInstanceId
JOIN dbo.SysSchema ps ON ps.Id=pl.SysSchemaId
WHERE u.Id=@UserId AND u.ContactId=@Actor AND u.Active=1
AND m.SysRoleId=@RoleId
AND ps.UId=@ProcessSchema
AND EXISTS (SELECT 1 FROM dbo.UsrVirtualMachine v
 WHERE v.Id=@Vm AND v.UsrContractId=@Contract AND v.UsrStatusId=@Terminating
 AND v.UsrDecommissionConfirmed=0)
AND (SELECT COUNT(*) FROM dbo.Activity a
 WHERE a.UsrMCITVMRequestId=@Request AND a.OwnerRoleId=@RoleId
 AND a.Id<>@TaskId AND a.UsrMCITConfirmationActorId IS NOT NULL)=0")
                    .WithParameter("UserId", uc.CurrentUser.Id)
                    .WithParameter("Actor", actor).WithParameter("RoleId", OperatorRole)
                    .WithParameter("Vm", vmId).WithParameter("Contract", contractId)
                    .WithParameter("Terminating", Terminating)
                    .WithParameter("Request", requestId)
                    .WithParameter("TaskId", task.PrimaryColumnValue)
                    .WithParameter("ProcessSchema", ProcessSchema)
                    .ExecuteScalar<int>(db);
                if (valid != 1)
                    throw new UnauthorizedAccessException("Operator role, VM state or prior confirmation invalid.");
            }
            if (task.GetTypedColumnValue<Guid>("ResultId") == Successful) {
                task.SetColumnValue("UsrMCITConfirmationActorId", actor);
                task.SetColumnValue("UsrMCITConfirmationOn", DateTime.UtcNow);
            }
        }

        public override void OnUpdated(object sender, EntityAfterEventArgs e) {
            base.OnUpdated(sender,e);
            var task = (Entity)sender;
            if (task.GetTypedColumnValue<Guid>("StatusId") != Completed ||
                task.GetTypedOldColumnValue<Guid>("StatusId") == Completed) return;
            var uc = task.UserConnection;
            var activityId = task.PrimaryColumnValue;
            var requestId = task.GetTypedColumnValue<Guid>("UsrMCITVMRequestId");
            if (requestId == Guid.Empty) return;
            using (var db = uc.EnsureDBConnection()) {
                if (new CustomQuery(uc,
                    "SELECT COUNT(*) FROM dbo.UsrVMRequest WHERE Id=@Request AND UsrLifecycleAction=N'terminate'")
                    .WithParameter("Request",requestId).ExecuteScalar<int>(db)==0) return;
                var changed = new CustomQuery(uc, @"
UPDATE c SET UsrState=CASE WHEN a.ResultId=@Successful THEN N'Confirmed' ELSE N'Canceled' END,
 UsrConfirmedById=CASE WHEN a.ResultId=@Successful THEN a.UsrMCITConfirmationActorId ELSE NULL END,
 UsrConfirmedOn=CASE WHEN a.ResultId=@Successful THEN a.UsrMCITConfirmationOn ELSE NULL END,
 ModifiedOn=SYSUTCDATETIME(), ModifiedById=@Actor
FROM dbo.UsrMCITTerminationConfirmation c WITH(UPDLOCK,HOLDLOCK)
JOIN dbo.Activity a ON a.Id=c.UsrActivityId
WHERE a.Id=@Activity AND a.StatusId=@Completed AND c.UsrState=N'Pending'
 AND a.UsrMCITVMRequestId=c.UsrRequestId
 AND ((a.ResultId=@Successful AND a.UsrMCITConfirmationActorId=@Actor
       AND a.UsrMCITConfirmationOn IS NOT NULL)
      OR (a.ResultId<>@Successful AND a.UsrMCITConfirmationActorId IS NULL));
SELECT @@ROWCOUNT;")
                    .WithParameter("Activity",activityId)
                    .WithParameter("Completed",Completed)
                    .WithParameter("Successful",Successful)
                    .WithParameter("Actor",uc.CurrentUser.ContactId)
                    .ExecuteScalar<int>(db);
                // Other Activities and repeated no-op saves must not alter the confirmation.
                if (changed == 0)
                    throw new UnauthorizedAccessException("Registered confirmation evidence was not committed.");
            }
        }
    }
}
