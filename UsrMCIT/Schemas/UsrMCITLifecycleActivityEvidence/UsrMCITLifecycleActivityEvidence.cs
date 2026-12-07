
using System;
using System.Linq;
using System.Web;
using Terrasoft.Core;
using Terrasoft.Core.DB;
using Terrasoft.Core.Entities;
using Terrasoft.Core.Entities.Events;

namespace Terrasoft.Configuration {

    // Runs on the native Activity save, with that save's
    // authenticated UserConnection.
    // No BPMN parameter, task owner or ModifiedBy value
    // is accepted as the operator.

    [EntityEventListener(SchemaName = "Activity")]
    public sealed class UsrMCITLifecycleActivityEvidence
        : BaseEntityEventListener {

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


        // =====================================================
        // ON INSERTING
        // =====================================================

        public override void OnInserting(
            object sender,
            EntityBeforeEventArgs e) {

            base.OnInserting(sender, e);

            var task = (Entity)sender;

            if (task.GetTypedColumnValue<Guid>(
                    "UsrMCITConfirmationActorId") != Guid.Empty ||
                task.GetTypedColumnValue<DateTime>(
                    "UsrMCITConfirmationOn") != DateTime.MinValue) {

                throw new UnauthorizedAccessException(
                    "Confirmation evidence cannot be supplied " +
                    "on task creation.");
            }

            var requestId =
                task.GetTypedColumnValue<Guid>(
                    "UsrMCITVMRequestId");

            if (requestId == Guid.Empty) {
                return;
            }

            var uc = task.UserConnection;

            using (var db = uc.EnsureDBConnection()) {

                var isTermination = new CustomQuery(uc, @"
SELECT COUNT(*)
FROM dbo.UsrVMRequest
WHERE Id = @Request
  AND UsrLifecycleAction = N'terminate'")
                    .WithParameter("Request", requestId)
                    .ExecuteScalar<int>(db);

                if (isTermination == 0) {
                    return;
                }

                var eligible = new CustomQuery(uc, @"
SELECT COUNT(*)
FROM dbo.UsrMCITTerminationConfirmation c
    WITH(UPDLOCK, HOLDLOCK)
WHERE c.UsrRequestId = @Request
  AND c.UsrState = N'Pending'
  AND c.UsrActivityId IS NULL
  AND NOT EXISTS (
      SELECT 1
      FROM dbo.Activity a WITH(UPDLOCK, HOLDLOCK)
      WHERE a.UsrMCITVMRequestId = @Request
  )")
                    .WithParameter("Request", requestId)
                    .ExecuteScalar<int>(db);

                if (eligible != 1) {
                    throw new UnauthorizedAccessException(
                        "Termination task reservation or " +
                        "duplicate check failed.");
                }
            }
        }


        // =====================================================
        // ON DELETING
        // =====================================================

        public override void OnDeleting(
            object sender,
            EntityBeforeEventArgs e) {

            base.OnDeleting(sender, e);

            var task = (Entity)sender;

            if (task.GetTypedColumnValue<Guid>(
                "UsrMCITConfirmationActorId") != Guid.Empty) {

                throw new UnauthorizedAccessException(
                    "Completed decommission evidence " +
                    "cannot be deleted.");
            }

            using (
                var db =
                    task.UserConnection.EnsureDBConnection()) {

                var protectedRow =
                    new CustomQuery(task.UserConnection, @"
SELECT COUNT(*)
FROM dbo.UsrMCITTerminationConfirmation
    WITH(UPDLOCK, HOLDLOCK)
WHERE UsrActivityId = @Activity
  AND UsrState IN (
      N'Pending',
      N'Confirmed',
      N'Processed'
  )")
                    .WithParameter(
                        "Activity",
                        task.PrimaryColumnValue)
                    .ExecuteScalar<int>(db);

                if (protectedRow != 0) {
                    throw new UnauthorizedAccessException(
                        "Registered termination tasks " +
                        "cannot be deleted.");
                }
            }
        }


        // =====================================================
        // ON UPDATING
        // =====================================================

        public override void OnUpdating(
            object sender,
            EntityBeforeEventArgs e) {

            base.OnUpdating(sender, e);

            var task = (Entity)sender;

            var requestId =
                task.GetTypedColumnValue<Guid>(
                    "UsrMCITVMRequestId");

            var oldRequest =
                task.GetTypedOldColumnValue<Guid>(
                    "UsrMCITVMRequestId");

            if (oldRequest != requestId) {
                throw new UnauthorizedAccessException(
                    "MCIT activity request correlation " +
                    "is immutable.");
            }

            var oldActor =
                task.GetTypedOldColumnValue<Guid>(
                    "UsrMCITConfirmationActorId");

            var oldTime =
                task.GetTypedOldColumnValue<DateTime>(
                    "UsrMCITConfirmationOn");

            if (oldActor !=
                    task.GetTypedColumnValue<Guid>(
                        "UsrMCITConfirmationActorId") ||
                oldTime !=
                    task.GetTypedColumnValue<DateTime>(
                        "UsrMCITConfirmationOn")) {

                throw new UnauthorizedAccessException(
                    "MCIT confirmation evidence " +
                    "is server managed.");
            }

            if (requestId == Guid.Empty) {
                return;
            }

            var uc = task.UserConnection;

            var request = uc.EntitySchemaManager
                .GetInstanceByName("UsrVMRequest")
                .CreateEntity(uc);

            request.UseAdminRights = true;

            if (!request.FetchFromDB(requestId, false)) {
                throw new UnauthorizedAccessException(
                    "MCIT request is inaccessible.");
            }

            var action = request.GetTypedColumnValue<string>(
                "UsrLifecycleAction");

            if (action == "upgrade" || action == "downgrade") {
                ValidateResizeConfirmation(task, request);
                return;
            }

            if (!String.Equals(action, "terminate",
                StringComparison.Ordinal)) {
                return;
            }


            // =================================================
            // VALIDATE REGISTERED ACTIVITY ROLE AND OWNER
            // =================================================

            using (var db = uc.EnsureDBConnection()) {

                var registered = new CustomQuery(uc, @"
SELECT COUNT(*)
FROM dbo.UsrMCITTerminationConfirmation
WHERE UsrActivityId = @Activity")
                    .WithParameter(
                        "Activity",
                        task.PrimaryColumnValue)
                    .ExecuteScalar<int>(db);

                if (registered != 0) {

                    if (task.GetTypedOldColumnValue<Guid>(
                            "OwnerRoleId") !=
                        task.GetTypedColumnValue<Guid>(
                            "OwnerRoleId")) {

                        throw new UnauthorizedAccessException(
                            "Registered task role is immutable.");
                    }

                    var priorOwner =
                        task.GetTypedOldColumnValue<Guid>(
                            "OwnerId");

                    var nextOwner =
                        task.GetTypedColumnValue<Guid>(
                            "OwnerId");

                    if (priorOwner != nextOwner) {

                        // A role member may claim an unassigned
                        // task personally once.
                        // Another operator cannot reassign or
                        // replace the claim.

                        if (priorOwner != Guid.Empty ||
                            uc.CurrentUser == null ||
                            nextOwner !=
                                uc.CurrentUser.ContactId ||
                            task.GetTypedColumnValue<Guid>(
                                "OwnerRoleId") != OperatorRole) {

                            throw new UnauthorizedAccessException(
                                "Protected task reassignment denied.");
                        }

                        uc.DBSecurityEngine
                            .CheckCanExecuteOperation(
                                "UsrMCITConfirmVMDecommission");

                        var member = new CustomQuery(uc, @"
SELECT COUNT(*)
FROM dbo.SysUserInRole
WHERE SysUserId = @User
  AND SysRoleId = @Role")
                            .WithParameter(
                                "User",
                                uc.CurrentUser.Id)
                            .WithParameter(
                                "Role",
                                OperatorRole)
                            .ExecuteScalar<int>(db);

                        if (member != 1) {
                            throw new UnauthorizedAccessException(
                                "Operator role required to claim task.");
                        }

                        var claimContractId =
                            request.GetTypedColumnValue<Guid>(
                                "UsrContractId");

                        var claimVmId =
                            request.GetTypedColumnValue<Guid>(
                                "UsrTargetVirtualMachineId");

                        var security = uc.DBSecurityEngine;

                        if (!UsrMCITDataScopeRuntime
                                .ReadAuthorizedContractIds(uc)
                                .Contains(claimContractId) ||

                            !UsrMCITDataScopeRuntime
                                .ReadAuthorizedOperationalRecordIds(
                                    uc,
                                    "UsrVMRequest")
                                .Contains(requestId) ||

                            !UsrMCITDataScopeRuntime
                                .ReadAuthorizedOperationalRecordIds(
                                    uc,
                                    "UsrVirtualMachine")
                                .Contains(claimVmId) ||

                            (security
                                .GetEntitySchemaOperationsRightLevel(
                                    uc.CurrentUser.Id,
                                    "Activity") &
                                SchemaOperationRightLevels.CanEdit)
                                    == 0 ||

                            (security
                                .GetEntitySchemaRecordRightLevel(
                                    uc.CurrentUser.Id,
                                    "Activity",
                                    task.PrimaryColumnValue) &
                                SchemaRecordRightLevels.CanEdit)
                                    == 0) {

                            throw new UnauthorizedAccessException(
                                "Task claim scope or native " +
                                "edit permission denied.");
                        }
                    }
                }
            }


            var before =
                task.GetTypedOldColumnValue<Guid>("StatusId");

            var after =
                task.GetTypedColumnValue<Guid>("StatusId");


            // =================================================
            // COMPLETED ACTIVITY SYNCHRONIZATION
            //
            // Existing validation preserved.
            // Detailed diagnostics added for evidence mismatch.
            // =================================================

            if (before == Completed) {

                var previousOwner =
                    task.GetTypedOldColumnValue<Guid>(
                        "OwnerId");

                var currentOwner =
                    task.GetTypedColumnValue<Guid>(
                        "OwnerId");

                var previousResult =
                    task.GetTypedOldColumnValue<Guid>(
                        "ResultId");

                var currentResult =
                    task.GetTypedColumnValue<Guid>(
                        "ResultId");

                var previousRole =
                    task.GetTypedOldColumnValue<Guid>(
                        "OwnerRoleId");

                var currentRole =
                    task.GetTypedColumnValue<Guid>(
                        "OwnerRoleId");


                // Permit only a previously authorized claim
                // by the same operator who already confirmed
                // decommissioning.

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
                    !validOwner) {

                    throw new UnauthorizedAccessException(
                        "Completed confirmation cannot be changed. " +

                        "StatusChanged=" +
                            (after != Completed) +

                        "; ResultChanged=" +
                            (previousResult != currentResult) +

                        "; RoleChanged=" +
                            (previousRole != currentRole) +

                        "; OwnerChanged=" +
                            (previousOwner != currentOwner) +

                        "; ValidOwner=" + validOwner);
                }


                using (var db = uc.EnsureDBConnection()) {

                    // Native Activity synchronization can re-enter before this
                    // listener's outer OnUpdated callback. Use only evidence
                    // already stored by the authenticated first completion.
                    var persistedEvidenceMatches = CommitPersistedEvidence(task);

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
          AND c.UsrConfirmedById =
              a.UsrMCITConfirmationActorId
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
                        .WithParameter(
                            "Activity",
                            task.PrimaryColumnValue)
                        .WithParameter(
                            "Request",
                            requestId)
                        .WithParameter(
                            "Result",
                            currentResult)
                        .WithParameter(
                            "Successful",
                            Successful)
                        .WithParameter(
                            "Actor",
                            oldActor)
                        .WithParameter(
                            "Empty",
                            Guid.Empty)
                        .ExecuteScalar<int>(db);


                    // =========================================
                    // NEW: DETAILED SECOND-SAVE DIAGNOSTICS
                    //
                    // Does not bypass or relax the original
                    // evidence validation.
                    // =========================================

                    if (evidenceCount != 1 || !persistedEvidenceMatches) {

                        var diagnostic = new CustomQuery(uc, @"
SELECT CONCAT(
    'ReservationCount=',
    COUNT(*),

    '; RequestMatches=',
    COUNT(
        CASE
            WHEN c.UsrRequestId = @Request
             AND a.UsrMCITVMRequestId = @Request
            THEN 1
        END
    ),

    '; Pending=',
    COUNT(
        CASE
            WHEN c.UsrState = N'Pending'
            THEN 1
        END
    ),

    '; Confirmed=',
    COUNT(
        CASE
            WHEN c.UsrState = N'Confirmed'
            THEN 1
        END
    ),

    '; Processed=',
    COUNT(
        CASE
            WHEN c.UsrState = N'Processed'
            THEN 1
        END
    ),

    '; Canceled=',
    COUNT(
        CASE
            WHEN c.UsrState = N'Canceled'
            THEN 1
        END
    ),

    '; PersistedStatusCompleted=',
    COUNT(
        CASE
            WHEN a.StatusId = @Completed
            THEN 1
        END
    ),

    '; PersistedResultMatchesEntity=',
    COUNT(
        CASE
            WHEN ISNULL(a.ResultId, @Empty) = @Result
            THEN 1
        END
    ),

    '; PersistedActorMatchesEntity=',
    COUNT(
        CASE
            WHEN ISNULL(
                a.UsrMCITConfirmationActorId,
                @Empty
            ) = @Actor
            THEN 1
        END
    ),

    '; EvidenceActorMatchesEntity=',
    COUNT(
        CASE
            WHEN ISNULL(
                c.UsrConfirmedById,
                @Empty
            ) = @Actor
            THEN 1
        END
    ),

    '; PersistedActorsMatch=',
    COUNT(
        CASE
            WHEN c.UsrConfirmedById =
                a.UsrMCITConfirmationActorId
            THEN 1
        END
    ),

    '; PersistedTimestampsMatch=',
    COUNT(
        CASE
            WHEN c.UsrConfirmedOn IS NOT NULL
             AND c.UsrConfirmedOn =
                 a.UsrMCITConfirmationOn
            THEN 1
        END
    )
)
FROM dbo.UsrMCITTerminationConfirmation c
LEFT JOIN dbo.Activity a
    ON a.Id = c.UsrActivityId
WHERE c.UsrActivityId = @Activity")
                            .WithParameter(
                                "Activity",
                                task.PrimaryColumnValue)
                            .WithParameter(
                                "Request",
                                requestId)
                            .WithParameter(
                                "Completed",
                                Completed)
                            .WithParameter(
                                "Result",
                                currentResult)
                            .WithParameter(
                                "Actor",
                                oldActor)
                            .WithParameter(
                                "Empty",
                                Guid.Empty)
                            .ExecuteScalar<string>(db);


                        throw new UnauthorizedAccessException(
                            "Persisted confirmation evidence mismatch. " +

                            "EvidenceCount=" + evidenceCount +

                            "; EntityActorEmpty=" +
                                (oldActor == Guid.Empty) +

                            "; EntityResultSuccessful=" +
                                (currentResult == Successful) +

                            "; " + diagnostic);
                    }
                }

                // Completed-to-completed synchronization
                // does not create new confirmation evidence.

                return;
            }


            // =================================================
            // FIRST TRANSITION TO COMPLETED
            // =================================================

            if (after != Completed) {
                return;
            }

            if (task.GetTypedColumnValue<Guid>(
                    "OwnerRoleId") != OperatorRole ||

                request.GetTypedColumnValue<Guid>(
                    "UsrStatusId") != Pending ||

                request.GetTypedColumnValue<Guid>(
                    "UsrTargetVirtualMachineId") == Guid.Empty ||

                oldActor != Guid.Empty ||

                oldTime != DateTime.MinValue) {

                throw new UnauthorizedAccessException(
                    "Invalid decommission task completion.");
            }


            // =================================================
            // AUTHENTICATED OPERATOR VALIDATION
            // =================================================

            var context = HttpContext.Current;

            var identity =
                context == null
                    ? null
                    : context.User == null
                        ? null
                        : context.User.Identity;

            if (identity == null ||
                !identity.IsAuthenticated ||
                uc.CurrentUser == null ||
                uc.CurrentUser.ContactId == Guid.Empty ||

                !String.Equals(
                    identity.Name,
                    uc.CurrentUser.Name,
                    StringComparison.OrdinalIgnoreCase)) {

                throw new UnauthorizedAccessException(
                    "Authenticated operator session required.");
            }

            var actor = uc.CurrentUser.ContactId;

            var assigned =
                task.GetTypedColumnValue<Guid>("OwnerId");

            if (assigned != Guid.Empty &&
                assigned != actor) {

                throw new UnauthorizedAccessException(
                    "Task is assigned to a different operator.");
            }

            uc.DBSecurityEngine.CheckCanExecuteOperation(
                "UsrMCITConfirmVMDecommission");


            // =================================================
            // NATIVE ACTIVITY PERMISSIONS
            // =================================================

            var rights = uc.DBSecurityEngine;

            if ((rights.GetEntitySchemaOperationsRightLevel(
                    uc.CurrentUser.Id,
                    "Activity") &
                    SchemaOperationRightLevels.CanEdit) == 0 ||

                (rights.GetEntitySchemaRecordRightLevel(
                    uc.CurrentUser.Id,
                    "Activity",
                    task.PrimaryColumnValue) &
                    SchemaRecordRightLevels.CanEdit) == 0) {

                throw new UnauthorizedAccessException(
                    "Native Activity edit permission denied.");
            }


            // =================================================
            // CONTRACT, REQUEST AND VM SCOPE VALIDATION
            // =================================================

            var contractId =
                request.GetTypedColumnValue<Guid>(
                    "UsrContractId");

            var vmId =
                request.GetTypedColumnValue<Guid>(
                    "UsrTargetVirtualMachineId");

            if (!UsrMCITDataScopeRuntime
                    .ReadAuthorizedContractIds(uc)
                    .Contains(contractId) ||

                !UsrMCITDataScopeRuntime
                    .ReadAuthorizedOperationalRecordIds(
                        uc,
                        "UsrVMRequest")
                    .Contains(requestId) ||

                !UsrMCITDataScopeRuntime
                    .ReadAuthorizedOperationalRecordIds(
                        uc,
                        "UsrVirtualMachine")
                    .Contains(vmId)) {

                throw new UnauthorizedAccessException(
                    "Operator contract or VM scope denied.");
            }


            // =================================================
            // VALIDATE RESERVATION AND VM STATE
            // =================================================

            using (var db = uc.EnsureDBConnection()) {

                var valid = new CustomQuery(uc, @"
SELECT COUNT(*)
FROM dbo.SysAdminUnit u

JOIN dbo.SysUserInRole m
    ON m.SysUserId = u.Id

JOIN dbo.UsrMCITTerminationConfirmation c
    WITH(UPDLOCK, HOLDLOCK)
    ON c.UsrRequestId = @Request
    AND c.UsrActivityId = @TaskId
    AND c.UsrVirtualMachineId = @Vm
    AND c.UsrState = N'Pending'

JOIN dbo.SysProcessLog pl
    ON pl.Id = c.UsrProcessInstanceId

JOIN dbo.SysSchema ps
    ON ps.Id = pl.SysSchemaId

WHERE u.Id = @UserId
  AND u.ContactId = @Actor
  AND u.Active = 1
  AND m.SysRoleId = @RoleId
  AND ps.UId = @ProcessSchema

  AND EXISTS (
      SELECT 1
      FROM dbo.UsrVirtualMachine v
      WHERE v.Id = @Vm
        AND v.UsrContractId = @Contract
        AND v.UsrStatusId = @Terminating
        AND v.UsrDecommissionConfirmed = 0
  )

  AND (
      SELECT COUNT(*)
      FROM dbo.Activity a
      WHERE a.UsrMCITVMRequestId = @Request
        AND a.OwnerRoleId = @RoleId
        AND a.Id <> @TaskId
        AND a.UsrMCITConfirmationActorId IS NOT NULL
  ) = 0")
                    .WithParameter(
                        "UserId",
                        uc.CurrentUser.Id)
                    .WithParameter(
                        "Actor",
                        actor)
                    .WithParameter(
                        "RoleId",
                        OperatorRole)
                    .WithParameter(
                        "Vm",
                        vmId)
                    .WithParameter(
                        "Contract",
                        contractId)
                    .WithParameter(
                        "Terminating",
                        Terminating)
                    .WithParameter(
                        "Request",
                        requestId)
                    .WithParameter(
                        "TaskId",
                        task.PrimaryColumnValue)
                    .WithParameter(
                        "ProcessSchema",
                        ProcessSchema)
                    .ExecuteScalar<int>(db);

                if (valid != 1) {
                    throw new UnauthorizedAccessException(
                        "Operator role, VM state or " +
                        "prior confirmation invalid.");
                }
            }


            // =================================================
            // CAPTURE AUTHENTICATED CONFIRMATION EVIDENCE
            // =================================================

            if (task.GetTypedColumnValue<Guid>(
                    "ResultId") == Successful) {

                task.SetColumnValue(
                    "UsrMCITConfirmationActorId",
                    actor);

                task.SetColumnValue(
                    "UsrMCITConfirmationOn",
                    DateTime.UtcNow);
            }
        }


        // =====================================================
        // ON UPDATED
        // =====================================================

        public override void OnUpdated(
            object sender,
            EntityAfterEventArgs e) {

            base.OnUpdated(sender, e);
            var task = (Entity)sender;
            if (task.GetTypedColumnValue<Guid>("StatusId") != Completed ||
                task.GetTypedColumnValue<Guid>("UsrMCITVMRequestId") == Guid.Empty) {
                return;
            }
            using (var db = task.UserConnection.EnsureDBConnection()) {
                if (new CustomQuery(task.UserConnection, @"
SELECT COUNT(*) FROM dbo.UsrVMRequest
WHERE Id=@Request AND UsrLifecycleAction=N'terminate'")
                    .WithParameter("Request", task.GetTypedColumnValue<Guid>("UsrMCITVMRequestId"))
                    .ExecuteScalar<int>(db) == 0) {
                    return;
                }
            }
            // A nested native save may already have synchronized the same
            // evidence, or posting may already have marked it Processed.
            // Accept only an exact persisted match; never recreate evidence.
            if (!CommitPersistedEvidence(task)) {
                throw new UnauthorizedAccessException(
                    "Registered confirmation evidence was not committed.");
            }
        }

        private static void ValidateResizeConfirmation(
            Entity task,
            Entity request)
        {
            var uc = task.UserConnection;

            var before = task.GetTypedOldColumnValue<Guid>("StatusId");
            var after = task.GetTypedColumnValue<Guid>("StatusId");
            var oldResult = task.GetTypedOldColumnValue<Guid>("ResultId");
            var result = task.GetTypedColumnValue<Guid>("ResultId");
            var oldRole = task.GetTypedOldColumnValue<Guid>("OwnerRoleId");
            var role = task.GetTypedColumnValue<Guid>("OwnerRoleId");
            var oldOwner = task.GetTypedOldColumnValue<Guid>("OwnerId");
            var owner = task.GetTypedColumnValue<Guid>("OwnerId");
            var oldActor = task.GetTypedOldColumnValue<Guid>(
                "UsrMCITConfirmationActorId");
            var oldTime = task.GetTypedOldColumnValue<DateTime>(
                "UsrMCITConfirmationOn");

            // Ignore unrelated Activities.
            if (oldRole != OperatorRole && role != OperatorRole &&
                oldActor == Guid.Empty && oldTime == DateTime.MinValue)
            {
                return;
            }

            // Protect the lifecycle operator assignment.
            if (oldRole != role || role != OperatorRole)
            {
                throw new UnauthorizedAccessException(
                    "Lifecycle task role cannot be changed.");
            }

            // Completed confirmation must remain immutable.
            // Native synchronization may repeat the save.
            if (before == Completed)
            {
                bool validOwner = oldOwner == owner ||
                    (oldOwner == Guid.Empty && oldActor != Guid.Empty &&
                     owner == oldActor && uc.CurrentUser != null &&
                     uc.CurrentUser.ContactId == oldActor);

                if (after != Completed || oldResult != result || !validOwner)
                {
                    throw new UnauthorizedAccessException(
                        "Completed lifecycle evidence cannot be changed." +
                        " StatusChanged=" + (after != Completed) +
                        "; ResultChanged=" + (oldResult != result) +
                        "; OwnerChanged=" + (oldOwner != owner) +
                        "; ValidOwner=" + validOwner +
                        "; OldOwner=" + oldOwner +
                        "; CurrentOwner=" + owner +
                        "; ConfirmationActor=" + oldActor);
                }

                // Never generate new evidence on a repeated save.
                return;
            }

            bool ownerChanged = oldOwner != owner;
            if (after != Completed && !ownerChanged)
            {
                return;
            }

            // Validate the actual authenticated operator.
            var context = HttpContext.Current;
            var identity = context == null || context.User == null
                ? null : context.User.Identity;

            if (identity == null || !identity.IsAuthenticated ||
                uc.CurrentUser == null || uc.CurrentUser.ContactId == Guid.Empty ||
                !String.Equals(identity.Name, uc.CurrentUser.Name,
                    StringComparison.OrdinalIgnoreCase))
            {
                throw new UnauthorizedAccessException(
                    "Authenticated lifecycle operator required.");
            }

            var actor = uc.CurrentUser.ContactId;

            // Allow an unassigned task to be claimed personally.
            if (ownerChanged && (oldOwner != Guid.Empty || owner != actor))
            {
                throw new UnauthorizedAccessException(
                    "Lifecycle task reassignment denied.");
            }

            if (owner != Guid.Empty && owner != actor)
            {
                throw new UnauthorizedAccessException(
                    "Lifecycle task belongs to another operator.");
            }

            var requestId = request.PrimaryColumnValue;
            var contractId = request.GetTypedColumnValue<Guid>("UsrContractId");
            var vmId = request.GetTypedColumnValue<Guid>("UsrTargetVirtualMachineId");
            var rights = uc.DBSecurityEngine;

            if ((rights.GetEntitySchemaOperationsRightLevel(
                    uc.CurrentUser.Id, "Activity") &
                    SchemaOperationRightLevels.CanEdit) == 0 ||
                (rights.GetEntitySchemaRecordRightLevel(
                    uc.CurrentUser.Id, "Activity", task.PrimaryColumnValue) &
                    SchemaRecordRightLevels.CanEdit) == 0)
            {
                throw new UnauthorizedAccessException(
                    "Native Activity edit permission denied.");
            }

            if (contractId == Guid.Empty || vmId == Guid.Empty ||
                !UsrMCITDataScopeRuntime.ReadAuthorizedContractIds(uc)
                    .Contains(contractId) ||
                !UsrMCITDataScopeRuntime.ReadAuthorizedOperationalRecordIds(
                    uc, "UsrVMRequest").Contains(requestId) ||
                !UsrMCITDataScopeRuntime.ReadAuthorizedOperationalRecordIds(
                    uc, "UsrVirtualMachine").Contains(vmId))
            {
                throw new UnauthorizedAccessException(
                    "Lifecycle contract or VM scope denied.");
            }

            using (var db = uc.EnsureDBConnection())
            {
                var membership = new CustomQuery(uc, @"
SELECT COUNT(*)
FROM dbo.SysAdminUnit u
JOIN dbo.SysUserInRole m
    ON m.SysUserId = u.Id
JOIN dbo.SysAdminUnit opRole
    ON opRole.Id = m.SysRoleId
WHERE u.Id = @User
  AND u.ContactId = @Actor
  AND u.Active = 1
  AND m.SysRoleId = @Role
  AND opRole.Active = 1")
                    .WithParameter("User", uc.CurrentUser.Id)
                    .WithParameter("Actor", actor)
                    .WithParameter("Role", OperatorRole)
                    .ExecuteScalar<int>(db);

                if (membership < 1)
                {
                    throw new UnauthorizedAccessException(
                        "TE VM Lifecycle Operator role required.");
                }

                if (after != Completed)
                {
                    return;
                }

                if (oldActor != Guid.Empty || oldTime != DateTime.MinValue)
                {
                    throw new UnauthorizedAccessException(
                        "Lifecycle confirmation already exists.");
                }

                // Validate the original persisted native task
                // before Creatio clears its process element link.
                var valid = new CustomQuery(uc, @"
SELECT COUNT(*)
FROM dbo.Activity a
JOIN dbo.SysProcessElementLog el
    ON el.Id = a.ProcessElementId
JOIN dbo.SysProcessLog p
    ON p.Id = el.SysProcessId
JOIN dbo.SysSchema s
    ON s.Id = p.SysSchemaId
JOIN dbo.UsrVMRequest r
    ON r.Id = a.UsrMCITVMRequestId
JOIN dbo.UsrVirtualMachine v
    ON v.Id = r.UsrTargetVirtualMachineId
WHERE a.Id = @Activity
  AND r.Id = @Request
  AND a.OwnerRoleId = @Role
  AND a.UsrMCITConfirmationActorId IS NULL
  AND a.UsrMCITConfirmationOn IS NULL
  AND el.SchemaElementUId = @TaskElement
  AND s.UId = @ProcessSchema
  AND p.CompleteDate IS NULL
  AND EXISTS (SELECT 1 FROM dbo.SysProcessEntity link
              WHERE link.SysProcessId=p.Id AND link.EntityId=r.Id)
  AND NOT EXISTS (SELECT 1 FROM dbo.Activity other
                  WHERE other.ProcessElementId=a.ProcessElementId AND other.Id<>a.Id)
  AND r.UsrLifecycleAction IN (N'upgrade', N'downgrade')
  AND r.UsrStatusId = @Pending
  AND r.UsrSubmittedOn IS NOT NULL
  AND ISNULL(r.UsrIsArchived, 0) = 0
  AND r.UsrContractId = @Contract
  AND v.Id = @VM
  AND v.UsrContractId = r.UsrContractId
  AND v.UsrProjectId = r.UsrProjectId
  AND v.UsrAccountId = r.UsrAccountId
  AND v.UsrStatusId = @ActiveVM
  AND ISNULL(a.StatusId, @Empty) <> @Completed
  AND (a.OwnerId IS NULL OR a.OwnerId = @Empty OR a.OwnerId = @Actor)")
                    .WithParameter("Activity", task.PrimaryColumnValue)
                    .WithParameter("Request", requestId)
                    .WithParameter("Role", OperatorRole)
                    .WithParameter("TaskElement", new Guid(
                        "ec090c45-7413-44d2-9bd0-12e855ec727d"))
                    .WithParameter("ProcessSchema", ProcessSchema)
                    .WithParameter("Pending", Pending)
                    .WithParameter("Contract", contractId)
                    .WithParameter("VM", vmId)
                    .WithParameter("ActiveVM", new Guid(
                        "41bb88e4-90bf-4a7e-8544-0af669ab6cbe"))
                    .WithParameter("Completed", Completed)
                    .WithParameter("Empty", Guid.Empty)
                    .WithParameter("Actor", actor)
                    .ExecuteScalar<int>(db);

                if (valid != 1)
                {
                    throw new UnauthorizedAccessException(
                        "Invalid lifecycle execution task, request or VM relationship.");
                }
            }

            // Unsuccessful execution never creates successful
            // confirmation evidence.
            if (result != Successful)
            {
                // Preserve the authenticated operator as the Activity
                // owner before native synchronization.
                if (owner == Guid.Empty)
                {
                    task.SetColumnValue("OwnerId", actor);
                }

                return;
            }

            // Server-managed confirmation fields.
            task.SetColumnValue("UsrMCITConfirmationActorId", actor);
            task.SetColumnValue("UsrMCITConfirmationOn", DateTime.UtcNow);
        }

        private static bool CommitPersistedEvidence(Entity task) {
            var uc = task.UserConnection;
            var actor = task.GetTypedColumnValue<Guid>("UsrMCITConfirmationActorId");
            using (var db = uc.EnsureDBConnection()) {
                return new CustomQuery(uc, @"
UPDATE c
SET UsrState=CASE WHEN a.ResultId=@Successful THEN N'Confirmed' ELSE N'Canceled' END,
    UsrConfirmedById=CASE WHEN a.ResultId=@Successful THEN a.UsrMCITConfirmationActorId ELSE NULL END,
    UsrConfirmedOn=CASE WHEN a.ResultId=@Successful THEN a.UsrMCITConfirmationOn ELSE NULL END,
    ModifiedOn=SYSUTCDATETIME(), ModifiedById=@AuditActor
FROM dbo.UsrMCITTerminationConfirmation c WITH(UPDLOCK,HOLDLOCK)
JOIN dbo.Activity a ON a.Id=c.UsrActivityId
WHERE a.Id=@Activity AND a.StatusId=@Completed
  AND a.UsrMCITVMRequestId=c.UsrRequestId AND c.UsrRequestId=@Request
  AND c.UsrState=N'Pending'
  AND ISNULL(a.ResultId,@Empty)=@Result
  AND (
    (a.ResultId=@Successful AND a.UsrMCITConfirmationActorId=@Actor
      AND @Actor<>@Empty AND a.UsrMCITConfirmationOn IS NOT NULL)
    OR
    (ISNULL(a.ResultId,@Empty)<>@Successful AND @Actor=@Empty
      AND a.UsrMCITConfirmationActorId IS NULL AND a.UsrMCITConfirmationOn IS NULL)
  );
SELECT COUNT(*)
FROM dbo.UsrMCITTerminationConfirmation c WITH(UPDLOCK,HOLDLOCK)
JOIN dbo.Activity a ON a.Id=c.UsrActivityId
WHERE a.Id=@Activity AND a.StatusId=@Completed
  AND a.UsrMCITVMRequestId=c.UsrRequestId AND c.UsrRequestId=@Request
  AND ISNULL(a.ResultId,@Empty)=@Result
  AND (
    (a.ResultId=@Successful AND c.UsrState IN(N'Confirmed',N'Processed')
      AND @Actor<>@Empty AND c.UsrConfirmedById=@Actor
      AND c.UsrConfirmedById=a.UsrMCITConfirmationActorId
      AND c.UsrConfirmedOn IS NOT NULL AND c.UsrConfirmedOn=a.UsrMCITConfirmationOn)
    OR
    (ISNULL(a.ResultId,@Empty)<>@Successful AND c.UsrState=N'Canceled'
      AND @Actor=@Empty AND c.UsrConfirmedById IS NULL AND c.UsrConfirmedOn IS NULL
      AND a.UsrMCITConfirmationActorId IS NULL AND a.UsrMCITConfirmationOn IS NULL)
  );")
                    .WithParameter("Activity", task.PrimaryColumnValue)
                    .WithParameter("Request", task.GetTypedColumnValue<Guid>("UsrMCITVMRequestId"))
                    .WithParameter("Completed", Completed)
                    .WithParameter("Successful", Successful)
                    .WithParameter("Empty", Guid.Empty)
                    .WithParameter("Result", task.GetTypedColumnValue<Guid>("ResultId"))
                    .WithParameter("Actor", actor)
                    .WithParameter("AuditActor", actor != Guid.Empty ? actor : uc.CurrentUser.ContactId)
                    .ExecuteScalar<int>(db) == 1;
            }
        }
    }
}