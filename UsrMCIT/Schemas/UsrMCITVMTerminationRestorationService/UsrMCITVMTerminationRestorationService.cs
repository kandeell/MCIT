using System;
using System.Data;
using System.Linq;
using System.Collections.Generic;
using Terrasoft.Core;
using Terrasoft.Core.DB;

namespace Terrasoft.Configuration
{
    public sealed class UsrMCITVmTerminationRestorationResult
    {
        public bool Success { get; set; }
        public bool AlreadyRestored { get; set; }
        public int RestorationCount { get; set; }
        public decimal RestoredPoints { get; set; }
        public string ErrorMessage { get; set; }
    }

    /// <summary>
    /// FR-TRM-002: restore the ORIGINAL VM-resource consumption amounts,
    /// using their original configuration versions, without repricing.
    /// Call ONLY after the BPMN confirms decommissioning and approvals.
    /// Integration draft: native task provenance and snapshot integrity must be verified before deployment.
    /// This service finalizes the VM status and ledger in one SQL transaction.
    /// </summary>
    public sealed class UsrMCITVMTerminationRestorationService
    {
        private readonly UserConnection _uc;

        public UsrMCITVMTerminationRestorationService(UserConnection userConnection)
        {
            _uc = userConnection ?? throw new ArgumentNullException(nameof(userConnection));
        }

        public UsrMCITVmTerminationRestorationResult FinalizeTermination(
            Guid vmId,
            Guid contractId,
            Guid operationId,
            bool decommissionConfirmed)
        {
            return FinalizeTerminationCore(vmId, contractId, operationId,
                decommissionConfirmed, Guid.Empty, Guid.Empty, Guid.Empty);
        }

        // Called only after a native Activity has captured the authenticated
        // operator. The VM confirmation flag and restoration commit together.
        public UsrMCITVmTerminationRestorationResult FinalizeConfirmedTermination(
            Guid vmId, Guid contractId, Guid operationId,
            Guid requestId, Guid activityId, Guid processId)
        {
            if (requestId == Guid.Empty || activityId == Guid.Empty || processId == Guid.Empty)
                throw new ArgumentException("Exact request, activity and process are required.");
            return FinalizeTerminationCore(vmId, contractId, operationId,
                true, requestId, activityId, processId);
        }

