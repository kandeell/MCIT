using System;
using System.Collections.Generic;
using System.Linq;
using System.Data;
using System.Security.Cryptography;
using Terrasoft.Core.DB;
using System.Globalization;
using System.IO;
using System.Text;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.ServiceModel;
using System.ServiceModel.Activation;
using System.ServiceModel.Web;
using Terrasoft.Core;
using Terrasoft.Core.Entities;
using Terrasoft.Core.Entities.Events;
using Terrasoft.Web.Common;

namespace Terrasoft.Configuration {
    // VM lifecycle draft and submission service. Submission is gated until BPMN routing is validated.
    [ServiceContract]
    [AspNetCompatibilityRequirements(RequirementsMode = AspNetCompatibilityRequirementsMode.Required)]
    public class UsrVMPortalService : BaseService {
        // Reuse the existing request queue permission; VM_LIFECYCLE is not configured.
        private const string ScreenCode = "REQUEST_QUEUE";
        private static bool LifecycleSubmissionRouteReady(UserConnection uc) {
            var value=Terrasoft.Core.Configuration.SysSettings.GetValue(
                uc,"UsrMCITLifecycleSubmissionRouteReady");
            bool enabled;
            return Boolean.TryParse(Convert.ToString(value,CultureInfo.InvariantCulture),
                out enabled) && enabled;
        }
        private const int MaxRows = 10000;

        [DataContract]
        private sealed class Command {
            [DataMember(Name="action")] public string Action { get; set; }
            [DataMember(Name="operationId")] public string OperationId { get; set; }
            [DataMember(Name="requestId")] public string RequestId { get; set; }
            [DataMember(Name="targets")] public List<Target> Targets { get; set; }
            [DataMember(Name="draft")] public Draft Draft { get; set; }
        }

