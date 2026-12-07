using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using Terrasoft.Core;
using Terrasoft.Core.DB;

namespace Terrasoft.Configuration {
    // Called only after the approved lifecycle execution activity is confirmed.
    // A restoration is a new funding source, so no consumption allocation is
    // created until that source is consumed or expires.
    public sealed class UsrMCITApprovedDowngradeRestorationService {
        private readonly UserConnection _uc;
        private static readonly Guid Pending = new Guid("d16b6935-b617-41c3-9acd-08b4034ab2a8");
        private static readonly Guid Completed = new Guid("6fd13800-6f13-4515-b803-8b86d4a5ee6d");
        private static readonly Guid ActiveVm = new Guid("41bb88e4-90bf-4a7e-8544-0af669ab6cbe");
        private static readonly Guid Provisioned = new Guid("bf38ce52-dd76-41f3-8338-a78b42c3daa4");
        private static readonly Guid Finance = new Guid("a7999b08-2803-4b7c-b381-d66b99089cea");
        private static readonly Guid Technical = new Guid("49f3c5d8-4ffa-452f-872e-63309e4fcafa");
        private static readonly Guid Yes = new Guid("4e327a21-b74e-4a0f-8c7c-06d4da404c43");
        private static readonly Guid AvailableUse = new Guid("9714b14c-2a5f-4d72-a114-78833ef52f42");
        private static readonly Guid RestoredUse = new Guid("db304861-706c-4974-94af-f337300181d0");
        private static readonly Guid Restoration = new Guid("a73d30e6-e5e0-4ddb-a62c-ca1a29eb2bf9");
        private static readonly Guid TerminationRestoration = new Guid("65a9c955-4b2a-4e70-9bac-4af75f1e0aed");
        private static readonly Guid RestoredBalance = new Guid("ba34d604-c14e-49e1-80a4-1aae00302c3f");

        private sealed class Usage {
            internal Guid Id, Type, Origin, ConfigVersion;
            internal decimal Quantity, PreviouslyRestored;
            internal DateTime? SourceExpiration;
        }
        public UsrMCITApprovedDowngradeRestorationService(UserConnection uc) {
            _uc=uc ?? throw new ArgumentNullException("uc");
        }
        // Legacy callers may reconcile a completed operation, but cannot post
        // new restoration without authenticated Activity evidence.
        public bool Apply(Guid requestId, Guid vmId, Guid itemId, Guid initiator) {
            return Apply(requestId, vmId, itemId, initiator, Guid.Empty);
        }