        private UsrMCITVmTerminationRestorationResult FinalizeTerminationCore(
            Guid vmId, Guid contractId, Guid operationId,
            bool decommissionConfirmed, Guid requestId, Guid activityId, Guid processId)
        {
            if (vmId == Guid.Empty || contractId == Guid.Empty || operationId == Guid.Empty)
                throw new ArgumentException("VM, contract and termination operation IDs are required.");
            if (!decommissionConfirmed)
                throw new InvalidOperationException("VM decommissioning must be confirmed first.");

            // Same audit identity pattern as the existing MCIT expiry service.
            if (_uc.CurrentUser == null ||
                _uc.CurrentUser.ContactId == Guid.Empty)
            {
                throw new UnauthorizedAccessException(
                    "Authenticated termination operator required.");
            }

            _uc.DBSecurityEngine.CheckCanExecuteOperation(
                "UsrMCITConfirmVMDecommission");

            Guid actorId = _uc.CurrentUser.ContactId;

            if (operationId != vmId)
            {
                throw new InvalidOperationException(
                    "Termination operation ID must match the VM ID.");
            }

            if (!UsrMCITDataScopeRuntime
                    .ReadAuthorizedContractIds(_uc)
                    .Contains(contractId) ||
                !UsrMCITDataScopeRuntime
                    .ReadAuthorizedOperationalRecordIds(
                        _uc, "UsrVirtualMachine")
                    .Contains(vmId))
            {
                throw new UnauthorizedAccessException(
                    "Operator contract or VM scope denied.");
            }

            if (requestId != Guid.Empty &&
                !UsrMCITDataScopeRuntime
                    .ReadAuthorizedOperationalRecordIds(
                        _uc, "UsrVMRequest")
                    .Contains(requestId))
            {
                throw new UnauthorizedAccessException(
                    "Operator request scope denied.");
            }
            const string sql = @"
SET NOCOUNT ON;

DECLARE @Now datetime2 = SYSDATETIME();
DECLARE @EmptyGuid uniqueidentifier = '00000000-0000-0000-0000-000000000000';
DECLARE @InitialType uniqueidentifier = 'F5E6739B-9EBA-4B66-B581-E1408BC06240';
DECLARE @ConsumptionGeneric uniqueidentifier = 'CCE3062D-A79E-4ADB-BAFE-F731CA2B3340';
DECLARE @ConsumptionAvailable uniqueidentifier = '9714B14C-2A5F-4D72-A114-78833EF52F42';
DECLARE @ConsumptionRestored uniqueidentifier = 'DB304861-706C-4974-94AF-F337300181D0';
DECLARE @OrdinaryRestoration uniqueidentifier =
'A73D30E6-E5E0-4DDB-A62C-CA1A29EB2BF9';
			DECLARE @RestoredBalance uniqueidentifier = 'BA34D604-C14E-49E1-80A4-1AAE00302C3F';
DECLARE @OperationName nvarchar(100) = N'MCIT-VM-TERMINATE-' + CONVERT(nvarchar(36), @OperationId);
DECLARE @LockResult int;

-- Use the same contract lock namespace as the consumption service.
-- Serialize reuse of the same operation ID, even across different VMs/contracts.
DECLARE @OperationLock nvarchar(255) = N'MCIT-VM-TermOp-' + CONVERT(nvarchar(36), @OperationId);
EXEC @LockResult = sys.sp_getapplock
    @Resource = @OperationLock, @LockMode = 'Exclusive',
    @LockOwner = 'Transaction', @LockTimeout = 15000;
IF @LockResult < 0 THROW 51200, 'Cannot lock termination operation.', 1;

DECLARE @ContractLock nvarchar(255) = N'MCIT-Consume-' + CONVERT(nvarchar(36), @ContractId);
EXEC @LockResult = sys.sp_getapplock
    @Resource = @ContractLock, @LockMode = 'Exclusive',
    @LockOwner = 'Transaction', @LockTimeout = 15000;
IF @LockResult < 0 THROW 51201, 'Cannot lock contract for VM restoration.', 1;

DECLARE @VmLock nvarchar(255) = N'MCIT-VM-Termination-' + CONVERT(nvarchar(36), @VmId);
EXEC @LockResult = sys.sp_getapplock
    @Resource = @VmLock, @LockMode = 'Exclusive',
    @LockOwner = 'Transaction', @LockTimeout = 15000;
IF @LockResult < 0 THROW 51202, 'Cannot lock VM termination.', 1;

-- Revalidate the exact pending approved termination under the posting locks.
-- A legacy caller must still resolve a single eligible request.
DECLARE @PendingRequests TABLE (Id uniqueidentifier PRIMARY KEY);
INSERT INTO @PendingRequests (Id)
SELECT r.Id
FROM dbo.UsrVMRequest r WITH (UPDLOCK,HOLDLOCK)
WHERE r.UsrTargetVirtualMachineId=@VmId
  AND r.UsrContractId=@ContractId
  AND r.UsrStatusId='D16B6935-B617-41C3-9ACD-08B4034AB2A8'
  AND r.UsrLifecycleAction=N'terminate'
  AND r.UsrSubmittedOn IS NOT NULL
  AND ISNULL(r.UsrIsArchived,0)=0
  AND r.UsrLifecycleDetails LIKE N'%VM_LIFECYCLE_V5_DRAFT%'
  AND NOT EXISTS (
      SELECT 1 FROM dbo.UsrVMRequestItem i WITH (UPDLOCK,HOLDLOCK)
      WHERE i.UsrRequestId=r.Id
  );
IF (SELECT COUNT(*) FROM @PendingRequests) <> 1
    THROW 51236, 'Exactly one eligible pending termination request required.', 1;

DECLARE @EffectiveRequestId uniqueidentifier;
SELECT @EffectiveRequestId=Id FROM @PendingRequests;
IF @RequestId<>@EmptyGuid AND @RequestId<>@EffectiveRequestId
    THROW 51237, 'Termination request does not match the pending request.', 1;

DECLARE @ApprovedStages int;
;WITH LatestReview AS (
    SELECT UsrStageId, UsrDecisionId, UsrIsCompleted, UsrDecidedById,
           ROW_NUMBER() OVER (
               PARTITION BY UsrStageId
               ORDER BY UsrReviewRound DESC, UsrDecidedOn DESC, Id DESC
           ) AS rn
    FROM dbo.UsrRequestApproval WITH (UPDLOCK,HOLDLOCK)
    WHERE UsrRequestId=@EffectiveRequestId
      AND UsrStageId IN ('A7999B08-2803-4B7C-B381-D66B99089CEA',
                         '49F3C5D8-4FFA-452F-872E-63309E4FCAFA')
)
SELECT @ApprovedStages=COUNT(*) FROM LatestReview
WHERE rn=1 AND UsrIsCompleted=1
  AND UsrDecisionId='4E327A21-B74E-4A0F-8C7C-06D4DA404C43'
  AND UsrDecidedById IS NOT NULL AND UsrDecidedById<>@EmptyGuid;
IF @ApprovedStages<>2
    THROW 51238, 'Both latest termination approvals are required.', 1;

-- Only the existing BPMN's exact, successfully completed native activity may
-- move the VM confirmation flag in this SAME ledger transaction.
IF @ActivityId <> @EmptyGuid
BEGIN
 IF (SELECT COUNT(*) FROM dbo.Activity a WITH(UPDLOCK,HOLDLOCK)
     JOIN dbo.UsrVMRequest r WITH(UPDLOCK,HOLDLOCK) ON r.Id=a.UsrMCITVMRequestId
     JOIN dbo.UsrMCITTerminationConfirmation c WITH(UPDLOCK,HOLDLOCK)
       ON c.UsrActivityId=a.Id AND c.UsrRequestId=r.Id
       AND c.UsrVirtualMachineId=@VmId AND c.UsrProcessInstanceId=@ProcessId
       AND c.UsrState IN(N'Confirmed',N'Processed')
       AND c.UsrConfirmedById=a.UsrMCITConfirmationActorId
       AND c.UsrConfirmedOn=a.UsrMCITConfirmationOn
     JOIN dbo.SysProcessLog p ON p.Id=c.UsrProcessInstanceId
     JOIN dbo.SysSchema sc ON sc.Id=p.SysSchemaId
     WHERE a.Id=@ActivityId AND a.UsrMCITVMRequestId=@RequestId
       AND r.UsrTargetVirtualMachineId=@VmId AND r.UsrContractId=@ContractId
       AND r.UsrStatusId='D16B6935-B617-41C3-9ACD-08B4034AB2A8'
       AND r.UsrLifecycleAction=N'terminate' AND r.UsrSubmittedOn IS NOT NULL
       AND a.UsrMCITConfirmationActorId=@ActorId AND a.UsrMCITConfirmationOn IS NOT NULL
       AND a.StatusId='4BDBB88F-58E6-DF11-971B-001D60E938C6'
       AND a.ResultId='632AFDD2-F616-4EA6-87D2-8ED38EED8AFF'
       AND a.OwnerRoleId='A2C5BBB3-76CC-45AD-9BB5-9D11668F4B18'
       AND sc.UId='0085C37F-A9D8-4DF9-9F99-77EDA2F3A3C9') <> 1
    THROW 51230, 'Verified operator task or process does not match termination.', 1;
 UPDATE dbo.UsrVirtualMachine SET UsrDecommissionConfirmed=1,
     ModifiedOn=@Now,ModifiedById=@ActorId
 WHERE Id=@VmId AND UsrContractId=@ContractId
   AND UsrStatusId='F70A3E1A-DED5-40CC-B75D-0F8B659BF3A1'
   AND UsrDecommissionConfirmed=0;
 -- Retrying the same completed operation is allowed; a partial confirmation
 -- without ledger completion remains eligible on the same VM and activity.
 IF @@ROWCOUNT=0 AND NOT EXISTS (
   SELECT 1 FROM dbo.UsrVirtualMachine WITH(UPDLOCK,HOLDLOCK)
   WHERE Id=@VmId AND UsrContractId=@ContractId
     AND UsrDecommissionConfirmed=1
     AND UsrStatusId IN('F70A3E1A-DED5-40CC-B75D-0F8B659BF3A1',
                        '8E596E69-3281-447F-AB09-13BB75309260'))
    THROW 51231, 'VM confirmation state is incompatible with the task.', 1;
END
ELSE
    THROW 51232, 'Verified native task evidence required; legacy confirmation alone is insufficient.', 1;

DECLARE @StatusName nvarchar(250);
DECLARE @TerminatedStatusId uniqueidentifier;

SELECT @StatusName = s.Name
FROM dbo.UsrVirtualMachine v WITH (UPDLOCK, HOLDLOCK)
INNER JOIN dbo.UsrMCITVMStatus s ON s.Id = v.UsrStatusId
WHERE v.Id = @VmId AND v.UsrContractId = @ContractId;

IF @StatusName IS NULL
    THROW 51203, 'VM was not found for the specified contract/status.', 1;

-- The BPMN must have approved termination and completed decommissioning.
IF @StatusName NOT IN (N'Terminating', N'Terminated')
    THROW 51204, 'VM must be Terminating or Terminated before restoration.', 1;

SELECT @TerminatedStatusId = Id
FROM dbo.UsrMCITVMStatus
WHERE Name = N'Terminated';

IF @TerminatedStatusId IS NULL
    THROW 51205, 'Terminated VM status lookup is missing.', 1;

IF EXISTS (
    SELECT 1 FROM dbo.UsrPointTransaction WITH (UPDLOCK, HOLDLOCK)
    WHERE UsrName = @OperationName
      AND (UsrTransactionTypeId <> @TerminationRestoration
           OR UsrContractId <> @ContractId
           OR ISNULL(UsrVirtualMachineId, @EmptyGuid) <> @VmId)
)
    THROW 51206, 'Termination operation ID was used for a different operation.', 1;

-- Legacy new-VM usage is only a candidate for refund if the entire
-- original request-item consumption reconciles with the saved resource-only
-- snapshot. This relies on the integrity of historical approved snapshots.
-- Do not generalize the legacy reason to mixed/add-on or request-level usage.
DECLARE @LegacyResource TABLE (Id uniqueidentifier PRIMARY KEY);
INSERT INTO @LegacyResource(Id)
SELECT t.Id
FROM dbo.UsrPointTransaction t WITH (UPDLOCK,HOLDLOCK)
JOIN dbo.UsrVMRequestItem i WITH (UPDLOCK,HOLDLOCK)
  ON i.Id=t.UsrRequestItemId AND i.UsrRequestId=t.UsrRequestId
JOIN dbo.UsrVMRequest r WITH (UPDLOCK,HOLDLOCK)
  ON r.Id=i.UsrRequestId
WHERE t.UsrContractId=@ContractId AND t.UsrVirtualMachineId=@VmId
  AND t.UsrReason=N'MCIT points consumption'
  AND t.UsrTransactionTypeId IN (@ConsumptionAvailable,@ConsumptionRestored)
  AND t.UsrQuantity>0 AND t.UsrOriginTransactionId IS NOT NULL
  AND r.UsrContractId=@ContractId
  AND r.UsrStatusId='6FD13800-6F13-4515-B803-8B86D4A5EE6D'
  AND ISNULL(r.UsrTargetVirtualMachineId,@EmptyGuid)=@EmptyGuid
  AND ISNULL(r.UsrLifecycleAction,N'') IN (N'',N'new')
  AND r.UsrConfigVersionId IS NOT NULL
  AND r.UsrConfigVersionId<>@EmptyGuid
  AND i.UsrConfigVersionId=r.UsrConfigVersionId
  AND t.UsrConfigVersionId=r.UsrConfigVersionId
  AND i.UsrProvisioningStatusId='BF38CE52-DD76-41F3-8338-A78B42C3DAA4'
  AND i.UsrEstimatedPoints=i.UsrTotalPointsSnapshot
  AND i.UsrTotalPointsSnapshot>0
  AND i.UsrCPU>0 AND i.UsrRAMGB>0 AND i.UsrStorageGB>0
  AND ISNULL(i.UsrAdditionalRAMGB,0)=0
  AND ISNULL(i.UsrAdditionalStorageGB,0)=0
  AND ISNULL(i.UsrVPNMbps,0)=0
  AND ISNULL(i.UsrInternetMbps,0)=0
  AND NOT EXISTS (
      SELECT 1 FROM dbo.UsrVMRequestItemAddOn ad WITH (UPDLOCK,HOLDLOCK)
      WHERE ad.UsrRequestItemId=i.Id
  )
  AND t.UsrName LIKE N'MCIT-CONSUME-%'
  AND TRY_CONVERT(uniqueidentifier,SUBSTRING(t.UsrName,14,36)) IS NOT NULL
  AND LEN(t.UsrName)=49
  AND NOT EXISTS (
      SELECT 1 FROM dbo.UsrPointTransaction x WITH (UPDLOCK,HOLDLOCK)
      WHERE x.UsrRequestId=r.Id AND x.UsrRequestItemId=i.Id
        AND x.UsrTransactionTypeId IN
            (@ConsumptionGeneric,@ConsumptionAvailable,@ConsumptionRestored)
        AND (ISNULL(x.UsrVirtualMachineId,@EmptyGuid)<>@VmId
          OR ISNULL(x.UsrContractId,@EmptyGuid)<>@ContractId
          OR ISNULL(x.UsrConfigVersionId,@EmptyGuid)<>r.UsrConfigVersionId
          OR x.UsrTransactionTypeId=@ConsumptionGeneric
          OR ISNULL(x.UsrReason,N'')<>N'MCIT points consumption'
          OR ISNULL(x.UsrName,N'')<>t.UsrName
          OR x.UsrQuantity IS NULL OR x.UsrQuantity<=0
          OR x.UsrOriginTransactionId IS NULL)
  )
  AND i.UsrTotalPointsSnapshot=(
      SELECT SUM(x.UsrQuantity)
      FROM dbo.UsrPointTransaction x WITH (UPDLOCK,HOLDLOCK)
      WHERE x.UsrRequestId=r.Id AND x.UsrRequestItemId=i.Id
        AND x.UsrTransactionTypeId IN
            (@ConsumptionGeneric,@ConsumptionAvailable,@ConsumptionRestored)
  );

-- An older new-VM item can combine a base resource point with a separate
-- additional-RAM charge in one original usage. Only the saved base-resource
-- portion is refundable; the add-on portion remains consumed. A single usage
-- and funding allocation are required so the partial refund retains its
-- exact original source. All other mixed charges remain blocked.
DECLARE @LegacyMixed TABLE (
    Id uniqueidentifier PRIMARY KEY,
    ResourceQuantity decimal(18,8) NOT NULL,
    NonRefundableQuantity decimal(18,8) NOT NULL
);
INSERT INTO @LegacyMixed(Id,ResourceQuantity,NonRefundableQuantity)
SELECT t.Id,i.UsrEstimatedPoints,t.UsrQuantity-i.UsrEstimatedPoints
FROM dbo.UsrPointTransaction t WITH (UPDLOCK,HOLDLOCK)
JOIN dbo.UsrVMRequestItem i WITH (UPDLOCK,HOLDLOCK)
  ON i.Id=t.UsrRequestItemId AND i.UsrRequestId=t.UsrRequestId
JOIN dbo.UsrVMRequest r WITH (UPDLOCK,HOLDLOCK) ON r.Id=i.UsrRequestId
WHERE t.UsrContractId=@ContractId AND t.UsrVirtualMachineId=@VmId
  AND t.UsrReason=N'MCIT points consumption'
  AND t.UsrTransactionTypeId IN (@ConsumptionAvailable,@ConsumptionRestored)
  AND t.UsrOriginTransactionId IS NOT NULL AND t.UsrQuantity>0
  AND r.UsrContractId=@ContractId
  AND r.UsrStatusId='6FD13800-6F13-4515-B803-8B86D4A5EE6D'
  AND ISNULL(r.UsrTargetVirtualMachineId,@EmptyGuid)=@EmptyGuid
  AND ISNULL(r.UsrLifecycleAction,N'') IN (N'',N'new')
  AND r.UsrConfigVersionId IS NOT NULL AND r.UsrConfigVersionId<>@EmptyGuid
  AND i.UsrConfigVersionId=r.UsrConfigVersionId
  AND t.UsrConfigVersionId=r.UsrConfigVersionId
  AND i.UsrProvisioningStatusId='BF38CE52-DD76-41F3-8338-A78B42C3DAA4'
  AND i.UsrEstimatedPoints>0 AND i.UsrTotalPointsSnapshot>i.UsrEstimatedPoints
  AND t.UsrQuantity=i.UsrTotalPointsSnapshot
  AND i.UsrCPU>0 AND i.UsrRAMGB>0 AND i.UsrStorageGB>0
  AND i.UsrAdditionalRAMGB>0
  AND i.UsrTotalPointsSnapshot-i.UsrEstimatedPoints=i.UsrAdditionalRAMGB
  AND ISNULL(i.UsrAdditionalStorageGB,0)=0
  AND ISNULL(i.UsrVPNMbps,0)=0 AND ISNULL(i.UsrInternetMbps,0)=0
  AND NOT EXISTS (SELECT 1 FROM dbo.UsrVMRequestItemAddOn ad WITH (UPDLOCK,HOLDLOCK)
                  WHERE ad.UsrRequestItemId=i.Id)
  AND t.UsrName LIKE N'MCIT-CONSUME-%'
  AND TRY_CONVERT(uniqueidentifier,SUBSTRING(t.UsrName,14,36))=i.Id
  AND LEN(t.UsrName)=49
  AND (SELECT COUNT(*) FROM dbo.UsrPointTransaction x WITH (UPDLOCK,HOLDLOCK)
       WHERE x.UsrRequestId=r.Id AND x.UsrRequestItemId=i.Id
         AND x.UsrTransactionTypeId IN
             (@ConsumptionGeneric,@ConsumptionAvailable,@ConsumptionRestored))=1
  AND (SELECT COUNT(*) FROM dbo.UsrPointAllocation a WITH (UPDLOCK,HOLDLOCK)
       WHERE a.UsrUsageTransactionId=t.Id AND a.UsrSourceTransactionId=t.UsrOriginTransactionId
         AND a.UsrQuantity=t.UsrQuantity)=1
  AND NOT EXISTS (SELECT 1 FROM dbo.UsrPointTransaction x WITH (UPDLOCK,HOLDLOCK)
       WHERE x.UsrVirtualMachineId=@VmId
         AND x.UsrTransactionTypeId=@OrdinaryRestoration);

IF EXISTS (
    SELECT 1 FROM dbo.UsrPointTransaction t WITH (UPDLOCK,HOLDLOCK)
    WHERE t.UsrContractId=@ContractId AND t.UsrVirtualMachineId=@VmId
      AND t.UsrTransactionTypeId IN
          (@ConsumptionGeneric,@ConsumptionAvailable,@ConsumptionRestored)
      AND (t.UsrTransactionTypeId=@ConsumptionGeneric
           OR t.UsrQuantity IS NULL OR t.UsrQuantity<=0
           OR t.UsrOriginTransactionId IS NULL
           OR (ISNULL(t.UsrReason,N'')<>N'MCIT VM resource consumption'
               AND NOT EXISTS (SELECT 1 FROM @LegacyResource l WHERE l.Id=t.Id)
               AND NOT EXISTS (SELECT 1 FROM @LegacyMixed m WHERE m.Id=t.Id)))
)
    THROW 51207, 'Ambiguous VM consumption; resource snapshot or charge classification did not reconcile.', 1;

DECLARE @Original TABLE (
    Id uniqueidentifier NOT NULL PRIMARY KEY,
    Quantity decimal(18,8) NOT NULL
);

INSERT INTO @Original(Id,Quantity)
SELECT t.Id,COALESCE(m.ResourceQuantity,t.UsrQuantity)
FROM dbo.UsrPointTransaction t WITH (UPDLOCK,HOLDLOCK)
LEFT JOIN @LegacyMixed m ON m.Id=t.Id
WHERE t.UsrContractId=@ContractId AND t.UsrVirtualMachineId=@VmId
  AND t.UsrTransactionTypeId IN (@ConsumptionAvailable,@ConsumptionRestored)
   AND (t.UsrReason=N'MCIT VM resource consumption'
        OR EXISTS (SELECT 1 FROM @LegacyResource l WHERE l.Id=t.Id)
        OR m.Id IS NOT NULL)
  AND t.UsrOriginTransactionId IS NOT NULL AND t.UsrQuantity>0;

DECLARE @OriginalCount int = (SELECT COUNT(*) FROM @Original);
DECLARE @OriginalTotal decimal(18,8) =
    (SELECT COALESCE(SUM(Quantity), 0) FROM @Original);
DECLARE @NonRefundableTotal decimal(18,8) =
    (SELECT COALESCE(SUM(NonRefundableQuantity),0) FROM @LegacyMixed);

IF @OriginalCount = 0
    THROW 51208, 'No eligible VM-resource consumption transactions are linked to this VM.', 1;

-- Every original consumption must be traceable to a matching allocation.
IF EXISTS (
    SELECT 1
    FROM @Original c
    JOIN dbo.UsrPointTransaction t ON t.Id = c.Id
    OUTER APPLY (
        SELECT COUNT(*) AS Cnt,
               COALESCE(SUM(a.UsrQuantity), 0) AS Qty
        FROM dbo.UsrPointAllocation a
        WHERE a.UsrUsageTransactionId = t.Id
          AND a.UsrSourceTransactionId = t.UsrOriginTransactionId
    ) a
    WHERE a.Cnt <> 1 OR a.Qty <> t.UsrQuantity
       OR (SELECT COUNT(*) FROM dbo.UsrPointAllocation allA WITH (UPDLOCK,HOLDLOCK)
           WHERE allA.UsrUsageTransactionId=t.Id)<>1
       OR NOT EXISTS (
           SELECT 1 FROM dbo.UsrPointTransaction s WITH (UPDLOCK,HOLDLOCK)
           WHERE s.Id=t.UsrOriginTransactionId
             AND s.UsrContractId=@ContractId AND s.UsrQuantity>=t.UsrQuantity
             AND ((t.UsrTransactionTypeId=@ConsumptionAvailable AND s.UsrTransactionTypeId=@InitialType)
               OR (t.UsrTransactionTypeId=@ConsumptionRestored
                   AND s.UsrTransactionTypeId IN (@OrdinaryRestoration,@TerminationRestoration)
                   AND s.UsrExpirationDate IS NOT NULL))
       )
)
    THROW 51209, 'Original consumption allocations or funding sources do not match the ledger.', 1;

-- =============================================
-- Prevent double restoration after VM reduction
-- =============================================

-- Reject invalid or cross-contract restoration
-- references before calculating remaining points.

IF EXISTS (
    SELECT 1
    FROM dbo.UsrPointTransaction r
        WITH (UPDLOCK, HOLDLOCK)
    INNER JOIN @Original c
        ON c.Id = r.UsrOriginTransactionId
    WHERE r.UsrTransactionTypeId IN (
        @OrdinaryRestoration,
        @TerminationRestoration
    )
    AND (
        ISNULL(r.UsrContractId, @EmptyGuid) <> @ContractId
        OR ISNULL(r.UsrVirtualMachineId, @EmptyGuid) <> @VmId
        OR r.UsrQuantity IS NULL
        OR r.UsrQuantity <= 0
    )
)
    THROW 51215,
        'Invalid previous restoration reference.', 1;

-- Reject ambiguous ordinary restorations.

IF EXISTS (
    SELECT 1
    FROM dbo.UsrPointTransaction r
        WITH (UPDLOCK, HOLDLOCK)
    WHERE r.UsrContractId = @ContractId
      AND r.UsrVirtualMachineId = @VmId
      AND r.UsrTransactionTypeId = @OrdinaryRestoration
      AND NOT EXISTS (
          SELECT 1
          FROM @Original c
          WHERE c.Id = r.UsrOriginTransactionId
      )
)
    THROW 51216,
        'Previous restoration cannot be traced to eligible consumption.', 1;

-- Calculate ordinary restorations for each
-- original consumption transaction.

DECLARE @PreviouslyRestored TABLE (
    OriginId uniqueidentifier PRIMARY KEY,
    Quantity decimal(38,8) NOT NULL
);

INSERT INTO @PreviouslyRestored (
    OriginId,
    Quantity
)
SELECT
    r.UsrOriginTransactionId,
    SUM(r.UsrQuantity)
FROM dbo.UsrPointTransaction r
    WITH (UPDLOCK, HOLDLOCK)
INNER JOIN @Original c
    ON c.Id = r.UsrOriginTransactionId
WHERE r.UsrTransactionTypeId = @OrdinaryRestoration
GROUP BY r.UsrOriginTransactionId;

-- Detect existing over-restoration.

IF EXISTS (
    SELECT 1
    FROM @Original c
    INNER JOIN @PreviouslyRestored r
        ON r.OriginId = c.Id
    WHERE r.Quantity > c.Quantity
)
    THROW 51217,
        'Previously restored points exceed original consumption.', 1;

-- Deduct ordinary restorations.
-- Existing termination retries are checked separately.

UPDATE c
SET c.Quantity = c.Quantity - r.Quantity
FROM @Original c
INNER JOIN @PreviouslyRestored r
    ON r.OriginId = c.Id;

-- Exclude fully restored consumption sources.

DELETE FROM @Original
WHERE Quantity = 0;

-- Recalculate eligible termination totals.

SET @OriginalCount = (
    SELECT COUNT(*) FROM @Original
);

SET @OriginalTotal = (
    SELECT COALESCE(SUM(Quantity), 0)
    FROM @Original
);

-- Fail closed until the zero-point termination
-- completion and audit policy is implemented.

IF @OriginalCount = 0
    THROW 51218,
        'No remaining eligible points to restore. Manual termination review required.', 1;

DECLARE @ExistingCount int = 0;
DECLARE @ExistingTotal decimal(18,8) = 0;

SELECT @ExistingCount = COUNT(*),
       @ExistingTotal = COALESCE(SUM(r.UsrQuantity), 0)
FROM dbo.UsrPointTransaction r WITH (UPDLOCK, HOLDLOCK)
WHERE r.UsrContractId = @ContractId
  AND r.UsrVirtualMachineId = @VmId
  AND r.UsrTransactionTypeId = @TerminationRestoration;

-- Another VM/operation cannot restore one of these source usages.
IF EXISTS (
    SELECT 1
    FROM dbo.UsrPointTransaction r WITH (UPDLOCK, HOLDLOCK)
    INNER JOIN @Original c ON c.Id = r.UsrOriginTransactionId
    WHERE r.UsrTransactionTypeId = @TerminationRestoration
      AND (r.UsrContractId <> @ContractId
           OR ISNULL(r.UsrVirtualMachineId, @EmptyGuid) <> @VmId)
)
    THROW 51214, 'Original consumption was already restored for another VM/contract.', 1;

IF @ExistingCount > 0
BEGIN
    -- Successful retry only if the entire prior restoration matches this operation.
    IF @ExistingCount <> @OriginalCount OR @ExistingTotal <> @OriginalTotal
       OR EXISTS (
           SELECT 1 FROM @Original c
           WHERE NOT EXISTS (
               SELECT 1 FROM dbo.UsrPointTransaction r
               WHERE r.UsrContractId = @ContractId
                 AND r.UsrVirtualMachineId = @VmId
                 AND r.UsrTransactionTypeId = @TerminationRestoration
                 AND r.UsrOriginTransactionId = c.Id
                 AND r.UsrName = @OperationName
                 AND r.UsrQuantity = c.Quantity
           )
       )
       OR EXISTS (
           SELECT 1 FROM dbo.UsrPointTransaction r
           WHERE r.UsrContractId = @ContractId
             AND r.UsrVirtualMachineId = @VmId
             AND r.UsrTransactionTypeId = @TerminationRestoration
             AND r.UsrName <> @OperationName
       )
        THROW 51210, 'VM has a partial, mismatched or different-operation restoration.', 1;

    UPDATE dbo.UsrVirtualMachine
    SET UsrStatusId = @TerminatedStatusId,
        UsrAllocatedPoints = 0,
        ModifiedOn = @Now, ModifiedById = @ActorId
    WHERE Id = @VmId AND UsrContractId = @ContractId
      AND UsrDecommissionConfirmed = 1
       AND UsrAllocatedPoints IN (0, @OriginalTotal+@NonRefundableTotal);

    IF @@ROWCOUNT <> 1
        THROW 51233,
            'VM allocated points do not reconcile with termination restoration.', 1;

    UPDATE dbo.UsrMCITTerminationConfirmation SET UsrState=N'Processed',
        ModifiedOn=@Now, ModifiedById=@ActorId
    WHERE UsrRequestId=@EffectiveRequestId AND UsrActivityId=@ActivityId
      AND UsrProcessInstanceId=@ProcessId AND UsrState IN(N'Confirmed',N'Processed');
    IF @@ROWCOUNT<>1 THROW 51240, 'Confirmation completion mismatch.', 1;

    SELECT CAST(1 AS int) AS Success,
           CAST(1 AS int) AS AlreadyRestored,
           @ExistingCount AS RestorationCount,
           @ExistingTotal AS RestoredPoints;
    RETURN;
END;

-- Initial restoration requires the exact remaining refundable VM balance.
IF @StatusName <> N'Terminating'
    THROW 51234,
        'VM must be Terminating before initial restoration.', 1;

IF NOT EXISTS (
    SELECT 1
    FROM dbo.UsrVirtualMachine WITH (UPDLOCK, HOLDLOCK)
    WHERE Id = @VmId
      AND UsrContractId = @ContractId
       AND UsrAllocatedPoints = @OriginalTotal+@NonRefundableTotal
      AND UsrDecommissionConfirmed = 1
)
    THROW 51235,
        'Allocated points do not match refundable base and retained add-on charges.', 1;

-- Reject expired restored funding on initial posting; do not invent a new
-- expiry or silently discard its quantity. A completed retry was handled above.
IF EXISTS (
    SELECT 1 FROM @Original c
    JOIN dbo.UsrPointTransaction t ON t.Id=c.Id
    JOIN dbo.UsrPointTransaction s WITH (UPDLOCK,HOLDLOCK) ON s.Id=t.UsrOriginTransactionId
    WHERE t.UsrTransactionTypeId=@ConsumptionRestored
      AND (s.UsrExpirationDate IS NULL OR s.UsrExpirationDate<=CONVERT(date,@Now))
)
    THROW 51239, 'Restored funding has expired or is missing its expiry; manual review required.', 1;

-- One immutable restoration source per original consumption source.
-- No allocation is written here: new restored points become an unallocated
-- funding source; future consumption/expiry will create allocations against it.
INSERT INTO dbo.UsrPointTransaction (
    Id,
    CreatedOn, CreatedById,
    ModifiedOn, ModifiedById,
    UsrName, UsrQuantity,
    UsrTransactionDate, UsrExpirationDate,
    UsrTransactionTypeId, UsrContractId,
    UsrOriginTransactionId, UsrSourceBalanceId,
    UsrConfigVersionId, UsrVirtualMachineId,
    UsrRequestId, UsrRequestItemId,
    UsrActorId, UsrReason
)
SELECT
    NEWID(),
    @Now, @ActorId,
    @Now, @ActorId,
    @OperationName, c.Quantity,
    @Now, CASE WHEN t.UsrTransactionTypeId=@ConsumptionAvailable
               THEN DATEADD(YEAR,1,CONVERT(date,@Now))
               ELSE s.UsrExpirationDate END,
    @TerminationRestoration, @ContractId,
    t.Id, @RestoredBalance,
    t.UsrConfigVersionId, @VmId,
    t.UsrRequestId, t.UsrRequestItemId,
    @ActorId, N'VM termination restoration; original consumption quantity and version'
FROM @Original c
INNER JOIN dbo.UsrPointTransaction t ON t.Id = c.Id
INNER JOIN dbo.UsrPointTransaction s ON s.Id=t.UsrOriginTransactionId
    AND s.UsrContractId=@ContractId;

IF @@ROWCOUNT <> @OriginalCount
    THROW 51211, 'Not every original consumption received a restoration.', 1;

-- Finalize the VM status in the same transaction as the refund posting.
UPDATE dbo.UsrVirtualMachine
SET UsrStatusId = @TerminatedStatusId,
    UsrAllocatedPoints = 0,
    ModifiedOn = @Now, ModifiedById = @ActorId
WHERE Id = @VmId AND UsrContractId = @ContractId
  AND UsrStatusId = 'F70A3E1A-DED5-40CC-B75D-0F8B659BF3A1'
  AND UsrDecommissionConfirmed = 1
   AND UsrAllocatedPoints = @OriginalTotal+@NonRefundableTotal;

IF @@ROWCOUNT <> 1
    THROW 51212, 'VM status or allocated points could not be finalized.', 1;

IF EXISTS (
    SELECT 1 FROM @Original c
    WHERE (SELECT COUNT(*)
           FROM dbo.UsrPointTransaction r
           WHERE r.UsrTransactionTypeId = @TerminationRestoration
             AND r.UsrOriginTransactionId = c.Id
             AND r.UsrVirtualMachineId = @VmId) <> 1
)
    THROW 51213, 'Restoration linkage verification failed.', 1;

UPDATE dbo.UsrMCITTerminationConfirmation SET UsrState=N'Processed',
    ModifiedOn=@Now, ModifiedById=@ActorId
WHERE UsrRequestId=@EffectiveRequestId AND UsrActivityId=@ActivityId
  AND UsrProcessInstanceId=@ProcessId AND UsrState=N'Confirmed';
IF @@ROWCOUNT<>1 THROW 51241, 'Confirmation transaction mismatch.', 1;

SELECT CAST(1 AS int) AS Success,
       CAST(0 AS int) AS AlreadyRestored,
       @OriginalCount AS RestorationCount,
       @OriginalTotal AS RestoredPoints;";

            UsrMCITVmTerminationRestorationResult committedResult;
            using (var db = _uc.EnsureDBConnection())
            {
                db.StartTransaction(IsolationLevel.Serializable);
                try
                {
                    var query = new CustomQuery(_uc, sql)
                        .WithParameter("VmId", vmId)
                        .WithParameter("ContractId", contractId)
                        .WithParameter("OperationId", operationId)
                        .WithParameter("RequestId", requestId)
                        .WithParameter("ActivityId", activityId)
                        .WithParameter("ProcessId", processId)
                        .WithParameter("TerminationRestoration", new Guid("65A9C955-4B2A-4E70-9BAC-4AF75F1E0AED"))
                        .WithParameter("ActorId", actorId);

                    UsrMCITVmTerminationRestorationResult result;
                    using (IDataReader reader = query.ExecuteReader(db))
                    {
                        if (!reader.Read())
                            throw new InvalidOperationException("VM restoration did not return a result.");

                        result = new UsrMCITVmTerminationRestorationResult
                        {
                            Success = reader.GetInt32(0) == 1,
                            AlreadyRestored = reader.GetInt32(1) == 1,
                            RestorationCount = reader.GetInt32(2),
                            RestoredPoints = reader.GetDecimal(3),
                            ErrorMessage = string.Empty
                        };
                    }

                    db.CommitTransaction();
                    committedResult = result;
                }
                catch
                {
                    db.RollbackTransaction();
                    throw;
                }
            }

            // Preview-only refresh starts after the refund is committed.
            // Never report a committed refund as failed because its preview failed.
            if (committedResult.Success)
            {
                try
                {
                    new UsrMCITRestoredPointsExpiryService(_uc)
                        .RefreshContractPreview(contractId);
                }
                catch (Exception ex)
                {
                    global::Common.Logging.LogManager
                        .GetLogger("UsrMCITVMTerminationRestorationService")
                        .Error("VM restoration committed but preview refresh failed: " +
                               "VmId=" + vmId + ", ContractId=" + contractId +
                               ", OperationId=" + operationId + ": " + ex);
                }
            }
            return committedResult;
        }
    }
}
