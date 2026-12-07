/*
 * MCIT Business Audit — VM Request Entity Event Listener (V1)
 * Create as a Creatio "Source code" schema in the UsrMCIT package.
 * Schema name suggestion: UsrMCITVMRequestAuditListener
 *
 * Requires:
 *   UsrVMRequest object, columns UsrNumber and UsrStatus (lookup).
 *   UsrMCITBusinessAuditEvent object registered in Creatio with the fields used below.
 *
 * Server-side entity events capture ORM saves, NOT direct SQL writes. This initial
 * version records successful inserts and updates. Permission/retention hardening
 * is required before production.
 */
using System;
using System.Data;
using Terrasoft.Core.DB;
using Terrasoft.Core;
using Terrasoft.Core.Entities;
using Terrasoft.Core.Entities.Events;

namespace Terrasoft.Configuration
{
    [EntityEventListener(SchemaName = "UsrVMRequest")]
    public class UsrMCITVMRequestAuditListener : BaseEntityEventListener
    {
        private const string AuditSchema = "UsrMCITBusinessAuditEvent";
        private const string RequestSchema = "UsrVMRequest";

        private static readonly Guid SubmittedStatus =
            new Guid("413c2c0c-63c6-49c1-8589-4923ced10b56");

        public override void OnInserting(object sender, EntityBeforeEventArgs e)
        {
            base.OnInserting(sender, e);
            var request = (Entity)sender;
            if (String.IsNullOrWhiteSpace(request.GetTypedColumnValue<string>("UsrNumber")))
            {
                // Stable from the record identity; no counter race or changes to existing requests.
                if (request.PrimaryColumnValue == Guid.Empty)
                    request.PrimaryColumnValue = Guid.NewGuid();
                request.SetColumnValue("UsrNumber", "REQ-" +
                    request.PrimaryColumnValue.ToString("N").ToUpperInvariant());
            }
        }
        public override void OnUpdating(object sender, EntityBeforeEventArgs e)
        {
            base.OnUpdating(sender, e);
            var request = (Entity)sender;
            var oldStatus = request.GetTypedOldColumnValue<Guid>("UsrStatusId");
            var newStatus = request.GetTypedColumnValue<Guid>("UsrStatusId");
            if (newStatus == SubmittedStatus && oldStatus != SubmittedStatus)
            {
                var targetVmId = request.GetTypedColumnValue<Guid>("UsrTargetVirtualMachineId");
                var details = request.GetTypedColumnValue<string>("UsrLifecycleDetails") ?? "";
                var lifecycleDraft = details.Contains("\"origin\":\"VM_LIFECYCLE_V5_DRAFT\"");
                var validated = lifecycleDraft
                    ? ValidateLifecycleSubmission(request.UserConnection, request.PrimaryColumnValue,
                        targetVmId, request.GetTypedColumnValue<string>("UsrLifecycleAction"))
                    : ValidateSubmission(request.UserConnection, request.PrimaryColumnValue, targetVmId);
                request.SetColumnValue("UsrEstimatedPoints", validated.Item1);

// Termination does not require a new pricing configuration.
if (lifecycleDraft &&
    request.GetTypedColumnValue<string>("UsrLifecycleAction") == "terminate" &&
    validated.Item2 == Guid.Empty)
{
    request.SetColumnValue("UsrConfigVersionId", null);
}
else
{
    request.SetColumnValue("UsrConfigVersionId", validated.Item2);
}

request.SetColumnValue("UsrResizeAdditionalPointsPreview", validated.Item3);
request.SetColumnValue("UsrResizeReductionPointsPreview", validated.Item4);

                // Record the first successful New VM submission timestamp.
                // Keep the dedicated lifecycle submission route unchanged.
                if (!lifecycleDraft && targetVmId == Guid.Empty)
                {
                    DateTime? existingSubmittedOn = null;

                    const string sql = @"
SELECT UsrSubmittedOn
FROM dbo.UsrVMRequest
WHERE Id = @RequestId";

                    using (var db = request.UserConnection.EnsureDBConnection())
                    using (var reader = new CustomQuery(request.UserConnection, sql)
                        .WithParameter("RequestId", request.PrimaryColumnValue)
                        .ExecuteReader(db))
                    {
                        if (!reader.Read())
                        {
                            throw new InvalidOperationException(
                                "The VM request could not be verified.");
                        }

                        if (!reader.IsDBNull(0))
                        {
                            existingSubmittedOn = reader.GetDateTime(0);
                        }
                    }

                    request.SetColumnValue("UsrSubmittedOn",
                        existingSubmittedOn ?? DateTime.UtcNow);
                }
            }
        }