        public bool Apply(Guid requestId, Guid vmId, Guid itemId, Guid initiator,
            Guid confirmationActivityId) {
            if(requestId==Guid.Empty || vmId==Guid.Empty || itemId==Guid.Empty ||
               initiator==Guid.Empty || _uc.CurrentUser==null ||
               _uc.CurrentUser.ContactId!=initiator)
                throw new UnauthorizedAccessException("Downgrade execution identity is invalid.");
            UsrMCITScreenAccess.Demand(_uc,"REQUEST_QUEUE","Edit");
            Guid contractId;
            decimal oldPoints,newPoints,release;
            int oldCpu,newCpu;
            decimal oldRam,newRam,oldStorage,newStorage;
            var operation="MCIT-VM-DOWNGRADE-"+requestId;
            using(var db=_uc.EnsureDBConnection()) {
                db.StartTransaction(IsolationLevel.Serializable);
                try {
                    var lockId=new CustomQuery(_uc,@"
DECLARE @Result int;
EXEC @Result=sys.sp_getapplock @Resource=@Resource,
 @LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=15000;
SELECT @Result")
                        .WithParameter("Resource","MCIT-Downgrade-"+vmId)
                        .ExecuteScalar<int>(db);
                    if(lockId<0) throw new InvalidOperationException("VM downgrade is already executing.");
                    Guid status;
                    bool itemProvisioned;
                    using(var row=new CustomQuery(_uc,@"
SELECT r.UsrContractId,r.UsrStatusId,r.UsrRequesterId,
 r.UsrResizeReductionPointsPreview,r.UsrResizeAdditionalPointsPreview,
 v.UsrAllocatedPoints,v.UsrCPU,v.UsrRAMGB,v.UsrStorageGB,
 i.UsrTotalPointsSnapshot,i.UsrCPU,i.UsrRAMGB,i.UsrStorageGB,
 i.UsrProvisioningStatusId
FROM dbo.UsrVMRequest r WITH(UPDLOCK,HOLDLOCK)
JOIN dbo.UsrVirtualMachine v WITH(UPDLOCK,HOLDLOCK)
 ON v.Id=@VmId AND v.Id=r.UsrTargetVirtualMachineId
 AND v.UsrContractId=r.UsrContractId AND v.UsrStatusId=@ActiveVm
JOIN dbo.UsrVMRequestItem i WITH(UPDLOCK,HOLDLOCK)
 ON i.Id=@ItemId AND i.UsrRequestId=r.Id
 AND i.UsrConfigVersionId=r.UsrConfigVersionId
JOIN dbo.UsrMCITContract c ON c.Id=r.UsrContractId
 AND c.UsrCurrencyId=i.UsrCurrencyId
JOIN dbo.UsrContractConfigVersion cfg ON cfg.Id=r.UsrConfigVersionId
 AND cfg.UsrContractId=r.UsrContractId
LEFT JOIN dbo.UsrConfigResourceRate rate ON rate.Id=i.UsrResourceRateId
 AND rate.UsrConfigVersionId=r.UsrConfigVersionId
 AND rate.UsrCurrencyId=i.UsrCurrencyId
WHERE r.Id=@RequestId AND r.UsrLifecycleAction=N'downgrade'
 AND (SELECT COUNT(*) FROM dbo.UsrVMRequestItem WHERE UsrRequestId=r.Id)=1
 AND NOT EXISTS(SELECT 1 FROM dbo.UsrVMRequestItemAddOn
                WHERE UsrRequestItemId=i.Id)
 AND i.UsrTotalPointsSnapshot=i.UsrBillableUnits*i.UsrPointsPerUnitSnapshot
 AND i.UsrTotalAmountSnapshot=i.UsrBillableUnits*i.UsrAmountPerUnitSnapshot
 AND ((rate.Id IS NOT NULL
       AND i.UsrPointsPerUnitSnapshot=rate.UsrPointsPerUnit
       AND i.UsrAmountPerUnitSnapshot=rate.UsrAmountPerUnit)
   OR ((i.UsrResourceRateId IS NULL OR
         i.UsrResourceRateId='00000000-0000-0000-0000-000000000000')
       AND i.UsrPointsPerUnitSnapshot=1
       AND i.UsrAmountPerUnitSnapshot=0
       AND i.UsrTotalAmountSnapshot=0
       AND i.UsrBillableUnits=i.UsrTotalPointsSnapshot
       AND i.UsrBillableUnits>0
       AND NOT EXISTS (
         SELECT 1 FROM dbo.UsrConfigResourceRate rr
         JOIN dbo.UsrMCITResourceType t ON t.Id=rr.UsrResourceTypeId
         WHERE rr.UsrConfigVersionId=r.UsrConfigVersionId
           AND t.UsrCode=N'VM' AND t.UsrActive=1)))
 AND i.UsrEstimatedPoints=i.UsrTotalPointsSnapshot
 AND v.UsrCPU-i.UsrCPU=
  (v.UsrAllocatedPoints-i.UsrTotalPointsSnapshot)*cfg.UsrCPUPerPoint
 AND v.UsrRAMGB-i.UsrRAMGB=
  (v.UsrAllocatedPoints-i.UsrTotalPointsSnapshot)*cfg.UsrRAMGBPerPoint
 AND v.UsrStorageGB-i.UsrStorageGB=
  (v.UsrAllocatedPoints-i.UsrTotalPointsSnapshot)*cfg.UsrStorageGBPerPoint
 AND ISNULL(i.UsrAdditionalRAMGB,0)=0
 AND ISNULL(i.UsrAdditionalStorageGB,0)=0
 AND ISNULL(i.UsrVPNMbps,0)=0 AND ISNULL(i.UsrInternetMbps,0)=0")
                        .WithParameter("RequestId",requestId)
                        .WithParameter("VmId",vmId).WithParameter("ItemId",itemId)
                        .WithParameter("ActiveVm",ActiveVm).ExecuteReader(db)) {
                        if(!row.Read() || Enumerable.Range(0,13).Any(row.IsDBNull))
                            throw new InvalidOperationException("Approved base-resource downgrade snapshot is missing.");
                        contractId=row.GetGuid(0);
                        if(row.GetGuid(2)!=initiator)
                            throw new UnauthorizedAccessException("Downgrade requester mismatch.");
                        oldPoints=row.GetDecimal(5);oldCpu=row.GetInt32(6);
                        oldRam=row.GetDecimal(7);oldStorage=row.GetDecimal(8);
                        newPoints=row.GetDecimal(9);newCpu=row.GetInt32(10);
                        newRam=row.GetDecimal(11);newStorage=row.GetDecimal(12);
                        release=row.GetDecimal(3);
                        status=row.GetGuid(1);
                        itemProvisioned=!row.IsDBNull(13) && row.GetGuid(13)==Provisioned;
                        if(status!=Completed) {
                            if(release<=0 || oldPoints-newPoints!=release ||
                               row.GetDecimal(4)!=0 || newCpu>oldCpu ||
                               newRam>oldRam || newStorage>oldStorage ||
                               (newCpu==oldCpu && newRam==oldRam && newStorage==oldStorage) ||
                               status!=Pending)
                                throw new InvalidOperationException("Downgrade resource or point snapshot changed.");
                            if(itemProvisioned)
                                throw new InvalidOperationException("Downgrade item was already provisioned.");
                        }
                    }
                    if(!UsrMCITDataScopeRuntime.ReadAuthorizedContractIds(_uc).Contains(contractId) ||
                       !UsrMCITDataScopeRuntime.ReadAuthorizedOperationalRecordIds(_uc,"UsrVirtualMachine").Contains(vmId) ||
                       !UsrMCITDataScopeRuntime.ReadAuthorizedOperationalRecordIds(_uc,"UsrVMRequest").Contains(requestId))
                        throw new UnauthorizedAccessException("Downgrade VM or contract scope denied.");
                    var vmOperation=_uc.DBSecurityEngine.GetEntitySchemaOperationsRightLevel(
                        _uc.CurrentUser.Id,"UsrVirtualMachine");
                    var vmRecord=_uc.DBSecurityEngine.GetEntitySchemaRecordRightLevel(
                        _uc.CurrentUser.Id,"UsrVirtualMachine",vmId);
                    var requestRecord=_uc.DBSecurityEngine.GetEntitySchemaRecordRightLevel(
                        _uc.CurrentUser.Id,"UsrVMRequest",requestId);
                    if((vmOperation & SchemaOperationRightLevels.CanEdit)==0 ||
                       (vmRecord & SchemaRecordRightLevels.CanEdit)==0 ||
                       (requestRecord & SchemaRecordRightLevels.CanEdit)==0)
                        throw new UnauthorizedAccessException("VM and request edit rights are required.");
                    var contractLock=new CustomQuery(_uc,@"
DECLARE @Result int;
EXEC @Result=sys.sp_getapplock @Resource=@Resource,
 @LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=15000;
SELECT @Result").WithParameter("Resource","MCIT-Consume-"+contractId)
                        .ExecuteScalar<int>(db);
                    if(contractLock<0) throw new InvalidOperationException("Contract ledger is busy.");
                    var approvals=new CustomQuery(_uc,@"
WITH latest AS (
 SELECT UsrStageId,UsrDecisionId,UsrIsCompleted,UsrDecidedById,
 ROW_NUMBER() OVER(PARTITION BY UsrStageId
 ORDER BY UsrReviewRound DESC,UsrDecidedOn DESC,Id DESC) rn
 FROM dbo.UsrRequestApproval WITH(UPDLOCK,HOLDLOCK)
 WHERE UsrRequestId=@RequestId AND UsrStageId IN(@Finance,@Technical))
SELECT COUNT(*) FROM latest WHERE rn=1 AND UsrIsCompleted=1
 AND UsrDecisionId=@Yes AND UsrDecidedById IS NOT NULL")
                        .WithParameter("RequestId",requestId)
                        .WithParameter("Finance",Finance)
                        .WithParameter("Technical",Technical)
                        .WithParameter("Yes",Yes).ExecuteScalar<int>(db);
                    if(approvals!=2) throw new InvalidOperationException("Both downgrade approvals are required.");
                    // A completed, reconciled operation is a no-op. Perform the
                    // existing scope and approval checks before accepting it.
                    if(status==Completed) {
                        var previous=new CustomQuery(_uc,@"
SELECT COALESCE(SUM(UsrQuantity),0) FROM dbo.UsrPointTransaction WITH(UPDLOCK,HOLDLOCK)
WHERE UsrName=@Name AND UsrRequestId=@RequestId
 AND UsrVirtualMachineId=@VmId AND UsrContractId=@ContractId
 AND UsrTransactionTypeId=@Restoration")
                            .WithParameter("Name",operation).WithParameter("RequestId",requestId)
                            .WithParameter("VmId",vmId).WithParameter("ContractId",contractId)
                            .WithParameter("Restoration",Restoration).ExecuteScalar<decimal>(db);
                        if(release>0 && previous==release && itemProvisioned &&
                           oldPoints==newPoints && oldCpu==newCpu &&
                           oldRam==newRam && oldStorage==newStorage) {
                            db.CommitTransaction();
                            return true;
                        }
                        throw new InvalidOperationException("Completed downgrade does not match its restoration.");
                    }

                    // Require the exact native execution Activity before ANY new
                    // point restoration, inventory or request state change.
                    if(confirmationActivityId==Guid.Empty)
                        throw new UnauthorizedAccessException("Verified lifecycle Activity is required.");

                    var confirmed=new CustomQuery(_uc,@"
SELECT COUNT(*)
FROM dbo.Activity a WITH(UPDLOCK,HOLDLOCK)
JOIN dbo.UsrVMRequest r WITH(UPDLOCK,HOLDLOCK)
 ON r.Id=a.UsrMCITVMRequestId
JOIN dbo.UsrVirtualMachine v WITH(UPDLOCK,HOLDLOCK)
 ON v.Id=r.UsrTargetVirtualMachineId
WHERE a.Id=@Activity
 AND r.Id=@Request
 AND r.UsrLifecycleAction=N'downgrade'
 AND r.UsrStatusId=@Pending
 AND r.UsrSubmittedOn IS NOT NULL
 AND ISNULL(r.UsrIsArchived,0)=0
 AND r.UsrContractId=@Contract
 AND v.Id=@VM
 AND v.UsrContractId=r.UsrContractId
 AND v.UsrProjectId=r.UsrProjectId
 AND v.UsrAccountId=r.UsrAccountId
 AND v.UsrStatusId=@ActiveVm
 AND a.StatusId=@ActivityCompleted
 AND a.ResultId=@Successful
 AND a.OwnerRoleId=@Role
 AND a.UsrMCITConfirmationActorId IS NOT NULL
 AND a.UsrMCITConfirmationActorId<>@Empty
 AND a.UsrMCITConfirmationOn IS NOT NULL
 AND (a.OwnerId IS NULL OR a.OwnerId=@Empty
      OR a.OwnerId=a.UsrMCITConfirmationActorId)
 AND EXISTS (
     SELECT 1
     FROM dbo.SysAdminUnit u
     JOIN dbo.SysUserInRole m ON m.SysUserId=u.Id
     JOIN dbo.SysAdminUnit opRole ON opRole.Id=m.SysRoleId
     WHERE u.ContactId=a.UsrMCITConfirmationActorId
       AND u.Active=1
       AND u.SysAdminUnitTypeValue=4
       AND m.SysRoleId=@Role
       AND opRole.Active=1
 )
 AND NOT EXISTS (
     SELECT 1 FROM dbo.Activity other WITH(UPDLOCK,HOLDLOCK)
     WHERE other.UsrMCITVMRequestId=@Request
       AND other.Id<>@Activity
       AND other.UsrMCITConfirmationActorId IS NOT NULL
       AND other.UsrMCITConfirmationActorId<>@Empty
 )")
                        .WithParameter("Activity",confirmationActivityId)
                        .WithParameter("Request",requestId)
                        .WithParameter("VM",vmId)
                        .WithParameter("Contract",contractId)
                        .WithParameter("Pending",Pending)
                        .WithParameter("ActiveVm",ActiveVm)
                        .WithParameter("Empty",Guid.Empty)
                        .WithParameter("ActivityCompleted",new Guid("4BDBB88F-58E6-DF11-971B-001D60E938C6"))
                        .WithParameter("Successful",new Guid("632AFDD2-F616-4EA6-87D2-8ED38EED8AFF"))
                        .WithParameter("Role",new Guid("A2C5BBB3-76CC-45AD-9BB5-9D11668F4B18"))
                        .ExecuteScalar<int>(db);
                    if(confirmed!=1)
                        throw new UnauthorizedAccessException("Lifecycle execution confirmation is missing, invalid or ambiguous.");
                    var prior=new CustomQuery(_uc,@"
SELECT COUNT(*) FROM dbo.UsrPointTransaction WITH(UPDLOCK,HOLDLOCK)
WHERE UsrName=@Name AND (UsrRequestId<>@RequestId OR
 UsrVirtualMachineId<>@VmId OR UsrContractId<>@ContractId OR
 UsrTransactionTypeId<>@Restoration)")
                        .WithParameter("Name",operation).WithParameter("RequestId",requestId)
                        .WithParameter("VmId",vmId).WithParameter("ContractId",contractId)
                        .WithParameter("Restoration",Restoration).ExecuteScalar<int>(db);
                    if(prior!=0) throw new InvalidOperationException("Downgrade operation name is already used.");
                    var already=new CustomQuery(_uc,@"
SELECT COUNT(*) FROM dbo.UsrPointTransaction WITH(UPDLOCK,HOLDLOCK)
WHERE UsrName=@Name AND UsrRequestId=@RequestId")
                        .WithParameter("Name",operation)
                        .WithParameter("RequestId",requestId).ExecuteScalar<int>(db);
                    if(already!=0) throw new InvalidOperationException("Downgrade restoration already posted.");
                    var ambiguous=new CustomQuery(_uc,@"
SELECT COUNT(*) FROM dbo.UsrPointTransaction t WITH(UPDLOCK,HOLDLOCK)
WHERE t.UsrContractId=@ContractId AND t.UsrVirtualMachineId=@VmId
 AND t.UsrTransactionTypeId IN(@Generic,@AvailableUse,@RestoredUse)
 AND (t.UsrTransactionTypeId=@Generic OR
      ISNULL(t.UsrReason,N'') NOT IN(N'MCIT points consumption',N'MCIT VM resource consumption') OR
      t.UsrOriginTransactionId IS NULL OR t.UsrQuantity<=0)")
                        .WithParameter("ContractId",contractId).WithParameter("VmId",vmId)
                        .WithParameter("Generic",new Guid("cce3062d-a79e-4adb-bafe-f731ca2b3340"))
                        .WithParameter("AvailableUse",AvailableUse)
                        .WithParameter("RestoredUse",RestoredUse).ExecuteScalar<int>(db);
                    if(ambiguous!=0) throw new InvalidOperationException(
                        "Ambiguous VM consumption cannot be restored.");
                    var invalidPrevious=new CustomQuery(_uc,@"
SELECT COUNT(*) FROM dbo.UsrPointTransaction r WITH(UPDLOCK,HOLDLOCK)
JOIN dbo.UsrPointTransaction t ON t.Id=r.UsrOriginTransactionId
WHERE t.UsrContractId=@ContractId AND t.UsrVirtualMachineId=@VmId
 AND t.UsrTransactionTypeId IN(@AvailableUse,@RestoredUse)
 AND r.UsrTransactionTypeId IN(@Restoration,@TerminationRestoration)
 AND (ISNULL(r.UsrContractId,'00000000-0000-0000-0000-000000000000')<>@ContractId
      OR ISNULL(r.UsrVirtualMachineId,'00000000-0000-0000-0000-000000000000')<>@VmId
      OR r.UsrQuantity IS NULL OR r.UsrQuantity<=0)")
                        .WithParameter("ContractId",contractId).WithParameter("VmId",vmId)
                        .WithParameter("AvailableUse",AvailableUse)
                        .WithParameter("RestoredUse",RestoredUse)
                        .WithParameter("Restoration",Restoration)
                        .WithParameter("TerminationRestoration",TerminationRestoration)
                        .ExecuteScalar<int>(db);
                    if(invalidPrevious!=0) throw new InvalidOperationException(
                        "A previous restoration is invalid or belongs to another VM.");
                    var usages=new List<Usage>();
                    using(var reader=new CustomQuery(_uc,@"
SELECT t.Id,t.UsrQuantity,t.UsrTransactionTypeId,t.UsrOriginTransactionId,
 src.UsrExpirationDate,t.UsrConfigVersionId,
 COALESCE(previous.Qty,0),COALESCE(allocation.Cnt,0),COALESCE(allocation.Qty,0)
FROM dbo.UsrPointTransaction t WITH(UPDLOCK,HOLDLOCK)
JOIN dbo.UsrPointTransaction src WITH(UPDLOCK,HOLDLOCK)
 ON src.Id=t.UsrOriginTransactionId AND src.UsrContractId=t.UsrContractId
OUTER APPLY (
 SELECT SUM(r.UsrQuantity) Qty
 FROM dbo.UsrPointTransaction r WITH(UPDLOCK,HOLDLOCK)
 WHERE r.UsrOriginTransactionId=t.Id
 AND r.UsrTransactionTypeId IN(@Restoration,@TerminationRestoration)
) previous
OUTER APPLY (
 SELECT COUNT(*) Cnt,SUM(a.UsrQuantity) Qty
 FROM dbo.UsrPointAllocation a WITH(UPDLOCK,HOLDLOCK)
 WHERE a.UsrUsageTransactionId=t.Id
 AND a.UsrSourceTransactionId=src.Id
) allocation
WHERE t.UsrContractId=@ContractId AND t.UsrVirtualMachineId=@VmId
 AND t.UsrTransactionTypeId IN(@AvailableUse,@RestoredUse)
 AND t.UsrReason IN(N'MCIT points consumption',N'MCIT VM resource consumption')
ORDER BY t.UsrTransactionDate DESC,t.Id DESC")
                        .WithParameter("ContractId",contractId).WithParameter("VmId",vmId)
                        .WithParameter("Restoration",Restoration)
                        .WithParameter("TerminationRestoration",TerminationRestoration)
                        .WithParameter("AvailableUse",AvailableUse)
                        .WithParameter("RestoredUse",RestoredUse).ExecuteReader(db)) {
                        while(reader.Read()) {
                            var u=new Usage {
                                Id=reader.GetGuid(0),Quantity=reader.GetDecimal(1),
                                Type=reader.GetGuid(2),Origin=reader.GetGuid(3),
                                SourceExpiration=reader.IsDBNull(4)?(DateTime?)null:reader.GetDateTime(4),
                                ConfigVersion=reader.GetGuid(5),PreviouslyRestored=reader.GetDecimal(6)
                            };
                            if(u.Quantity<=0 || u.PreviouslyRestored<0 ||
                               u.PreviouslyRestored>u.Quantity || reader.GetInt32(7)!=1 ||
                               reader.GetDecimal(8)!=u.Quantity)
                                throw new InvalidOperationException("Original consumption trace is inconsistent.");
                            usages.Add(u);
                        }
                    }
                    if(usages.Count==0 ||
                       usages.Sum(u=>u.Quantity-u.PreviouslyRestored)!=oldPoints ||
                       oldPoints<release)
                        throw new InvalidOperationException(
                            "Allocated VM points differ from eligible traced consumption.");
                    var now=DateTime.Now;
                    var remaining=release;
                    foreach(var u in usages) {
                        if(remaining<=0) break;
                        var quantity=Math.Min(remaining,u.Quantity-u.PreviouslyRestored);
                        if(quantity<=0) continue;
                        DateTime expiry;
                        if(u.Type==AvailableUse) expiry=now.Date.AddYears(1);
                        else if(u.Type==RestoredUse && u.SourceExpiration.HasValue &&
                                u.SourceExpiration.Value.Date>now.Date)
                            expiry=u.SourceExpiration.Value;
                        else throw new InvalidOperationException(
                            "Previously restored source expired or lacks its original expiration.");
                        var inserted=new CustomQuery(_uc,@"
INSERT INTO dbo.UsrPointTransaction
(Id,CreatedOn,CreatedById,ModifiedOn,ModifiedById,UsrName,UsrQuantity,
 UsrTransactionDate,UsrExpirationDate,UsrTransactionTypeId,UsrContractId,
 UsrOriginTransactionId,UsrSourceBalanceId,UsrConfigVersionId,
 UsrVirtualMachineId,UsrRequestId,UsrRequestItemId,UsrActorId,UsrReason)
VALUES (NEWID(),@Now,@Actor,@Now,@Actor,@Name,@Quantity,
 @Now,@Expiry,@Restoration,@ContractId,@Origin,@RestoredBalance,
 @ConfigVersion,@VmId,@RequestId,@ItemId,@Actor,
 N'VM downgrade restoration; traced original consumption')")
                            .WithParameter("Now",now).WithParameter("Actor",initiator)
                            .WithParameter("Name",operation).WithParameter("Quantity",quantity)
                            .WithParameter("Expiry",expiry).WithParameter("Restoration",Restoration)
                            .WithParameter("ContractId",contractId).WithParameter("Origin",u.Id)
                            .WithParameter("RestoredBalance",RestoredBalance)
                            .WithParameter("ConfigVersion",u.ConfigVersion)
                            .WithParameter("VmId",vmId).WithParameter("RequestId",requestId)
                            .WithParameter("ItemId",itemId).Execute(db);
                        if(inserted!=1) throw new InvalidOperationException("Restoration transaction insert failed.");
                        remaining-=quantity;
                    }
                    if(remaining!=0) throw new InvalidOperationException("Downgrade restoration was incomplete.");
                    var changed=new CustomQuery(_uc,@"
UPDATE dbo.UsrVirtualMachine SET UsrCPU=@Cpu,UsrRAMGB=@Ram,
 UsrStorageGB=@Storage,UsrAllocatedPoints=@Points,
 ModifiedOn=@Now,ModifiedById=@Actor
WHERE Id=@VmId AND UsrContractId=@ContractId AND UsrStatusId=@ActiveVm
 AND UsrCPU=@OldCpu AND UsrRAMGB=@OldRam AND UsrStorageGB=@OldStorage
 AND UsrAllocatedPoints=@OldPoints")
                        .WithParameter("Cpu",newCpu).WithParameter("Ram",newRam)
                        .WithParameter("Storage",newStorage).WithParameter("Points",newPoints)
                        .WithParameter("Now",now).WithParameter("Actor",initiator)
                        .WithParameter("VmId",vmId).WithParameter("ContractId",contractId)
                        .WithParameter("ActiveVm",ActiveVm).WithParameter("OldCpu",oldCpu)
                        .WithParameter("OldRam",oldRam).WithParameter("OldStorage",oldStorage)
                        .WithParameter("OldPoints",oldPoints).Execute(db);
                    if(changed!=1) throw new InvalidOperationException("VM changed while restoring downgrade points.");
                    var itemChanged=new CustomQuery(_uc,@"
UPDATE dbo.UsrVMRequestItem SET UsrProvisioningStatusId=@Provisioned,
 ModifiedOn=@Now,ModifiedById=@Actor
WHERE Id=@ItemId AND UsrRequestId=@RequestId
 AND (UsrProvisioningStatusId IS NULL OR UsrProvisioningStatusId<>@Provisioned)")
                        .WithParameter("Provisioned",Provisioned).WithParameter("Now",now)
                        .WithParameter("Actor",initiator).WithParameter("ItemId",itemId)
                        .WithParameter("RequestId",requestId).Execute(db);
                    if(itemChanged!=1) throw new InvalidOperationException("Downgrade item could not be provisioned.");
                    var request=_uc.EntitySchemaManager.GetInstanceByName("UsrVMRequest").CreateEntity(_uc);
                    request.UseAdminRights=false;
                    if(!request.FetchFromDB(requestId,false) ||
                       request.GetTypedColumnValue<Guid>("UsrStatusId")!=Pending)
                        throw new InvalidOperationException("Downgrade request status changed.");
                    request.SetColumnValue("UsrStatusId",Completed);
                    using(UsrVMLifecycleV5DraftGuard.AuthorizeWorkflowTransition(requestId,Pending,Completed))
                        if(!request.Save()) throw new InvalidOperationException("Downgrade completion failed.");
                    db.CommitTransaction();
                } catch {db.RollbackTransaction();throw;}
            }
            try {
                new UsrMCITRestoredPointsExpiryService(_uc).RefreshContractPreview(contractId);
            } catch(Exception ex) {
                global::Common.Logging.LogManager.GetLogger("UsrMCITApprovedDowngradeRestorationService")
                    .Error("Downgrade posted but preview refresh failed: "+requestId+": "+ex);
            }
            return true;
        }
    }
}