        [OperationContract]
        [WebInvoke(Method="POST", RequestFormat=WebMessageFormat.Json,
            ResponseFormat=WebMessageFormat.Json, BodyStyle=WebMessageBodyStyle.Wrapped)]
        public string Execute(string payload) {
            string requestForLog="";
            try {
                if (String.IsNullOrWhiteSpace(payload) || payload.Length > 65536)
                    return Reply(false, "Invalid lifecycle command.", null);
                Command cmd;
                using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(payload))) {
                    cmd = (Command)new DataContractJsonSerializer(typeof(Command)).ReadObject(stream);
                }
                if (cmd == null) return Reply(false, "Invalid command.", null);
                requestForLog=cmd.RequestId ?? "";
                UsrMCITScreenAccess.Demand(UserConnection, ScreenCode, "View");
                if (cmd.Action == "load") return Reply(true, "", Load());
                if (cmd.Action == "quote") {
                    UsrMCITScreenAccess.Demand(UserConnection, ScreenCode, "Create");
                    return Reply(true, "", Quote(cmd));
                }
                if (cmd.Action == "createDraft") {
                    UsrMCITScreenAccess.Demand(UserConnection, ScreenCode, "Create");
                    return Reply(true, "Drafts saved; not submitted for approval.", CreateDrafts(cmd));
                }
                if (cmd.Action == "submitDraft") {
                    UsrMCITScreenAccess.Demand(UserConnection, ScreenCode, "Create");
                    // Keep submission closed until the approval route and post-commit
                    // dispatcher have both been activated at the controlled cutover.
                    Check(LifecycleSubmissionRouteReady(UserConnection),
                        "Lifecycle approval routing has not been validated for submission.");
                    Check(UsrMCITLifecycleApprovalDispatch.IsEnabled(UserConnection),
                        "Lifecycle approval dispatch is not active. Try again after activation.");
                    return Reply(true, "Lifecycle request submitted; approval review is queued.", SubmitDraft(cmd));
                }
                return Reply(false, "Unsupported lifecycle operation.", null);
            } catch (UnauthorizedAccessException) {
                global::Common.Logging.LogManager.GetLogger("MCITLifecycleSubmission")
                    .Warn("Lifecycle authorization denied. Request="+requestForLog);
                return Reply(false, "VM Lifecycle access denied. Verify the active screen and user scope.", null);
            } catch (DraftValidationException ex) {
                global::Common.Logging.LogManager.GetLogger("MCITLifecycleSubmission")
                    .Warn("Lifecycle validation rejected. Request="+requestForLog+"; reason="+ex.Message);
                return Reply(false, ex.Message, null);
            } catch (Exception ex) {
                global::Common.Logging.LogManager.GetLogger("MCITLifecycleSubmission")
                    .Error("VM Lifecycle operation failed. Request="+requestForLog,ex);
                return Reply(false, "VM Lifecycle operation failed. Check the server log and refresh history before retrying.", null);
            }
        }

        [DataContract] private sealed class Target {
            [DataMember(Name="vmId")] public string VmId {get;set;}
            [DataMember(Name="modifiedOn")] public string ModifiedOn {get;set;}
        }
        [DataContract] private sealed class Draft {
            [DataMember(Name="action")] public string Action {get;set;}
            [DataMember(Name="origin")] public string Origin {get;set;}
            [DataMember(Name="cpu")] public int? Cpu {get;set;}
            [DataMember(Name="ram")] public decimal? Ram {get;set;}
            [DataMember(Name="storage")] public decimal? Storage {get;set;}
            [DataMember(Name="justification")] public string Justification {get;set;}
            [DataMember(Name="requestedDate")] public string RequestedDate {get;set;}
            [DataMember(Name="backupConfirmed")] public bool BackupConfirmed {get;set;}
            [DataMember(Name="reason")] public string Reason {get;set;}
            [DataMember(Name="urgency")] public string Urgency {get;set;}
            [DataMember(Name="disposal")] public string Disposal {get;set;}
            [DataMember(Name="points")] public decimal Points {get;set;}
            [DataMember(Name="configId")] public string ConfigId {get;set;}
            [DataMember(Name="addOns")] public List<AddOnChoice> AddOns {get;set;}
            [DataMember(Name="currentCpu")] public decimal CurrentCpu {get;set;}
            [DataMember(Name="currentRam")] public decimal CurrentRam {get;set;}
            [DataMember(Name="currentStorage")] public decimal CurrentStorage {get;set;}
            [DataMember(Name="currentPoints")] public decimal CurrentPoints {get;set;}
            [DataMember(Name="estimatedCharges")] public decimal EstimatedCharges {get;set;}
            [DataMember(Name="rateSnapshot")] public List<Rate> RateSnapshot {get;set;}
            [DataMember(Name="pointConfig")] public PointConfig PointConfig {get;set;}
        }
        [DataContract] private sealed class SavedDraft {
            [DataMember(Name="id")] public string Id {get;set;}
            [DataMember(Name="number")] public string Number {get;set;}
        }
        private sealed class DraftValidationException : Exception {
            public DraftValidationException(string message) : base(message) {}
        }
        private static void Check(bool ok, string message) {
            if (!ok) throw new DraftValidationException(message);
        }
        private static string DraftJson(Draft draft) {
            using (var stream = new MemoryStream()) {
                new DataContractJsonSerializer(typeof(Draft)).WriteObject(stream, draft);
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }
        private static Draft ParseDraft(string json) {
            Check(!String.IsNullOrWhiteSpace(json) && json.Length <= 65536,
                "Lifecycle draft details are missing or oversized.");
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
                return (Draft)new DataContractJsonSerializer(typeof(Draft)).ReadObject(stream);
        }
        private LoadResult SubmitDraft(Command cmd) {
            Guid requestId;
            Check(Guid.TryParse(cmd.RequestId,out requestId) && requestId!=Guid.Empty,
                "Select a saved lifecycle draft.");
            var dispatchLog=global::Common.Logging.LogManager.GetLogger("MCITLifecycleSubmission");
            var user = UserConnection.CurrentUser;
            if(user==null || user.ContactId==Guid.Empty ||
                !UsrMCITDataScopeRuntime.ReadAuthorizedOperationalRecordIds(UserConnection,"UsrVMRequest").Contains(requestId))
                throw new UnauthorizedAccessException("Lifecycle draft access denied.");
            var edit = UserConnection.DBSecurityEngine.GetEntitySchemaOperationsRightLevel(
                user.Id,"UsrVMRequest");
            if((edit & SchemaOperationRightLevels.CanEdit)==0)
                throw new UnauthorizedAccessException("Request edit permission is required.");
            using(var db=UserConnection.EnsureDBConnection()) {
                db.StartTransaction(IsolationLevel.Serializable);
                try {
                    var lockCode = new CustomQuery(UserConnection,@"
DECLARE @Result int;
EXEC @Result=sys.sp_getapplock @Resource=@Resource,
 @LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=15000;
SELECT @Result")
                        .WithParameter("Resource","MCIT-LifecycleSubmit-"+requestId)
                        .ExecuteScalar<int>(db);
                    Check(lockCode>=0,"The lifecycle draft is being submitted elsewhere. Retry shortly.");
                    // Recheck the effective principal and rights under the same
                    // transaction that persists the submission and dispatch row.
                    UsrMCITScreenAccess.Demand(UserConnection, ScreenCode, "Create");
                    Check(UserConnection.CurrentUser!=null &&
                          UserConnection.CurrentUser.Id==user.Id &&
                          UserConnection.CurrentUser.ContactId==user.ContactId,
                          "Lifecycle submission identity changed.");
                    var currentEdit=UserConnection.DBSecurityEngine.GetEntitySchemaOperationsRightLevel(
                        user.Id,"UsrVMRequest");
                    if((currentEdit & SchemaOperationRightLevels.CanEdit)==0 ||
                       !UsrMCITDataScopeRuntime.ReadAuthorizedOperationalRecordIds(
                           UserConnection,"UsrVMRequest").Contains(requestId))
                        throw new UnauthorizedAccessException("Lifecycle request edit scope changed.");
                    var draftStatus=LookupByNames("UsrMCITRequestStatus","Draft");
                    var submittedStatus=new Guid("413c2c0c-63c6-49c1-8589-4923ced10b56");
                    var rows=ReadOne("UsrVMRequest",requestId,
                        "UsrRequester.Id","UsrStatus.Id","UsrTargetVirtualMachine.Id",
                        "UsrContract.Id","UsrAccount.Id","UsrProject.Id","UsrLifecycleAction",
                        "UsrLifecycleDetails","UsrConfigVersion.Id","UsrSubmittedOn","UsrNumber");
                    Check(rows.Count==1,"Lifecycle draft is not accessible.");
                    var row=rows[0];
                    if(Key(row,0)!=user.ContactId) throw new UnauthorizedAccessException("Draft owner mismatch.");
                    if(Key(row,1)==submittedStatus)
                        throw new DraftValidationException("This draft was already submitted. Refresh request history.");
                    Check(Key(row,1)==draftStatus && Date(row,9,"o")=="",
                        "Only an unsubmitted draft may enter lifecycle review.");
                    var vmId=Key(row,2); var contractId=Key(row,3);
                    if(!UsrMCITDataScopeRuntime.ReadAuthorizedContractIds(UserConnection).Contains(contractId) ||
                        !UsrMCITDataScopeRuntime.ReadAuthorizedOperationalRecordIds(UserConnection,"UsrVirtualMachine").Contains(vmId))
                        throw new UnauthorizedAccessException("VM or contract scope changed.");
                    var d=ParseDraft(Txt(row,7));
                    Check(d!=null && d.Origin=="VM_LIFECYCLE_V5_DRAFT" &&
                        d.Action==Txt(row,6) && new[]{"upgrade","downgrade","terminate"}.Contains(d.Action),
                        "Lifecycle draft origin or action is invalid.");
                    var vm=ReadOne("UsrVirtualMachine",vmId,
                        "ModifiedOn","UsrStatus.Name","UsrContract.Id","UsrAccount.Id",
                        "UsrProject.Id","UsrCPU","UsrRAMGB","UsrStorageGB","UsrVMCode",
                        "UsrSourceRequestItem.UsrRequest.Id","UsrAllocatedPoints").SingleOrDefault();
                    Check(vm!=null && Key(vm,2)==contractId && Key(vm,3)==Key(row,4) &&
                        Key(vm,4)==Key(row,5) &&
                        new[]{"active","suspended"}.Contains(VmStatus(Txt(vm,1))),
                        "The selected VM or contract mapping changed.");
                    Check(d.CurrentCpu==Num(vm,5) && d.CurrentRam==Num(vm,6) &&
                        d.CurrentStorage==Num(vm,7) && d.CurrentPoints==Num(vm,10),
                        "VM changed since the draft was saved. Create a new quote.");
                    var duplicate=new CustomQuery(UserConnection,@"
SELECT (SELECT COUNT(*) FROM dbo.UsrVMRequestItem WHERE UsrRequestId=@RequestId)
 +(SELECT COUNT(*) FROM dbo.UsrRequestApproval WHERE UsrRequestId=@RequestId)
 +(SELECT COUNT(*) FROM dbo.UsrFinancialTransaction WHERE UsrRequestId=@RequestId)
 +(SELECT COUNT(*) FROM dbo.SysProcessEntity link
   JOIN dbo.SysProcessLog processLog ON processLog.Id=link.SysProcessId
   WHERE link.EntityId=@RequestId AND processLog.CompleteDate IS NULL
     AND processLog.StatusId<>@ErrorStatus)")
                        .WithParameter("ErrorStatus",new Guid("f942c08d-b6e2-df11-971b-001d60e938c6"))
                        .WithParameter("RequestId",requestId).ExecuteScalar<int>(db);
                    Check(duplicate==0,"This request has an active execution, items, approvals or posting. Resolve it before retrying.");
                    if(d.Action=="terminate") {
                        Check(d.BackupConfirmed && d.Points==0 &&
                            DateTime.ParseExact(d.RequestedDate,"yyyy-MM-dd",
                                CultureInfo.InvariantCulture)>=DateTime.UtcNow.Date,
                            "Termination backup or date is no longer eligible.");
                    } else {
                        Check(Key(row,8)!=Guid.Empty &&
                            String.Equals(Key(row,8).ToString(),d.ConfigId,StringComparison.OrdinalIgnoreCase),
                            "The saved lifecycle configuration changed.");
                        var originalCpu=d.Cpu;var originalRam=d.Ram;var originalStorage=d.Storage;
                        CalculateDraft(d,vm,contractId);
                        Check(d.Cpu==originalCpu && d.Ram==originalRam && d.Storage==originalStorage,
                            "Lifecycle configuration or price changed. Save a new draft.");
                        if(d.Action=="upgrade") {
                            var availability=Configuration(contractId,true).Available;
                            Check(availability.HasValue && availability.Value>=d.Points,
                                "Available points are insufficient or cannot be verified.");
                        }
                        var itemRights=UserConnection.DBSecurityEngine.GetEntitySchemaOperationsRightLevel(
                            user.Id,"UsrVMRequestItem");
                        if((itemRights & SchemaOperationRightLevels.CanAppend)==0)
                            throw new UnauthorizedAccessException("VM item creation permission is required.");
                        var versionId=Key(row,8);
                        var currency=ReadOne("UsrMCITContract",contractId,"UsrCurrency.Id").SingleOrDefault();
                        Check(currency!=null && Key(currency,0)!=Guid.Empty,"Contract currency is missing.");
                        var currencyId=Key(currency,0);
   Guid rateId = Guid.Empty;
decimal pointRate = 1m;
decimal amountRate = 0m;

// A base VM bundle consumes contract points.
// A separate monetary rate is optional.
using (var rate = new CustomQuery(UserConnection, @"
SELECT
    rr.Id,
    rr.UsrPointsPerUnit,
    rr.UsrAmountPerUnit,
    rr.UsrCurrencyId
FROM dbo.UsrConfigResourceRate rr
JOIN dbo.UsrMCITResourceType t
    ON t.Id = rr.UsrResourceTypeId
WHERE rr.UsrConfigVersionId = @VersionId
  AND t.UsrCode = N'VM'
  AND t.UsrActive = 1")
    .WithParameter("VersionId", versionId)
    .ExecuteReader(db))
{
    if (rate.Read())
    {
        Check(!rate.IsDBNull(0) &&
              !rate.IsDBNull(1) &&
              !rate.IsDBNull(2) &&
              !rate.IsDBNull(3),
              "The configured VM base rate is incomplete.");

        Check(rate.GetGuid(3) == currencyId,
              "The VM base rate currency is invalid.");

        rateId = rate.GetGuid(0);
        pointRate = rate.GetDecimal(1);
        amountRate = rate.GetDecimal(2);

        Check(rateId != Guid.Empty &&
              pointRate > 0 &&
              amountRate >= 0,
              "The configured VM base rate is invalid.");

        Check(!rate.Read(),
              "The active configuration has multiple VM base rates.");
    }
}
                        var targetPoints=d.Action=="upgrade"?d.CurrentPoints+d.Points:d.CurrentPoints-d.Points;
                        Check(targetPoints>0 && pointRate>0 && amountRate>=0 &&
                            targetPoints%pointRate==0 && d.Cpu.HasValue &&
                            d.Ram.HasValue && d.Storage.HasValue,
                            "The VM base point or monetary snapshot is invalid.");
                        var item=UserConnection.EntitySchemaManager.GetInstanceByName("UsrVMRequestItem")
                            .CreateEntity(UserConnection);
                        item.UseAdminRights=false;item.SetDefColumnValues();
                        item.SetColumnValue("UsrRequestId",requestId);
                        item.SetColumnValue("UsrName",d.Action+" - "+Txt(vm,8));
                        item.SetColumnValue("UsrPurpose",d.Justification);
                        item.SetColumnValue("UsrConfigVersionId",versionId);
                        item.SetColumnValue("UsrCPU",d.Cpu.Value);
                        item.SetColumnValue("UsrRAMGB",d.Ram.Value);
                        item.SetColumnValue("UsrStorageGB",d.Storage.Value);
                        item.SetColumnValue("UsrAdditionalRAMGB",0m);
                        item.SetColumnValue("UsrAdditionalStorageGB",0m);
                        item.SetColumnValue("UsrVPNMbps",0m);
                        item.SetColumnValue("UsrInternetMbps",0m);
                        item.SetColumnValue("UsrEstimatedPoints",targetPoints);
                        item.SetColumnValue("UsrTotalPointsSnapshot",targetPoints);
                        item.SetColumnValue("UsrTotalAmountSnapshot",targetPoints/pointRate*amountRate);
                        item.SetColumnValue("UsrBillableUnits",targetPoints/pointRate);
                        item.SetColumnValue("UsrPointsPerUnitSnapshot",pointRate);
                        item.SetColumnValue("UsrAmountPerUnitSnapshot",amountRate);
                        // A point-only bundle has no resource-rate foreign key.
                        if (rateId != Guid.Empty)
                        {
                            item.SetColumnValue("UsrResourceRateId", rateId);
                        }
                        else
                        {
                            item.SetColumnValue("UsrResourceRateId", null);
                        }
                        item.SetColumnValue("UsrCurrencyId",currencyId);
                        item.SetColumnValue("UsrDisplayOrder",1);
                        var os=ReadOne("UsrVirtualMachine",vmId,"UsrOperatingSystem.Id")
                            .SingleOrDefault();
                        if(os!=null && Key(os,0)!=Guid.Empty)
                            item.SetColumnValue("UsrOperatingSystemId",Key(os,0));
                        Check(item.Save(),"VM item snapshot could not be saved.");
                        // The request item and every add-on snapshot share this transaction.
                        // The add-on listener independently verifies the configured rate,
                        // quantity, currency and immutable monetary snapshot.
                        foreach(var choice in d.AddOns ?? new List<AddOnChoice>()) {
                            Guid addOnRateId;
                            Check(Guid.TryParse(choice.Id,out addOnRateId) && addOnRateId!=Guid.Empty,
                                "The selected add-on rate is invalid.");
                            var addOn=UserConnection.EntitySchemaManager
                                .GetInstanceByName("UsrVMRequestItemAddOn").CreateEntity(UserConnection);
                            addOn.UseAdminRights=false;
                            addOn.SetDefColumnValues();
                            addOn.SetColumnValue("UsrRequestItemId",item.PrimaryColumnValue);
                            addOn.SetColumnValue("UsrConfigAddOnRateId",addOnRateId);
                            addOn.SetColumnValue("UsrQuantity",choice.Quantity);
                            Check(addOn.Save(),"The configured add-on snapshot could not be saved.");
                        }
                    }
                    var request=UserConnection.EntitySchemaManager.GetInstanceByName("UsrVMRequest")
                        .CreateEntity(UserConnection);
                    request.UseAdminRights=false;
                    Check(request.FetchFromDB(requestId,false),"Lifecycle request became unavailable.");
                    Check(request.GetTypedColumnValue<Guid>("UsrStatusId")==draftStatus,
                        "Draft changed before submission.");
                   // Termination does not require a new pricing configuration.
// Preserve the nullable configuration lookup.
if (d.Action == "terminate")
{
    request.SetColumnValue("UsrConfigVersionId", null);
}

request.SetColumnValue("UsrStatusId", submittedStatus);
request.SetColumnValue("UsrSubmittedOn", DateTime.UtcNow);

using (UsrVMLifecycleV5DraftGuard.AuthorizeSubmission(
    requestId, user.ContactId))
{
    Check(request.Save(),
        "Lifecycle draft could not be submitted.");
}
                    // The lifecycle signal is filtered out in UsrMCITSubmitVMRequest.
                    // The outbox insert uses this same DBExecutor and commits with the
                    // request, item and add-on snapshots. No process runs in this scope.
                    var queued = new CustomQuery(UserConnection,@"
INSERT INTO dbo.UsrMCITLifecycleApprovalOutbox
 (Id,UsrRequestId,UsrRequesterContactId,UsrState,UsrAttempts,
  UsrNextAttempt,CreatedOn,ModifiedOn,CreatedById,ModifiedById)
SELECT @Id,@RequestId,@Contact,N'Pending',0,SYSUTCDATETIME(),
       SYSUTCDATETIME(),SYSUTCDATETIME(),@Contact,@Contact
WHERE NOT EXISTS
 (SELECT 1 FROM dbo.UsrMCITLifecycleApprovalOutbox WITH(UPDLOCK,HOLDLOCK)
  WHERE UsrRequestId=@RequestId);
SELECT @@ROWCOUNT")
                        .WithParameter("Id",Guid.NewGuid())
                        .WithParameter("RequestId",requestId)
                        .WithParameter("Contact",user.ContactId).ExecuteScalar<int>(db);
                    Check(queued==1,"Lifecycle approval dispatch already exists. Refresh history.");
                    db.CommitTransaction();
                    dispatchLog.Info("Lifecycle submission committed; approval pending dispatch. Request="+requestId);
                    return new LoadResult { Saved=new List<SavedDraft> {
                        new SavedDraft {Id=requestId.ToString(),Number=Txt(row,10)} } };
                } catch (Exception ex) {
                    db.RollbackTransaction();
                    dispatchLog.Error("Lifecycle submission transaction rolled back. Request="+requestId,ex);
                    throw;
                }
            }
        }
        private static bool SameIntent(string json, Draft d) {
            try {
                Draft a;
                using(var stream=new MemoryStream(Encoding.UTF8.GetBytes(json)))
                    a=(Draft)new DataContractJsonSerializer(typeof(Draft)).ReadObject(stream);
                var left=(a.AddOns??new List<AddOnChoice>()).OrderBy(x=>x.Id).Select(x=>x.Id+":"+x.Quantity.ToString(CultureInfo.InvariantCulture));
                var right=(d.AddOns??new List<AddOnChoice>()).OrderBy(x=>x.Id).Select(x=>x.Id+":"+x.Quantity.ToString(CultureInfo.InvariantCulture));
                return a.Origin==d.Origin && a.Action==d.Action && a.Reason==d.Reason && a.Urgency==d.Urgency && a.Justification==d.Justification && a.RequestedDate==d.RequestedDate && a.Disposal==d.Disposal && a.BackupConfirmed==d.BackupConfirmed && a.Points==d.Points && a.ConfigId==d.ConfigId && left.SequenceEqual(right);
            } catch { return false; }
        }
        private static Guid DraftId(Guid operationId, Guid vmId) {
            // Same operation+VM generates the same PK on retry. Not an access token.
            using (var hash = SHA256.Create()) {
                var bytes = hash.ComputeHash(operationId.ToByteArray().Concat(vmId.ToByteArray()).ToArray());
                return new Guid(bytes.Take(16).ToArray());
            }
        }
        private List<ReadRow> ReadOne(string schema, Guid id, params string[] paths) {
            var q = new EntitySchemaQuery(UserConnection.EntitySchemaManager, schema) { UseAdminRights = false };
            q.PrimaryQueryColumn.IsAlwaysSelect = true;
            var names = paths.Select(path => q.AddColumn(path).Name).ToArray();
            q.Filters.Add(q.CreateFilterWithParameters(FilterComparisonType.Equal, "Id", id));
            return q.GetEntityCollection(UserConnection).Select(e => new ReadRow {Entity=e, Names=names}).ToList();
        }
        private Guid LookupByNames(string schema, params string[] names) {
            var rows = Read(schema, "Name");
            foreach (var name in names) {
                var hits = rows.Where(r => String.Equals(Txt(r,0).Trim(), name, StringComparison.OrdinalIgnoreCase)).ToList();
                Check(hits.Count <= 1, "Ambiguous lifecycle lookup. Contact the administrator.");
                if (hits.Count == 1) return hits[0].PrimaryColumnValue;
            }
            throw new DraftValidationException("Required lookup is missing or inaccessible: " + String.Join(" / ", names));
        }
        [DataContract] private sealed class AddOnChoice {
            [DataMember(Name="id")] public string Id {get;set;}
            [DataMember(Name="quantity")] public decimal Quantity {get;set;}
        }
        [DataContract] private sealed class Rate {
            [DataMember(Name="id")] public string Id {get;set;}
            [DataMember(Name="name")] public string Name {get;set;}
            [DataMember(Name="unit")] public string Unit {get;set;}
            [DataMember(Name="price")] public decimal Price {get;set;}
            [DataMember(Name="min")] public decimal Min {get;set;}
            [DataMember(Name="max")] public decimal Max {get;set;}
            [DataMember(Name="increment")] public decimal Increment {get;set;}
            [DataMember(Name="currency")] public string Currency {get;set;}
            [DataMember(Name="effect")] public string Effect {get;set;}
        }
        [DataContract] private sealed class PointConfig {
            [DataMember(Name="id")] public string Id {get;set;}
            [DataMember(Name="version")] public string Version {get;set;}
            [DataMember(Name="cpu")] public decimal Cpu {get;set;}
            [DataMember(Name="ram")] public decimal Ram {get;set;}
            [DataMember(Name="storage")] public decimal Storage {get;set;}
            [DataMember(Name="min")] public decimal Min {get;set;}
            [DataMember(Name="max")] public decimal Max {get;set;}
            [DataMember(Name="increment")] public decimal Increment {get;set;}
            [DataMember(Name="available")] public decimal? Available {get;set;}
            [DataMember(Name="rates")] public List<Rate> Rates {get;set;}
        }
        private PointConfig Configuration(Guid contractId, bool includeBalance) {
            var id=UsrMCITEffectiveConfigurationSelector.ResolveForNewRequest(UserConnection,contractId,DateTime.UtcNow);
            var v=ReadOne("UsrContractConfigVersion",id,"UsrVersionNumber","UsrCPUPerPoint","UsrRAMGBPerPoint","UsrStorageGBPerPoint","UsrMinPointsPerVM","UsrMaxPointsPerVM","UsrPointIncrement").SingleOrDefault();
            Check(v!=null,"Active configuration is not visible.");
            var cfg=new PointConfig {Id=id.ToString(),Version=Txt(v,0),Cpu=Num(v,1),Ram=Num(v,2),Storage=Num(v,3),Min=Num(v,4),Max=Num(v,5),Increment=Num(v,6),Rates=new List<Rate>()};
            Check(cfg.Cpu>0 && cfg.Ram>0 && cfg.Storage>0 && cfg.Increment>0 && cfg.Min>=0 && cfg.Max>=cfg.Min,"Invalid contract point configuration.");
            var rates=Read("UsrConfigAddOnRate","UsrConfigVersion.Id","UsrActive","UsrAddOn.UsrActive","UsrAddOn.UsrName","UsrUnit","UsrUnitPrice","UsrMinQuantity","UsrMaxQuantity","UsrIncrement","UsrCurrency.Name","UsrAddOn.UsrResourceEffect.Name");
            foreach(var r in rates.Where(r=>Key(r,0)==id && Convert.ToBoolean(Val(r,1)) && Convert.ToBoolean(Val(r,2)))) {
                var rate=new Rate {Id=r.PrimaryColumnValue.ToString(),Name=Txt(r,3),Unit=Txt(r,4),Price=Num(r,5),Min=Num(r,6),Max=Num(r,7),Increment=Num(r,8),Currency=Txt(r,9),Effect=Txt(r,10)};
                if(rate.Price>=0 && rate.Min>=0 && rate.Max>=rate.Min && rate.Increment>0 && !String.IsNullOrWhiteSpace(rate.Currency)) cfg.Rates.Add(rate);
            }
            // Existing ledger reader applies its own screen and record authorization. Do not bypass it.
            if(includeBalance) { try { cfg.Available=new UsrMCITOperationalReadService().PointExpiry(contractId,0,1,"",null,null,"","expiration").AvailablePoints; } catch(Exception) { cfg.Available=null; } }
            return cfg;
        }
        private LoadResult Quote(Command cmd) {
            Check(cmd.Targets!=null && cmd.Targets.Count==1 && cmd.Targets[0]!=null,"Select one VM for a resize preview.");
            Guid id; Check(Guid.TryParse(cmd.Targets[0].VmId,out id),"Invalid VM ID.");
            if(!UsrMCITDataScopeRuntime.ReadAuthorizedOperationalRecordIds(UserConnection,"UsrVirtualMachine").Contains(id)) throw new UnauthorizedAccessException();
            var vm=ReadOne("UsrVirtualMachine",id,"UsrContract.Id","ModifiedOn","UsrStatus.Name").SingleOrDefault();
            if(vm==null || !UsrMCITDataScopeRuntime.ReadAuthorizedContractIds(UserConnection).Contains(Key(vm,0))) throw new UnauthorizedAccessException();
            Check(Date(vm,1,"o")==cmd.Targets[0].ModifiedOn && new[]{"active","suspended"}.Contains(VmStatus(Txt(vm,2))),"VM changed. Refresh the list.");
            return new LoadResult { Config=Configuration(Key(vm,0),true) };
        }
        private void CalculateDraft(Draft d, ReadRow vm, Guid contractId) {
            d.CurrentCpu=Num(vm,5); d.CurrentRam=Num(vm,6); d.CurrentStorage=Num(vm,7); d.CurrentPoints=Num(vm,10);
            d.EstimatedCharges=0; d.RateSnapshot=new List<Rate>(); d.PointConfig=null;
            if(d.Action=="terminate") { d.Points=0; d.ConfigId=null; d.AddOns=null; return; }
            var cfg=Configuration(contractId,false);
            Check(String.Equals(cfg.Id,d.ConfigId,StringComparison.OrdinalIgnoreCase),"Contract configuration changed. Restart the wizard.");
            Check(d.Points>0 && d.Points%cfg.Increment==0,"Invalid point increment.");
            var delta=d.Action=="upgrade"?d.Points:-d.Points;
            Check(d.CurrentPoints+delta>=cfg.Min && d.CurrentPoints+delta<=cfg.Max,"Resulting points outside contract limits.");
            var cpu=d.CurrentCpu+delta*cfg.Cpu; var ram=d.CurrentRam+delta*cfg.Ram; var storage=d.CurrentStorage+delta*cfg.Storage;
            Check(cpu>0 && cpu<=Int32.MaxValue && cpu==Decimal.Truncate(cpu) && ram>0 && storage>0,"Invalid resulting resource configuration.");
            d.Cpu=(int)cpu; d.Ram=ram; d.Storage=storage; d.PointConfig=cfg;
            var choices=d.AddOns ?? new List<AddOnChoice>();
            Check(choices.Count<=100 && choices.All(a=>a!=null) && choices.Select(a=>a.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count()==choices.Count,"Invalid add-on selection.");
            foreach(var a in choices) {
                Check(d.Action=="upgrade" && a.Quantity>0,"Add-ons require an upgrade.");
                var r=cfg.Rates.SingleOrDefault(x=>x.Id==a.Id);
                Check(r!=null && a.Quantity>=r.Min && a.Quantity<=r.Max && (a.Quantity-r.Min)%r.Increment==0,"Invalid add-on quantity or rate changed.");
                d.RateSnapshot.Add(r); d.EstimatedCharges+=a.Quantity*r.Price;
            }
            Check(d.RateSnapshot.Select(r=>r.Currency).Distinct().Count()<=1,"Mixed currency add-ons require finance review.");
            cfg.Rates=d.RateSnapshot;
            // Base resources only: selected add-ons are persisted separately for review, never applied here.
        }
        private LoadResult CreateDrafts(Command cmd) {
            var d = cmd.Draft;
            Guid operationId;
            Check(Guid.TryParse(cmd.OperationId, out operationId) && operationId != Guid.Empty, "Invalid operation identifier.");
            Check(d != null && new[]{"upgrade","downgrade","terminate"}.Contains(d.Action), "Invalid lifecycle action.");
            Check(cmd.Targets != null && cmd.Targets.Count >= 1 && cmd.Targets.Count <= 25, "Select between 1 and 25 VMs.");
            Check(cmd.Targets.Count == 1 || d.Action == "terminate", "Bulk mode is only available for termination drafts.");
            d.Origin = "VM_LIFECYCLE_V5_DRAFT";
            d.Justification = (d.Justification ?? "").Trim();
            Check(d.Justification.Length <= 2000 && (d.Action=="terminate" || d.Justification.Length>=20), "Enter a justification of 20–2000 characters for resize.");
            DateTime requestedDate = DateTime.MinValue;
            if (d.Action == "terminate") {
                Check(new[]{"project_complete","cost_saving","migration","decommission","other"}.Contains(d.Reason) && new[]{"secure_erase","snapshot_archive","backup_transfer"}.Contains(d.Disposal), "Choose termination reason and disposal method.");
                Check(d.BackupConfirmed, "Confirm backup and data-handling requirements.");
                Check(DateTime.TryParseExact(d.RequestedDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out requestedDate), "Choose a valid termination date.");
                Check(requestedDate.Date >= DateTime.UtcNow.Date, "Termination date cannot be in the past (UTC). ");
                d.Cpu = null; d.Ram = null; d.Storage = null; d.Points=0; d.ConfigId=null; d.AddOns=null;
            } else {
                Check(new[]{"standard","high","critical"}.Contains(d.Urgency),"Select urgency.");
                Check((d.Action=="upgrade"?new[]{"capacity_growth","performance_issue","peak_season","application_req"}:new[]{"over_provisioned","cost_optimize","workload_reduced","other"}).Contains(d.Reason),"Select a primary reason.");
                d.RequestedDate = null; d.BackupConfirmed = false; d.Disposal=null;
            }
            var targets = new Dictionary<Guid,Target>();
            foreach (var t in cmd.Targets) {
                Guid id;
                Check(t != null && Guid.TryParse(t.VmId, out id) && id != Guid.Empty, "Invalid VM identifier.");
                id = Guid.Parse(t.VmId);
                Check(!targets.ContainsKey(id), "Duplicate VM selection.");
                targets.Add(id,t);
            }
            var rights = UserConnection.DBSecurityEngine.GetEntitySchemaOperationsRightLevel(UserConnection.CurrentUser.Id, "UsrVMRequest");
            if ((rights & SchemaOperationRightLevels.CanAppend) == 0) throw new UnauthorizedAccessException();
            var contact = UserConnection.CurrentUser.ContactId;
            if (contact == Guid.Empty) throw new UnauthorizedAccessException();
            var draftStatus = LookupByNames("UsrMCITRequestStatus", "Draft");
            var type = d.Action == "terminate" ? LookupByNames("UsrMCITRequestType", "Termination", "Terminate", "VM Termination") :
                d.Action == "upgrade" ? LookupByNames("UsrMCITRequestType", "Upgrade", "VM Upgrade", "Resize", "VM Resize") :
                LookupByNames("UsrMCITRequestType", "Downgrade", "VM Downgrade", "Resize", "VM Resize");
            
            var saved = new List<SavedDraft>();
            using (var db = UserConnection.EnsureDBConnection()) {
                db.StartTransaction(IsolationLevel.Serializable);
                try {
                    var vmIds = UsrMCITDataScopeRuntime.ReadAuthorizedOperationalRecordIds(UserConnection,"UsrVirtualMachine");
                    var contractIds = UsrMCITDataScopeRuntime.ReadAuthorizedContractIds(UserConnection);
                    var requestIds = UsrMCITDataScopeRuntime.ReadAuthorizedOperationalRecordIds(UserConnection,"UsrVMRequest");
                    foreach (var pair in targets.OrderBy(x => x.Key)) {
                        var vmId = pair.Key;
                        if (!vmIds.Contains(vmId)) throw new UnauthorizedAccessException();
                        var vm = ReadOne("UsrVirtualMachine",vmId,"ModifiedOn","UsrStatus.Name","UsrContract.Id","UsrAccount.Id","UsrProject.Id","UsrCPU","UsrRAMGB","UsrStorageGB","UsrVMCode","UsrSourceRequestItem.UsrRequest.Id","UsrAllocatedPoints").SingleOrDefault();
                        if (vm == null || !contractIds.Contains(Key(vm,2))) throw new UnauthorizedAccessException();
                        var id = DraftId(operationId,vmId);
                        var existing = ReadOne("UsrVMRequest",id,"UsrRequester.Id","UsrTargetVirtualMachine.Id","UsrLifecycleAction","UsrLifecycleDetails","UsrNumber").SingleOrDefault();
                        if (existing != null) {
                            if (!requestIds.Contains(id) || Key(existing,0)!=contact || Key(existing,1)!=vmId || Txt(existing,2)!=d.Action || !Txt(existing,3).Contains("VM_LIFECYCLE_V5_DRAFT"))
                                throw new UnauthorizedAccessException();
                            Check(SameIntent(Txt(existing,3),d), "This operation ID already saved a different draft. Open the request history before retrying.");
                            saved.Add(new SavedDraft {Id=id.ToString(), Number=Txt(existing,4)});
                            continue;
                        }
                        Check(!String.IsNullOrWhiteSpace(pair.Value.ModifiedOn) && Date(vm,0,"o") == pair.Value.ModifiedOn, "VM changed since loading. Close the draft dialog and refresh.");
                        Check(new[]{"active","suspended"}.Contains(VmStatus(Txt(vm,1))), "Selected VM is no longer eligible.");
                        var contractId = Key(vm,2); var accountId = Key(vm,3); var projectId = Key(vm,4);
                        Check(contractId != Guid.Empty && accountId != Guid.Empty && projectId != Guid.Empty, "VM contract, account or project is missing.");
                        var contract = ReadOne("UsrMCITContract",contractId,"UsrAccount.Id").SingleOrDefault();
                        Check(contract != null && Key(contract,0)==accountId, "VM account does not match contract account.");
                        CalculateDraft(d,vm,contractId);
                        var details=DraftJson(d);
                        Guid version = Guid.Empty;
                        if (d.Action != "terminate") {
                            var cpu=Num(vm,5); var ram=Num(vm,6); var storage=Num(vm,7);
                            bool upgrade=d.Action=="upgrade";
                            Check(upgrade ? d.Cpu.Value>=cpu && d.Ram.Value>=ram && d.Storage.Value>=storage && (d.Cpu.Value>cpu || d.Ram.Value>ram || d.Storage.Value>storage) :
                                d.Cpu.Value<=cpu && d.Ram.Value<=ram && d.Storage.Value<=storage && (d.Cpu.Value<cpu || d.Ram.Value<ram || d.Storage.Value<storage), "Target specifications do not match the chosen upgrade/downgrade direction.");
                            version=Guid.Parse(d.ConfigId);
                        }
                        var authority=Guid.Empty;
                        var originId=Key(vm,9);
                        if (originId!=Guid.Empty && requestIds.Contains(originId)) {
                            var origin=ReadOne("UsrVMRequest",originId,"UsrAuthority.Id","UsrContract.Id").SingleOrDefault();
                            if (origin!=null && Key(origin,1)==contractId) authority=Key(origin,0);
                        }
                        var entity=UserConnection.EntitySchemaManager.GetInstanceByName("UsrVMRequest").CreateEntity(UserConnection);
                        entity.UseAdminRights=false;
                        entity.SetDefColumnValues();
                        entity.SetColumnValue("Id",id);
                        entity.SetColumnValue("UsrStatusId",draftStatus);
                        entity.SetColumnValue("UsrRequestTypeId",type);
                        entity.SetColumnValue("UsrRequesterId",contact);
                        entity.SetColumnValue("UsrTargetVirtualMachineId",vmId);
                        entity.SetColumnValue("UsrContractId",contractId);
                        entity.SetColumnValue("UsrAccountId",accountId);
                        entity.SetColumnValue("UsrProjectId",projectId);
                        if (authority!=Guid.Empty) entity.SetColumnValue("UsrAuthorityId",authority);
                        if (version!=Guid.Empty) entity.SetColumnValue("UsrConfigVersionId",version);
                        var number=Convert.ToString(entity.GetColumnValue("UsrNumber"));
                        if (String.IsNullOrWhiteSpace(number)) number="LC-"+id.ToString("N").ToUpperInvariant();
                        entity.SetColumnValue("UsrNumber",number);
                        entity.SetColumnValue("UsrName",(d.Action+" draft - "+Txt(vm,8)).Substring(0,Math.Min(250,(d.Action+" draft - "+Txt(vm,8)).Length)));
                        entity.SetColumnValue("UsrLifecycleAction",d.Action);
                        entity.SetColumnValue("UsrLifecycleDetails",details);
                        entity.SetColumnValue("UsrBusinessJustification",d.Justification);
                        entity.SetColumnValue("UsrEstimatedPoints",0m);
                        entity.SetColumnValue("UsrResizeAdditionalPointsPreview",d.Action=="upgrade"?d.Points:0m);
                        entity.SetColumnValue("UsrResizeReductionPointsPreview",d.Action=="downgrade"?d.Points:0m);
                        entity.SetColumnValue("UsrIsArchived",false);
                        entity.SetColumnValue("UsrSubmittedOn",null);
                        if (d.Action=="terminate") entity.SetColumnValue("UsrRequestedDeliveryDate",requestedDate.Date);
                        Check(entity.Save(), "Creatio rejected the draft. No drafts were committed.");
                        var persisted = ReadOne("UsrVMRequest", id, "UsrStatus.Id", "UsrSubmittedOn", "UsrLifecycleDetails", "UsrNumber").SingleOrDefault();
                        Check(persisted!=null && Key(persisted,0)==draftStatus && Date(persisted,1,"o")=="" && Txt(persisted,2)==details, "Draft was changed by existing logic or is not visible. Transaction stopped.");
                        saved.Add(new SavedDraft {Id=id.ToString(), Number=Txt(persisted,3)});
                    }
                    db.CommitTransaction();
                } catch { db.RollbackTransaction(); throw; }
            }
            return new LoadResult { Saved=saved };
        }
        private static string Reply(bool success, string message, LoadResult data) {
            var result = new Result { Success = success, Message = message, Data = data };
            using (var stream = new MemoryStream()) {
                new DataContractJsonSerializer(typeof(Result)).WriteObject(stream, result);
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }
        private sealed class ReadRow {
            public Entity Entity { get; set; }
            public string[] Names { get; set; }
            public Guid PrimaryColumnValue { get { return Entity.PrimaryColumnValue; } }
        }
        private List<ReadRow> Read(string schema, params string[] paths) {
            var q = new EntitySchemaQuery(UserConnection.EntitySchemaManager, schema) { UseAdminRights = false };
            q.PrimaryQueryColumn.IsAlwaysSelect = true;
            // Use the actual aliases returned by Creatio, including lookup paths.
            var names = paths.Select(path => q.AddColumn(path).Name).ToArray();
            var rows = q.GetEntityCollection(UserConnection).ToList();
            if (rows.Count > MaxRows) throw new InvalidOperationException("Read limit exceeded.");
            return rows.Select(e => new ReadRow { Entity = e, Names = names }).ToList();
        }
        private static object Val(ReadRow e, int i) { return e.Entity.GetColumnValue(e.Names[i]); }
        private static string Txt(ReadRow e, int i) { return Convert.ToString(Val(e,i), CultureInfo.InvariantCulture) ?? ""; }
        private static Guid Key(ReadRow e, int i) {
            var v = Val(e,i); return v is Guid ? (Guid)v : Guid.Empty;
        }
        private static decimal Num(ReadRow e, int i) {
            var v = Val(e,i); if (v == null || v == DBNull.Value) throw new InvalidOperationException("Missing VM specification.");
            return Convert.ToDecimal(v, CultureInfo.InvariantCulture);
        }
        private static string Date(ReadRow e, int i, string format) {
            var v = Val(e,i); if (v == null || v == DBNull.Value) return "";
            var d = Convert.ToDateTime(v, CultureInfo.InvariantCulture);
            return d == DateTime.MinValue ? "" : d.ToString(format, CultureInfo.InvariantCulture);
        }
        private static string VmStatus(string s) {
            return (s ?? "").Trim().ToLowerInvariant();
        }
        private LoadResult Load() {
            var contractIds = UsrMCITDataScopeRuntime.ReadAuthorizedContractIds(UserConnection);
            var vmIds = UsrMCITDataScopeRuntime.ReadAuthorizedOperationalRecordIds(UserConnection,"UsrVirtualMachine");
            var requestIds = UsrMCITDataScopeRuntime.ReadAuthorizedOperationalRecordIds(UserConnection,"UsrVMRequest");
            var contracts = Read("UsrMCITContract", "UsrNumber", "UsrAccount.Name")
                .Where(e => contractIds.Contains(e.PrimaryColumnValue))
                .Select(e => new ContractRow { Id=e.PrimaryColumnValue.ToString(), Number=Txt(e,0), Authority=Txt(e,1) })
                .ToList();
            var contractMap = contracts.ToDictionary(c => c.Id);
            var vms = Read("UsrVirtualMachine", "UsrVMCode", "UsrName", "UsrContract.Id", "UsrVIP", "UsrCPU", "UsrRAMGB", "UsrStorageGB", "UsrStatus.Name", "UsrProvisionedOn", "ModifiedOn", "UsrAllocatedPoints")
                .Where(e => vmIds.Contains(e.PrimaryColumnValue) && contractMap.ContainsKey(Key(e,2).ToString()))
                .Select(e => new VmRow { RecordId=e.PrimaryColumnValue.ToString(), Id=Txt(e,0), Name=Txt(e,1), ContractId=Key(e,2).ToString(),
                    ContractNumber=contractMap[Key(e,2).ToString()].Number, Vip=Txt(e,3), Cpu=Num(e,4), Ram=Num(e,5), Storage=Num(e,6), Status=VmStatus(Txt(e,7)), ProvisionedDate=Date(e,8,"yyyy-MM-dd"), ModifiedOn=Date(e,9,"o"), Points=Num(e,10) })
                .OrderBy(v => v.Id).ToList();
            var vmMap = vms.ToDictionary(v => v.RecordId);
            // Only submitted, authorized requests attached to a currently visible VM.
            // Do not derive historical resource snapshots or actual point deltas from current VM values.
            var requests = Read("UsrVMRequest", "UsrNumber", "UsrTargetVirtualMachine.Id", "UsrLifecycleAction", "UsrStatus.Name", "UsrSubmittedOn", "UsrContract.Id", "UsrIsArchived", "UsrLifecycleDetails")
                .Where(e => requestIds.Contains(e.PrimaryColumnValue) && vmMap.ContainsKey(Key(e,1).ToString()) && contractMap.ContainsKey(Key(e,5).ToString()) && !String.IsNullOrWhiteSpace(Txt(e,2)) && !Convert.ToBoolean(Val(e,6)) && (Date(e,4,"yyyy-MM-dd") != "" || String.Equals(Txt(e,3),"Draft",StringComparison.OrdinalIgnoreCase)))
                .Select(e => new RequestRow { RequestId=Txt(e,0), RecordId=e.PrimaryColumnValue.ToString(), VmId=vmMap[Key(e,1).ToString()].Id, VmName=vmMap[Key(e,1).ToString()].Name,
                    Action=Txt(e,2).Trim().ToLowerInvariant(), Status=Txt(e,3), SubmittedAt=Date(e,4,"yyyy-MM-ddTHH:mm:ss"), Details=Txt(e,7).Contains("VM_LIFECYCLE_V5_DRAFT")?Txt(e,7):null })
                .OrderByDescending(r => r.SubmittedAt).ToList();
            var grant=UsrMCITScreenAccess.Resolve(UserConnection,ScreenCode);
            var rights=UserConnection.DBSecurityEngine.GetEntitySchemaOperationsRightLevel(UserConnection.CurrentUser.Id,"UsrVMRequest");
            return new LoadResult { Vms=vms, Contracts=contracts, Requests=requests, CanCreate=grant.Success && grant.CanCreate && (rights & SchemaOperationRightLevels.CanAppend)!=0 };
        }
        [DataContract] private sealed class Result {
            [DataMember(Name="success")] public bool Success {get;set;}
            [DataMember(Name="message")] public string Message {get;set;}
            [DataMember(Name="data")] public LoadResult Data {get;set;}
        }
        [DataContract] private sealed class LoadResult {
            [DataMember(Name="config")] public PointConfig Config {get;set;}
            [DataMember(Name="vms")] public List<VmRow> Vms {get;set;}
            [DataMember(Name="canCreate")] public bool CanCreate {get;set;}
            [DataMember(Name="saved")] public List<SavedDraft> Saved {get;set;}
            [DataMember(Name="contracts")] public List<ContractRow> Contracts {get;set;}
            [DataMember(Name="requests")] public List<RequestRow> Requests {get;set;}
        }
        [DataContract] private sealed class VmRow {
            [DataMember(Name="points")] public decimal Points {get;set;}
            [DataMember(Name="recordId")] public string RecordId {get;set;}
            [DataMember(Name="id")] public string Id {get;set;}
            [DataMember(Name="name")] public string Name {get;set;}
            [DataMember(Name="contractId")] public string ContractId {get;set;}
            [DataMember(Name="contractNumber")] public string ContractNumber {get;set;}
            [DataMember(Name="vip")] public string Vip {get;set;}
            [DataMember(Name="cpu")] public decimal Cpu {get;set;}
            [DataMember(Name="ram")] public decimal Ram {get;set;}
            [DataMember(Name="storage")] public decimal Storage {get;set;}
            [DataMember(Name="status")] public string Status {get;set;}
            [DataMember(Name="provisionedDate")] public string ProvisionedDate {get;set;}
            [DataMember(Name="modifiedOn")] public string ModifiedOn {get;set;}
        }
        [DataContract] private sealed class ContractRow {
            [DataMember(Name="id")] public string Id {get;set;}
            [DataMember(Name="number")] public string Number {get;set;}
            [DataMember(Name="authority")] public string Authority {get;set;}
        }
        [DataContract] private sealed class RequestRow {
            [DataMember(Name="details")] public string Details {get;set;}
            [DataMember(Name="requestId")] public string RequestId {get;set;}
            [DataMember(Name="recordId")] public string RecordId {get;set;}
            [DataMember(Name="vmId")] public string VmId {get;set;}
            [DataMember(Name="vmName")] public string VmName {get;set;}
            [DataMember(Name="action")] public string Action {get;set;}
            [DataMember(Name="status")] public string Status {get;set;}
            [DataMember(Name="submittedAt")] public string SubmittedAt {get;set;}
        }
    }
    // The only Draft -> Submitted transition is the validated service call on
    // this request and initiating contact, in the same synchronous save thread.
    [EntityEventListener(SchemaName = "UsrVMRequest")]
    public sealed class UsrVMLifecycleV5DraftGuard : BaseEntityEventListener {
        private const string Marker = "\"origin\":\"VM_LIFECYCLE_V5_DRAFT\"";
        private static readonly Guid SubmittedStatus = new Guid("413c2c0c-63c6-49c1-8589-4923ced10b56");
        [ThreadStatic] private static Guid _request;
        [ThreadStatic] private static Guid _contact;
        [ThreadStatic] private static Guid _workflowRequest;
        [ThreadStatic] private static Guid _workflowFrom;
        [ThreadStatic] private static Guid _workflowTo;
        private sealed class SubmissionScope : IDisposable {
            public void Dispose() { _request=Guid.Empty;_contact=Guid.Empty; }
        }
        internal static IDisposable AuthorizeSubmission(Guid requestId, Guid contactId) {
            if(requestId==Guid.Empty || contactId==Guid.Empty || _request!=Guid.Empty)
                throw new UnauthorizedAccessException("Invalid nested lifecycle submission scope.");
            _request=requestId;_contact=contactId;
            return new SubmissionScope();
        }
        private sealed class WorkflowScope : IDisposable {
            public void Dispose() {
                _workflowRequest=Guid.Empty;
                _workflowFrom=Guid.Empty;
                _workflowTo=Guid.Empty;
            }
        }
        // Only an approved BPMN Script Task may wrap its own synchronous save.
        // The scope never survives an asynchronous approval or a second request.
        public static IDisposable AuthorizeWorkflowTransition(Guid requestId,
            Guid before, Guid after) {
            if(requestId==Guid.Empty || before==Guid.Empty || after==Guid.Empty ||
                before==after || _workflowRequest!=Guid.Empty)
                throw new UnauthorizedAccessException("Invalid lifecycle workflow transition scope.");
            _workflowRequest=requestId;_workflowFrom=before;_workflowTo=after;
            return new WorkflowScope();
        }
        public override void OnUpdating(object sender, EntityBeforeEventArgs e) {
            base.OnUpdating(sender,e);
            var request = (Entity)sender;
            var oldDetails = request.GetTypedOldColumnValue<string>("UsrLifecycleDetails") ?? "";
            var newDetails = request.GetTypedColumnValue<string>("UsrLifecycleDetails") ?? "";
            if (oldDetails.IndexOf(Marker,StringComparison.Ordinal)<0 && newDetails.IndexOf(Marker,StringComparison.Ordinal)<0) return;
            var before=request.GetTypedOldColumnValue<Guid>("UsrStatusId");
            var after=request.GetTypedColumnValue<Guid>("UsrStatusId");
            var oldTime=request.GetTypedOldColumnValue<DateTime>("UsrSubmittedOn");
            var newTime=request.GetTypedColumnValue<DateTime>("UsrSubmittedOn");
            var changed=before!=after || oldTime!=newTime;
            if(oldTime!=DateTime.MinValue &&
                (request.GetTypedOldColumnValue<Guid>("UsrContractId")!=
                    request.GetTypedColumnValue<Guid>("UsrContractId") ||
                 request.GetTypedOldColumnValue<Guid>("UsrTargetVirtualMachineId")!=
                    request.GetTypedColumnValue<Guid>("UsrTargetVirtualMachineId") ||
                 request.GetTypedOldColumnValue<Guid>("UsrConfigVersionId")!=
                    request.GetTypedColumnValue<Guid>("UsrConfigVersionId") ||
                 request.GetTypedOldColumnValue<Guid>("UsrRequesterId")!=
                    request.GetTypedColumnValue<Guid>("UsrRequesterId") ||
                 request.GetTypedOldColumnValue<string>("UsrLifecycleAction")!=
                    request.GetTypedColumnValue<string>("UsrLifecycleAction")))
                throw new InvalidOperationException("Submitted lifecycle identity, VM and configuration are immutable.");
            var authorized=_request==request.PrimaryColumnValue &&
                request.UserConnection.CurrentUser!=null &&
                _contact==request.UserConnection.CurrentUser.ContactId &&
                after==SubmittedStatus && oldTime==DateTime.MinValue &&
                newTime!=DateTime.MinValue;
            var workflowAuthorized=_workflowRequest==request.PrimaryColumnValue &&
                _workflowFrom==before && _workflowTo==after &&
                oldTime!=DateTime.MinValue && newTime==oldTime &&
                oldDetails==newDetails;
            if(newDetails.IndexOf(Marker,StringComparison.Ordinal)<0 ||
                (changed && !authorized && !workflowAuthorized))
                throw new InvalidOperationException("Lifecycle V5 drafts require the dedicated approval route; do not use the generic VM submission action.");
        }
    }

    // The approval BPMN calls this after its existing approval-record updates.
    // A ThreadStatic guard scope authorizes exactly one status save in this call.
    public static class UsrMCITLifecycleApprovalTransition {
        private static readonly Guid Review = new Guid("5d87de31-758b-4218-929b-2a8363d01f32");
        private static readonly Guid Rejected = new Guid("fde42756-f1cf-4a93-89d8-416aed3fd7ab");
        private static readonly Guid Approved = new Guid("be3ee9c7-1e8b-4360-9597-6fe3ce27fdc6");
        private static readonly Guid PendingExecution = new Guid("d16b6935-b617-41c3-9acd-08b4034ab2a8");
        private static readonly Guid Yes = new Guid("4e327a21-b74e-4a0f-8c7c-06d4da404c43");
        private static readonly Guid No = new Guid("73df8aff-3962-43b8-a3ae-cd37a2347e6f");
        private static readonly Guid Finance = new Guid("a7999b08-2803-4b7c-b381-d66b99089cea");
        private static readonly Guid Technical = new Guid("49f3c5d8-4ffa-452f-872e-63309e4fcafa");

        public static bool Finish(UserConnection uc, Guid requestId, string outcome) {
            if(uc==null || requestId==Guid.Empty ||
               !new[]{"financialRejected","technicalRejected","approved"}.Contains(outcome))
                throw new InvalidOperationException("Invalid lifecycle approval transition.");
            using(var db=uc.EnsureDBConnection()) {
                db.StartTransaction(IsolationLevel.Serializable);
                try {
                    var lockResult=new CustomQuery(uc,@"
DECLARE @Result int;
EXEC @Result=sys.sp_getapplock @Resource=@Resource,
 @LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=15000;
SELECT @Result").WithParameter("Resource","MCIT-LifecycleApproval-"+requestId)
                        .ExecuteScalar<int>(db);
                    if(lockResult<0) throw new InvalidOperationException("Approval transition is busy.");
                    var request=uc.EntitySchemaManager.GetInstanceByName("UsrVMRequest").CreateEntity(uc);
                    request.UseAdminRights=false;
                    if(!request.FetchFromDB(requestId,false) ||
                       request.GetTypedColumnValue<Guid>("UsrStatusId")!=Review ||
                       request.GetTypedColumnValue<Guid>("UsrRequesterId")==Guid.Empty ||
                       request.GetTypedColumnValue<Guid>("UsrTargetVirtualMachineId")==Guid.Empty ||
                       !new[]{"upgrade","downgrade","terminate"}.Contains(
                           request.GetTypedColumnValue<string>("UsrLifecycleAction")) ||
                       !(request.GetTypedColumnValue<string>("UsrLifecycleDetails")??"")
                           .Contains("\"origin\":\"VM_LIFECYCLE_V5_DRAFT\""))
                        throw new InvalidOperationException("Lifecycle review status or identity changed.");
                    var requester=request.GetTypedColumnValue<Guid>("UsrRequesterId");
                    var contract=request.GetTypedColumnValue<Guid>("UsrContractId");
                    var vm=request.GetTypedColumnValue<Guid>("UsrTargetVirtualMachineId");
                    var count=new CustomQuery(uc,@"
SELECT COUNT(*) FROM dbo.SysAdminUnit
WHERE ContactId=@Contact AND Active=1 AND SysAdminUnitTypeValue=4")
                        .WithParameter("Contact",requester).ExecuteScalar<int>(db);
                    if(count!=1) throw new UnauthorizedAccessException("Lifecycle requester is inactive or ambiguous.");
                    var login=new CustomQuery(uc,@"
SELECT Name FROM dbo.SysAdminUnit
WHERE ContactId=@Contact AND Active=1 AND SysAdminUnitTypeValue=4")
                        .WithParameter("Contact",requester).ExecuteScalar<string>(db);
                    using(var actor=new UserConnection(uc.AppConnection)) {
                        actor.Initialize();
                        actor.Login(login,TimeZoneInfo.Utc,false);
                        if(actor.CurrentUser==null || actor.CurrentUser.ContactId!=requester)
                            throw new UnauthorizedAccessException("Lifecycle requester login changed.");
                        UsrMCITScreenAccess.Demand(actor,"REQUEST_QUEUE","Create");
                        if(!UsrMCITDataScopeRuntime.ReadAuthorizedContractIds(actor).Contains(contract) ||
                           !UsrMCITDataScopeRuntime.ReadAuthorizedOperationalRecordIds(actor,"UsrVirtualMachine").Contains(vm) ||
                           !UsrMCITDataScopeRuntime.ReadAuthorizedOperationalRecordIds(actor,"UsrVMRequest").Contains(requestId))
                            throw new UnauthorizedAccessException("Lifecycle requester scope was revoked.");
                    }
                    var sql=@"
WITH latest AS (
 SELECT UsrStageId,UsrDecisionId,UsrIsCompleted,UsrDecidedById,
 ROW_NUMBER() OVER(PARTITION BY UsrStageId
  ORDER BY UsrReviewRound DESC,UsrDecidedOn DESC,Id DESC) rn
 FROM dbo.UsrRequestApproval WITH(UPDLOCK,HOLDLOCK)
 WHERE UsrRequestId=@RequestId AND UsrStageId IN(@Finance,@Technical))
SELECT UsrStageId,UsrDecisionId
FROM latest WHERE rn=1 AND UsrIsCompleted=1 AND UsrDecidedById IS NOT NULL";
                    var decisions=new Dictionary<Guid,Guid>();
                    using(var reader=new CustomQuery(uc,sql)
                        .WithParameter("RequestId",requestId)
                        .WithParameter("Finance",Finance)
                        .WithParameter("Technical",Technical).ExecuteReader(db)) {
                        while(reader.Read()) decisions.Add(reader.GetGuid(0),reader.GetGuid(1));
                    }
                    Guid finance,technical;
                    var financeFound=decisions.TryGetValue(Finance,out finance);
                    var technicalFound=decisions.TryGetValue(Technical,out technical);
                    var valid=outcome=="financialRejected"
                        ? financeFound && finance==No && !technicalFound
                        : outcome=="technicalRejected"
                            ? financeFound && finance==Yes && technicalFound && technical==No
                            : financeFound && finance==Yes && technicalFound && technical==Yes;
                    if(!valid) throw new InvalidOperationException("Approval evidence differs from the BPMN outcome.");
                    var next=outcome=="approved"?Approved:Rejected;
                    request.SetColumnValue("UsrStatusId",next);
                    using(UsrVMLifecycleV5DraftGuard.AuthorizeWorkflowTransition(requestId,Review,next))
                        if(!request.Save()) throw new InvalidOperationException("Approval outcome was not saved.");
                    if(outcome=="approved") {
                        request.SetColumnValue("UsrStatusId",PendingExecution);
                        using(UsrVMLifecycleV5DraftGuard.AuthorizeWorkflowTransition(
                            requestId,Approved,PendingExecution))
                            if(!request.Save())
                                throw new InvalidOperationException("Approved lifecycle execution was not queued.");
                    }
                    db.CommitTransaction();
                    return true;
                } catch { db.RollbackTransaction(); throw; }
            }
        }
    }
}