        // Lifecycle targets are existing VMs. The provisioning validator below must
        // remain unchanged: it prices an entirely new VM and rejects zero-point items.
        private static Tuple<decimal, Guid, decimal, decimal> ValidateLifecycleSubmission(
            UserConnection uc, Guid requestId, Guid targetVmId, string action)
        {
            if (requestId == Guid.Empty || targetVmId == Guid.Empty ||
                Array.IndexOf(new[] { "upgrade", "downgrade", "terminate" }, action) < 0)
                throw new InvalidOperationException("Invalid lifecycle request or action.");
            UsrMCITScreenAccess.Demand(uc, "REQUEST_QUEUE", "Create");
            var contact = uc.CurrentUser == null ? Guid.Empty : uc.CurrentUser.ContactId;
            if (contact == Guid.Empty ||
                !UsrMCITDataScopeRuntime.ReadAuthorizedOperationalRecordIds(uc, "UsrVMRequest").Contains(requestId) ||
                !UsrMCITDataScopeRuntime.ReadAuthorizedOperationalRecordIds(uc, "UsrVirtualMachine").Contains(targetVmId))
                throw new UnauthorizedAccessException("Lifecycle request or VM is outside the user's scope.");
            const string sql = @"
SET NOCOUNT ON;
SELECT r.UsrContractId,r.UsrConfigVersionId,r.UsrRequesterId,
       r.UsrResizeAdditionalPointsPreview,r.UsrResizeReductionPointsPreview,
       v.UsrAllocatedPoints,v.UsrCPU,v.UsrRAMGB,v.UsrStorageGB,
       c.UsrCurrencyId,v.UsrStatusId,
       (SELECT COUNT(*) FROM dbo.UsrVMRequestItem WHERE UsrRequestId=r.Id)
FROM dbo.UsrVMRequest r WITH (UPDLOCK,HOLDLOCK)
JOIN dbo.UsrVirtualMachine v WITH (UPDLOCK,HOLDLOCK)
  ON v.Id=r.UsrTargetVirtualMachineId AND v.UsrContractId=r.UsrContractId
JOIN dbo.UsrMCITContract c ON c.Id=r.UsrContractId
WHERE r.Id=@RequestId AND v.Id=@VmId
  AND c.UsrStatusId='5f9739e9-4f5c-42ba-8157-d1e2468a27e4'
  AND c.UsrStartDate <= CONVERT(date,GETDATE())
  AND (c.UsrEndDate IS NULL OR c.UsrEndDate >= CONVERT(date,GETDATE()))";
            using (var db = uc.EnsureDBConnection())
            using (var reader = new CustomQuery(uc, sql)
                .WithParameter("RequestId", requestId).WithParameter("VmId", targetVmId)
                .ExecuteReader(db))
            {
                if (!reader.Read() || reader.GetGuid(2) != contact)
                    throw new UnauthorizedAccessException("Lifecycle requester cannot be verified.");
                var contractId = reader.GetGuid(0);
                var versionId = reader.IsDBNull(1) ? Guid.Empty : reader.GetGuid(1);
                var additional = reader.IsDBNull(3) ? 0m : reader.GetDecimal(3);
                var reduction = reader.IsDBNull(4) ? 0m : reader.GetDecimal(4);
                var currentPoints = reader.GetDecimal(5);
                var oldCpu = Convert.ToDecimal(reader.GetValue(6));
                var oldRam = Convert.ToDecimal(reader.GetValue(7));
                var oldStorage = Convert.ToDecimal(reader.GetValue(8));
                var currencyId = reader.IsDBNull(9) ? Guid.Empty : reader.GetGuid(9);
                var vmStatus = reader.GetGuid(10);
                var itemCount = reader.GetInt32(11);
                reader.Close();
                if (!UsrMCITDataScopeRuntime.ReadAuthorizedContractIds(uc).Contains(contractId))
                    throw new UnauthorizedAccessException("Lifecycle contract access denied.");
                if (currencyId == Guid.Empty ||
                    vmStatus != new Guid("41bb88e4-90bf-4a7e-8544-0af669ab6cbe") ||
                    currentPoints <= 0)
                    throw new InvalidOperationException("The contract currency or active VM state changed.");
                if (action == "terminate") {
                    if (additional != 0 || reduction != 0 || itemCount != 0)
                        throw new InvalidOperationException("Termination cannot consume resize points or contain a VM item.");
                    return Tuple.Create(0m, versionId, 0m, 0m);
                }
                if (versionId == Guid.Empty || itemCount != 1 ||
                    UsrMCITEffectiveConfigurationSelector.ResolveForNewRequest(uc, contractId, DateTime.Now) != versionId)
                    throw new InvalidOperationException("The resize item or active configuration changed.");
                var target = new CustomQuery(uc, @"
SELECT i.UsrCPU,i.UsrRAMGB,i.UsrStorageGB,i.UsrTotalPointsSnapshot,
       i.UsrTotalAmountSnapshot,i.UsrCurrencyId,i.UsrEstimatedPoints,
       i.UsrBillableUnits,i.UsrPointsPerUnitSnapshot,
       i.UsrResourceRateId,i.UsrAmountPerUnitSnapshot,
       i.UsrAdditionalRAMGB,i.UsrAdditionalStorageGB,i.UsrVPNMbps,i.UsrInternetMbps
FROM dbo.UsrVMRequestItem i WHERE i.UsrRequestId=@RequestId AND i.UsrConfigVersionId=@VersionId")
                    .WithParameter("RequestId", requestId).WithParameter("VersionId", versionId);
                using (var item = target.ExecuteReader(db)) {
                    if (!item.Read()) throw new InvalidOperationException("Lifecycle item version does not match.");
                    var cpu = Convert.ToDecimal(item.GetValue(0));
                    var ram = Convert.ToDecimal(item.GetValue(1));
                    var storage = Convert.ToDecimal(item.GetValue(2));
                    var points = Convert.ToDecimal(item.GetValue(3));
                    var amount = item.IsDBNull(4) ? -1m : Convert.ToDecimal(item.GetValue(4));
                    var units = item.IsDBNull(7) ? -1m : Convert.ToDecimal(item.GetValue(7));
                    var pointsPerUnit = item.IsDBNull(8) ? -1m : Convert.ToDecimal(item.GetValue(8));
                    var rateId = item.IsDBNull(9) ? Guid.Empty : item.GetGuid(9);
                    var amountPerUnit = item.IsDBNull(10) ? -1m : Convert.ToDecimal(item.GetValue(10));
                    if (item.IsDBNull(4) || Convert.ToDecimal(item.GetValue(4)) < 0 ||
                        item.IsDBNull(5) || item.GetGuid(5) != currencyId ||
                        item.IsDBNull(6) || Convert.ToDecimal(item.GetValue(6)) != points ||
                        item.IsDBNull(7) || item.IsDBNull(8) ||
                        units <= 0 || pointsPerUnit <= 0 || amountPerUnit < 0 ||
                        points != units * pointsPerUnit || amount != units * amountPerUnit ||
                        !item.IsDBNull(11) && Convert.ToDecimal(item.GetValue(11)) != 0 ||
                        !item.IsDBNull(12) && Convert.ToDecimal(item.GetValue(12)) != 0 ||
                        !item.IsDBNull(13) && Convert.ToDecimal(item.GetValue(13)) != 0 ||
                        !item.IsDBNull(14) && Convert.ToDecimal(item.GetValue(14)) != 0)
                        throw new InvalidOperationException("Lifecycle item pricing snapshot is invalid.");
                    item.Close();
                    if (rateId == Guid.Empty)
                    {
                        // The base resource bundle is included in the contract points.
                        if (pointsPerUnit != 1m || units != points ||
                            amountPerUnit != 0m || amount != 0m)
                            throw new InvalidOperationException(
                                "The point-only VM base snapshot is invalid.");

                        var configuredBaseRates = new CustomQuery(uc, @"
SELECT COUNT(*)
FROM dbo.UsrConfigResourceRate rr
JOIN dbo.UsrMCITResourceType t ON t.Id=rr.UsrResourceTypeId
WHERE rr.UsrConfigVersionId=@VersionId
  AND t.UsrCode=N'VM' AND t.UsrActive=1")
                            .WithParameter("VersionId",versionId)
                            .ExecuteScalar<int>(db);
                        if (configuredBaseRates != 0)
                            throw new InvalidOperationException(
                                "A configured VM base rate must be used.");
                    }
                    else
                    {
                        var matchingRate = new CustomQuery(uc, @"
SELECT COUNT(*)
FROM dbo.UsrConfigResourceRate rr
JOIN dbo.UsrMCITResourceType t ON t.Id=rr.UsrResourceTypeId
WHERE rr.Id=@RateId AND rr.UsrConfigVersionId=@VersionId
  AND rr.UsrCurrencyId=@CurrencyId
  AND rr.UsrPointsPerUnit=@PointsPerUnit
  AND rr.UsrAmountPerUnit=@AmountPerUnit
  AND t.UsrCode=N'VM' AND t.UsrActive=1
  AND (SELECT COUNT(*) FROM dbo.UsrConfigResourceRate otherRate
       JOIN dbo.UsrMCITResourceType otherType ON otherType.Id=otherRate.UsrResourceTypeId
       WHERE otherRate.UsrConfigVersionId=@VersionId
         AND otherType.UsrCode=N'VM' AND otherType.UsrActive=1)=1")
                            .WithParameter("RateId",rateId)
                            .WithParameter("VersionId",versionId)
                            .WithParameter("CurrencyId",currencyId)
                            .WithParameter("PointsPerUnit",pointsPerUnit)
                            .WithParameter("AmountPerUnit",amountPerUnit)
                            .ExecuteScalar<int>(db);
                        if (matchingRate != 1)
                            throw new InvalidOperationException(
                                "The VM base-resource rate has changed or is ambiguous.");
                    }
                    var invalidAddOns = new CustomQuery(uc, @"
SELECT COUNT(*) FROM dbo.UsrVMRequestItemAddOn a
JOIN dbo.UsrVMRequestItem i ON i.Id=a.UsrRequestItemId
LEFT JOIN dbo.UsrConfigAddOnRate ar ON ar.Id=a.UsrConfigAddOnRateId
LEFT JOIN dbo.UsrMCITAddOn feature ON feature.Id=ar.UsrAddOnId
WHERE i.UsrRequestId=@RequestId AND
 (ar.Id IS NULL OR feature.Id IS NULL OR ISNULL(feature.UsrActive,0)<>1
  OR ISNULL(ar.UsrActive,0)<>1 OR a.UsrAddOnId<>ar.UsrAddOnId
  OR a.UsrConfigVersionId<>@VersionId OR ar.UsrConfigVersionId<>@VersionId
  OR a.UsrCurrencyId<>@CurrencyId OR ar.UsrCurrencyId<>@CurrencyId
  OR a.UsrQuantity<=0 OR a.UsrQuantity IS NULL
  OR (ar.UsrMinQuantity>0 AND a.UsrQuantity<ar.UsrMinQuantity)
  OR (ar.UsrMaxQuantity>0 AND a.UsrQuantity>ar.UsrMaxQuantity)
  OR (ar.UsrIncrement>0 AND
     (a.UsrQuantity-COALESCE(ar.UsrMinQuantity,0))/ar.UsrIncrement<>
      FLOOR((a.UsrQuantity-COALESCE(ar.UsrMinQuantity,0))/ar.UsrIncrement))
  OR a.UsrUnitSnapshot IS NULL OR a.UsrUnitSnapshot<>ar.UsrUnit
  OR a.UsrUnitPriceSnapshot IS NULL OR a.UsrUnitPriceSnapshot<>ar.UsrUnitPrice
  OR a.UsrTotalAmountSnapshot IS NULL OR
     a.UsrTotalAmountSnapshot<>a.UsrQuantity*ar.UsrUnitPrice)")
                        .WithParameter("RequestId",requestId)
                        .WithParameter("VersionId",versionId)
                        .WithParameter("CurrencyId",currencyId).ExecuteScalar<int>(db);
                    var addOnCount = new CustomQuery(uc, @"
SELECT COUNT(*) FROM dbo.UsrVMRequestItemAddOn a
JOIN dbo.UsrVMRequestItem i ON i.Id=a.UsrRequestItemId
WHERE i.UsrRequestId=@RequestId")
                        .WithParameter("RequestId",requestId).ExecuteScalar<int>(db);
                    if (invalidAddOns!=0 || (action=="downgrade" && addOnCount!=0))
                        throw new InvalidOperationException("A lifecycle add-on snapshot is invalid for this action or configuration.");
                    using (var cfg = new CustomQuery(uc, @"
SELECT UsrCPUPerPoint,UsrRAMGBPerPoint,UsrStorageGBPerPoint,
       UsrMinPointsPerVM,UsrMaxPointsPerVM,UsrPointIncrement
FROM dbo.UsrContractConfigVersion
WHERE Id=@VersionId AND UsrContractId=@ContractId
  AND UsrConfigVersionStatusId='e7d05248-9d33-41c3-b688-c0b172b039cc'")
                        .WithParameter("VersionId",versionId).WithParameter("ContractId",contractId)
                        .ExecuteReader(db)) {
                        if (!cfg.Read())
                            throw new InvalidOperationException("Lifecycle configuration is unavailable.");
                        var delta = points - currentPoints;
                        var step = Convert.ToDecimal(cfg.GetValue(5));
                        if (step <= 0 || points < Convert.ToDecimal(cfg.GetValue(3)) ||
                            points > Convert.ToDecimal(cfg.GetValue(4)) ||
                            delta % step != 0 ||
                            cpu - oldCpu != delta * Convert.ToDecimal(cfg.GetValue(0)) ||
                            ram - oldRam != delta * Convert.ToDecimal(cfg.GetValue(1)) ||
                            storage - oldStorage != delta * Convert.ToDecimal(cfg.GetValue(2)))
                            throw new InvalidOperationException("Lifecycle dimensions differ from the effective configuration.");
                    }
                    if (action == "upgrade" &&
                        (additional <= 0 || reduction != 0 || points != currentPoints + additional ||
                         cpu < oldCpu || ram < oldRam || storage < oldStorage ||
                         (cpu == oldCpu && ram == oldRam && storage == oldStorage)))
                        throw new InvalidOperationException("Upgrade points or target resources are invalid.");
                    if (action == "downgrade" &&
                        (additional != 0 || reduction <= 0 || points != currentPoints - reduction ||
                         cpu > oldCpu || ram > oldRam || storage > oldStorage ||
                         (cpu == oldCpu && ram == oldRam && storage == oldStorage)))
                        throw new InvalidOperationException("Downgrade points or target resources are invalid.");
                    return Tuple.Create(points, versionId, additional, reduction);
                }
            }
        }

        private static Tuple<decimal, Guid, decimal, decimal> ValidateSubmission(UserConnection uc, Guid requestId, Guid targetVmId)
        {
            if (requestId == Guid.Empty)
                throw new InvalidOperationException("Save the VM request before submission.");

            const string sql = @"
SET NOCOUNT ON;
DECLARE @ContractId uniqueidentifier, @VersionId uniqueidentifier,
        @CurrencyId uniqueidentifier,
        @Today date = CONVERT(date, GETDATE());
SELECT @ContractId = r.UsrContractId, @VersionId = r.UsrConfigVersionId,
       @CurrencyId = c.UsrCurrencyId
FROM dbo.UsrVMRequest r
JOIN dbo.UsrMCITContract c ON c.Id = r.UsrContractId
WHERE r.Id = @RequestId
  AND c.UsrStatusId = '5f9739e9-4f5c-42ba-8157-d1e2468a27e4'
  AND c.UsrStartDate <= @Today
  AND (c.UsrEndDate IS NULL OR c.UsrEndDate >= @Today);
IF @VersionId IS NULL
BEGIN
    IF (SELECT COUNT(DISTINCT UsrConfigVersionId) FROM dbo.UsrVMRequestItem
        WHERE UsrRequestId = @RequestId) <> 1
        THROW 51311, 'All VM items must select one configuration version.', 1;
    SELECT TOP (1) @VersionId = UsrConfigVersionId FROM dbo.UsrVMRequestItem
        WHERE UsrRequestId = @RequestId;
END;
IF @ContractId IS NULL OR @VersionId IS NULL OR @CurrencyId IS NULL
    THROW 51301, 'An active, effective contract, configuration and currency are required.', 1;
IF (SELECT COUNT(*) FROM dbo.UsrContractConfigVersion v
    WHERE v.UsrContractId = @ContractId
      AND v.UsrConfigVersionStatusId = 'e7d05248-9d33-41c3-b688-c0b172b039cc'
      AND v.UsrEffectiveFrom <= GETDATE()
      AND (v.UsrEffectiveTo IS NULL OR v.UsrEffectiveTo >= @Today)) <> 1
    THROW 51302, 'The contract must have exactly one effective active configuration.', 1;
IF NOT EXISTS (SELECT 1 FROM dbo.UsrContractConfigVersion v
    WHERE v.Id = @VersionId AND v.UsrContractId = @ContractId
      AND v.UsrConfigVersionStatusId = 'e7d05248-9d33-41c3-b688-c0b172b039cc'
      AND v.UsrEffectiveFrom <= GETDATE()
      AND (v.UsrEffectiveTo IS NULL OR v.UsrEffectiveTo >= @Today))
    THROW 51303, 'Request configuration is not the effective active contract version.', 1;
IF NOT EXISTS (SELECT 1 FROM dbo.UsrVMRequestItem WHERE UsrRequestId = @RequestId)
    THROW 51304, 'Add at least one VM request item.', 1;
IF EXISTS (SELECT 1 FROM dbo.UsrVMRequestItem i
    JOIN dbo.UsrContractConfigVersion v ON v.Id = @VersionId
    WHERE i.UsrRequestId = @RequestId AND
      (i.UsrConfigVersionId <> @VersionId OR i.UsrConfigVersionId IS NULL
       OR i.UsrEstimatedPoints <= 0 OR i.UsrEstimatedPoints IS NULL
       OR v.UsrCPUPerPoint <= 0 OR v.UsrRAMGBPerPoint <= 0
       OR v.UsrStorageGBPerPoint <= 0
       OR i.UsrEstimatedPoints < v.UsrMinPointsPerVM
       OR i.UsrEstimatedPoints > v.UsrMaxPointsPerVM
       OR (v.UsrPointIncrement > 0 AND
           (i.UsrEstimatedPoints - v.UsrMinPointsPerVM) / v.UsrPointIncrement
           <> FLOOR((i.UsrEstimatedPoints - v.UsrMinPointsPerVM) / v.UsrPointIncrement))
       OR i.UsrCPU <> i.UsrEstimatedPoints * v.UsrCPUPerPoint
       OR i.UsrRAMGB <> i.UsrEstimatedPoints * v.UsrRAMGBPerPoint + COALESCE(i.UsrAdditionalRAMGB,0)
       OR i.UsrStorageGB <> i.UsrEstimatedPoints * v.UsrStorageGBPerPoint + COALESCE(i.UsrAdditionalStorageGB,0)
       OR COALESCE(i.UsrAdditionalRAMGB,0) < 0
       OR COALESCE(i.UsrAdditionalStorageGB,0) < 0
       OR COALESCE(i.UsrVPNMbps,0) < 0
       OR COALESCE(i.UsrInternetMbps,0) < 0))
    THROW 51305, 'A VM item has invalid quantity, dimensions or configuration.', 1;
IF EXISTS (
    SELECT 1 FROM dbo.UsrVMRequestItem i
    CROSS APPLY (VALUES
       ('ADD_RAM', COALESCE(i.UsrAdditionalRAMGB,0), 'GB'),
       ('ADD_STORAGE', COALESCE(i.UsrAdditionalStorageGB,0), 'GB'),
       ('VPN', COALESCE(i.UsrVPNMbps,0), 'Mbps'),
       ('INTERNET', COALESCE(i.UsrInternetMbps,0), 'Mbps')
    ) x(Code, Qty, Unit)
    OUTER APPLY (
       SELECT COUNT(*) AS Cnt, MAX(rr.UsrPointsPerUnit) AS PointsPerUnit,
              MAX(rr.UsrAmountPerUnit) AS AmountPerUnit,
              MAX(CONVERT(nvarchar(36), rr.UsrCurrencyId)) AS RateCurrency,
              MAX(p.Name) AS UnitName
       FROM dbo.UsrConfigResourceRate rr
       JOIN dbo.UsrMCITResourceType t ON t.Id = rr.UsrResourceTypeId
       LEFT JOIN dbo.UsrPricingUnit p ON p.Id = rr.UsrPricingUnitLookupId
       WHERE rr.UsrConfigVersionId = @VersionId AND t.UsrCode = x.Code
         AND t.UsrActive = 1
    ) rate
    WHERE i.UsrRequestId = @RequestId AND x.Qty > 0 AND
      (rate.Cnt <> 1 OR rate.PointsPerUnit IS NULL OR rate.PointsPerUnit < 0
       OR rate.AmountPerUnit IS NULL OR rate.AmountPerUnit < 0
       OR rate.RateCurrency <> CONVERT(nvarchar(36), @CurrencyId) OR rate.RateCurrency IS NULL
       OR rate.UnitName IS NULL OR rate.UnitName NOT LIKE '%' + x.Unit + '%')
) THROW 51306, 'A selected resource lacks one valid version rate, unit or currency.', 1;
IF EXISTS (
    SELECT 1 FROM dbo.UsrVMRequestItem i
    OUTER APPLY (
       SELECT SUM(x.Qty * rr.UsrPointsPerUnit) AS ExtraPoints,
              SUM(x.Qty * rr.UsrAmountPerUnit) AS ExtraAmount
       FROM (VALUES
         ('ADD_RAM',COALESCE(i.UsrAdditionalRAMGB,0)),
         ('ADD_STORAGE',COALESCE(i.UsrAdditionalStorageGB,0)),
         ('VPN',COALESCE(i.UsrVPNMbps,0)),
         ('INTERNET',COALESCE(i.UsrInternetMbps,0))
       ) x(Code,Qty)
       JOIN dbo.UsrMCITResourceType t ON t.UsrCode = x.Code
       JOIN dbo.UsrConfigResourceRate rr ON rr.UsrResourceTypeId = t.Id
            AND rr.UsrConfigVersionId = @VersionId
       WHERE x.Qty > 0
    ) calc
  WHERE i.UsrRequestId = @RequestId AND
  (i.UsrTotalPointsSnapshot IS NULL
   OR i.UsrTotalAmountSnapshot IS NULL
   OR i.UsrCurrencyId IS NULL
   OR i.UsrCurrencyId = '00000000-0000-0000-0000-000000000000'
   OR i.UsrCurrencyId <> @CurrencyId
   OR ABS(i.UsrTotalPointsSnapshot
       - i.UsrEstimatedPoints - COALESCE(calc.ExtraPoints,0)) > 0.000001
   OR ABS(i.UsrTotalAmountSnapshot
       - COALESCE(calc.ExtraAmount,0)) > 0.000001)
) THROW 51307, 'VM item pricing snapshots are incomplete or do not match version resource rates and contract currency.', 1;
IF EXISTS (
    SELECT 1 FROM dbo.UsrVMRequestItemAddOn a
    JOIN dbo.UsrVMRequestItem i ON i.Id = a.UsrRequestItemId
    LEFT JOIN dbo.UsrConfigAddOnRate ar ON ar.Id = a.UsrConfigAddOnRateId
    WHERE i.UsrRequestId = @RequestId AND
      (ar.Id IS NULL OR a.UsrAddOnId <> ar.UsrAddOnId
       OR a.UsrConfigVersionId <> @VersionId
       OR ar.UsrConfigVersionId <> @VersionId OR ISNULL(ar.UsrActive,0) <> 1
       OR a.UsrQuantity <= 0 OR a.UsrQuantity IS NULL
       OR (ar.UsrMinQuantity > 0 AND a.UsrQuantity < ar.UsrMinQuantity)
       OR (ar.UsrMaxQuantity > 0 AND a.UsrQuantity > ar.UsrMaxQuantity)
       OR (ar.UsrIncrement > 0 AND
           (a.UsrQuantity - COALESCE(ar.UsrMinQuantity,0)) / ar.UsrIncrement
           <> FLOOR((a.UsrQuantity - COALESCE(ar.UsrMinQuantity,0)) / ar.UsrIncrement))
       OR a.UsrCurrencyId <> @CurrencyId OR ar.UsrCurrencyId <> @CurrencyId
       OR a.UsrUnitSnapshot IS NULL OR a.UsrUnitSnapshot <> ar.UsrUnit
       OR a.UsrUnitPriceSnapshot IS NULL OR ar.UsrUnitPrice IS NULL
       OR ABS(a.UsrUnitPriceSnapshot - ar.UsrUnitPrice) > 0.000001
       OR a.UsrTotalAmountSnapshot IS NULL
       OR ABS(a.UsrTotalAmountSnapshot - a.UsrQuantity * ar.UsrUnitPrice) > 0.000001)
) THROW 51308, 'An add-on snapshot is invalid for this contract version.', 1;
DECLARE @Required decimal(18,8) = 0, @Free decimal(18,8) = 0;
SELECT @Required = COALESCE(SUM(UsrTotalPointsSnapshot),0)
FROM dbo.UsrVMRequestItem WHERE UsrRequestId = @RequestId;
IF @Required <= 0
    THROW 51309, 'Validated item point total must be positive.', 1;
SELECT @Free = COALESCE(SUM(CASE WHEN t.UsrQuantity > COALESCE(a.Used,0)
           THEN t.UsrQuantity - COALESCE(a.Used,0) ELSE 0 END),0)
FROM dbo.UsrPointTransaction t
OUTER APPLY (SELECT SUM(UsrQuantity) AS Used FROM dbo.UsrPointAllocation
             WHERE UsrSourceTransactionId = t.Id) a
WHERE t.UsrContractId = @ContractId AND
 (t.UsrTransactionTypeId = 'F5E6739B-9EBA-4B66-B581-E1408BC06240'
 OR (t.UsrTransactionTypeId IN
       ('A73D30E6-E5E0-4DDB-A62C-CA1A29EB2BF9',
        '65A9C955-4B2A-4E70-9BAC-4AF75F1E0AED')
     AND t.UsrExpirationDate > @Today));
DECLARE @CurrentVmPoints decimal(18,8) = NULL;
IF @TargetVmId <> '00000000-0000-0000-0000-000000000000'
BEGIN
    IF (SELECT COUNT(*) FROM dbo.UsrVMRequestItem WHERE UsrRequestId = @RequestId) <> 1
        THROW 51312, 'A resize request must contain exactly one VM item.', 1;
    SELECT @CurrentVmPoints = v.UsrAllocatedPoints
    FROM dbo.UsrVirtualMachine v
    WHERE v.Id = @TargetVmId AND v.UsrContractId = @ContractId
      AND v.UsrStatusId = '41bb88e4-90bf-4a7e-8544-0af669ab6cbe';
    IF @CurrentVmPoints IS NULL OR @CurrentVmPoints < 0
        THROW 51313, 'Target VM must be active and belong to the request contract.', 1;
END;
DECLARE @AdditionalPoints decimal(18,8) = 0;
DECLARE @ReductionPoints decimal(18,8) = 0;
DECLARE @PointsToValidate decimal(18,8) = @Required;

IF @CurrentVmPoints IS NOT NULL
BEGIN
    SET @AdditionalPoints =
        CASE WHEN @Required > @CurrentVmPoints
             THEN @Required - @CurrentVmPoints ELSE 0 END;
    SET @ReductionPoints =
        CASE WHEN @CurrentVmPoints > @Required
             THEN @CurrentVmPoints - @Required ELSE 0 END;
    SET @PointsToValidate = @AdditionalPoints;
END;

IF @Free < @PointsToValidate
    THROW 51310, 'Insufficient available and unexpired restored points for this request.', 1;

SELECT @Required, @VersionId, @ContractId,
       @AdditionalPoints, @ReductionPoints;";
            using (var db = uc.EnsureDBConnection())
            {
                using (var reader = new Terrasoft.Core.DB.CustomQuery(uc, sql)
                    .WithParameter("RequestId", requestId)
                    .WithParameter("TargetVmId", targetVmId).ExecuteReader(db))
                {
                    if (!reader.Read())
                        throw new InvalidOperationException("Submission validation returned no result.");
                    var selected = UsrMCITEffectiveConfigurationSelector.ResolveForNewRequest(uc, reader.GetGuid(2), DateTime.Now);
                    if (selected != reader.GetGuid(1))
                        throw new InvalidOperationException("The selected configuration is not the authorized effective version.");
                    return Tuple.Create(reader.GetDecimal(0), reader.GetGuid(1),
                        reader.GetDecimal(3), reader.GetDecimal(4));
                }
            }
        }

        public override void OnInserted(object sender, EntityAfterEventArgs e)
        {
            base.OnInserted(sender, e);
            var request = (Entity)sender;
            WriteAudit(request, e.PrimaryColumnValue, "VM_REQUEST_CREATED",
                "Created", "Request created", null, null, null);
        }

        public override void OnUpdated(object sender, EntityAfterEventArgs e)
        {
            base.OnUpdated(sender, e);
            var request = (Entity)sender;
            var changed = e.ModifiedColumnValues;
            var status = changed == null ? null :
                (changed.FindByName("UsrStatus") ?? changed.FindByName("UsrStatusId"));

            if (status != null && !Object.Equals(status.OldValue, status.Value))
            {
                // Only status lookup IDs are logged here, not arbitrary field data.
                WriteAudit(request, e.PrimaryColumnValue, "VM_REQUEST_STATUS_CHANGED",
                    "Status changed", "Request status changed", "UsrStatus",
                    ToSafeText(status.OldValue), ToSafeText(status.Value));
            }
            else
            {
                // One generic update event; do not log possibly sensitive field values.
                WriteAudit(request, e.PrimaryColumnValue, "VM_REQUEST_UPDATED",
                    "Updated", "Request updated", null, null, null);
            }
        }

        private static string ToSafeText(object value)
        {
            return value == null ? "" : value.ToString();
        }

        private static string RequestNumber(Entity request)
        {
            // Partial entity updates might not have UsrNumber loaded.
            if (!request.GetIsColumnValueLoaded("UsrNumber"))
            {
                return "";
            }
            var number = request.GetTypedColumnValue<string>("UsrNumber") ?? "";
            return number.Length <= 100 ? number : number.Substring(0, 100);
        }

        private static void WriteAudit(
            Entity request,
            Guid requestId,
            string eventCode,
            string action,
            string description,
            string fieldName,
            string oldValue,
            string newValue)
        {
            var userConnection = request.UserConnection;
            var schema = userConnection.EntitySchemaManager.GetInstanceByName(AuditSchema);
            var audit = schema.CreateEntity(userConnection);
            audit.SetDefColumnValues();

            var requestNumber = RequestNumber(request);
            var label = String.IsNullOrWhiteSpace(requestNumber)
                ? "VM Request " + requestId.ToString("D")
                : "VM Request " + requestNumber;

            audit.SetColumnValue("UsrName", label);
            audit.SetColumnValue("UsrEventCode", eventCode);
            audit.SetColumnValue("UsrModule", "VM Requests");
            audit.SetColumnValue("UsrRecordSchema", RequestSchema);
            audit.SetColumnValue("UsrRecordId", requestId);
            audit.SetColumnValue("UsrRecordNumber", requestNumber);
            audit.SetColumnValue("UsrAction", action);
            audit.SetColumnValue("UsrOutcome", "Success");
            audit.SetColumnValue("UsrDescription", description);

            var contactId = userConnection.CurrentUser.ContactId;
            if (contactId != Guid.Empty)
            {
                audit.SetColumnValue("UsrActorId", contactId);
            }
            if (!String.IsNullOrEmpty(fieldName))
            {
                audit.SetColumnValue("UsrFieldName", fieldName);
            }
            if (!String.IsNullOrEmpty(oldValue))
            {
                audit.SetColumnValue("UsrOldValue", oldValue);
            }
            if (!String.IsNullOrEmpty(newValue))
            {
                audit.SetColumnValue("UsrNewValue", newValue);
            }

            // Intentionally no UsrCorrelationId: no shared process correlation is known.
            // Save through Creatio's entity ORM, not an ad-hoc SQL statement.
            audit.Save(false);
        }
    }
    [EntityEventListener(SchemaName = "UsrVMRequestItemAddOn")]
    public class UsrMCITVMRequestItemAddOnSnapshotListener : BaseEntityEventListener
    {
        public override void OnInserting(object sender, EntityBeforeEventArgs e)
        {
            base.OnInserting(sender, e);
            Capture((Entity)sender);
        }

        public override void OnUpdating(object sender, EntityBeforeEventArgs e)
        {
            base.OnUpdating(sender, e);
            Capture((Entity)sender);
        }

        private static void Capture(Entity row)
        {
            var itemId = row.GetTypedColumnValue<Guid>("UsrRequestItemId");
            var rateId = row.GetTypedColumnValue<Guid>("UsrConfigAddOnRateId");
            var quantity = row.GetTypedColumnValue<decimal>("UsrQuantity");
            if (itemId == Guid.Empty || rateId == Guid.Empty || quantity <= 0)
                throw new InvalidOperationException("An add-on needs a request item, configured rate and positive quantity.");

            const string sql = @"
SELECT ar.UsrAddOnId, ar.UsrConfigVersionId, ar.UsrCurrencyId,
       ar.UsrUnit, ar.UsrUnitPrice, a.UsrName
FROM dbo.UsrConfigAddOnRate ar
JOIN dbo.UsrVMRequestItem i ON i.Id = @ItemId
JOIN dbo.UsrVMRequest r ON r.Id = i.UsrRequestId
JOIN dbo.UsrMCITContract c ON c.Id = r.UsrContractId
JOIN dbo.UsrMCITAddOn a ON a.Id = ar.UsrAddOnId
WHERE ar.Id = @RateId AND ar.UsrActive = 1
  AND ar.UsrConfigVersionId = i.UsrConfigVersionId
  AND (r.UsrConfigVersionId IS NULL OR i.UsrConfigVersionId = r.UsrConfigVersionId)
  AND ar.UsrCurrencyId = c.UsrCurrencyId
  AND ar.UsrUnit IS NOT NULL AND ar.UsrUnitPrice >= 0
  AND r.UsrStatusId IN
    ('7ea8f4ea-01ee-456d-8825-44bacf87f9df',
     '049976cb-681d-484a-b95f-e8f0cba3a1ac')
  AND (@Quantity >= ISNULL(NULLIF(ar.UsrMinQuantity,0), @Quantity))
  AND (@Quantity <= ISNULL(NULLIF(ar.UsrMaxQuantity,0), @Quantity))
  AND (ISNULL(ar.UsrIncrement,0) <= 0 OR
       (@Quantity - ISNULL(ar.UsrMinQuantity,0)) / ar.UsrIncrement =
       FLOOR((@Quantity - ISNULL(ar.UsrMinQuantity,0)) / ar.UsrIncrement));";

            using (var db = row.UserConnection.EnsureDBConnection())
            using (var reader = new CustomQuery(row.UserConnection, sql)
                .WithParameter("ItemId", itemId)
                .WithParameter("RateId", rateId)
                .WithParameter("Quantity", quantity)
                .ExecuteReader(db))
            {
                if (!reader.Read())
                    throw new InvalidOperationException(
                        "Add-on rate, configuration, currency, quantity or editable request status is invalid.");
                row.SetColumnValue("UsrAddOnId", reader.GetGuid(0));
                row.SetColumnValue("UsrConfigVersionId", reader.GetGuid(1));
                row.SetColumnValue("UsrCurrencyId", reader.GetGuid(2));
                row.SetColumnValue("UsrUnitSnapshot", reader.GetString(3));
                var unitPrice = reader.GetDecimal(4);
                row.SetColumnValue("UsrUnitPriceSnapshot", unitPrice);
                row.SetColumnValue("UsrTotalAmountSnapshot", unitPrice * quantity);
                row.SetColumnValue("UsrName", reader.IsDBNull(5) ? "Add-on" : reader.GetString(5));
            }
        }
    }

    [EntityEventListener(SchemaName = "UsrPointTransaction")]
    public class UsrMCITRestorationPreviewListener : BaseEntityEventListener
    {
        private static readonly Guid OrdinaryRestoration =
            new Guid("A73D30E6-E5E0-4DDB-A62C-CA1A29EB2BF9");
        private static readonly Guid TerminationRestoration =
            new Guid("65A9C955-4B2A-4E70-9BAC-4AF75F1E0AED");

        public override void OnInserted(object sender, EntityAfterEventArgs e)
        {
            base.OnInserted(sender, e);
            var transaction = (Entity)sender;
            var typeId = transaction.GetTypedColumnValue<Guid>("UsrTransactionTypeId");
            if (typeId != OrdinaryRestoration && typeId != TerminationRestoration)
                return;
            var contractId = transaction.GetTypedColumnValue<Guid>("UsrContractId");
            if (contractId == Guid.Empty)
                return;
            new UsrMCITRestoredPointsExpiryService(transaction.UserConnection)
                .RefreshContractPreview(contractId);
        }
    }

}
