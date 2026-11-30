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
    // V6: server-backed point/configuration preview and authorized draft creation only. No approval or ledger mutation.
    [ServiceContract]
    [AspNetCompatibilityRequirements(RequirementsMode = AspNetCompatibilityRequirementsMode.Required)]
    public class UsrVMPortalService : BaseService {
        // Verify this exact code against UsrMCITPermissionScreen before deployment.
        private const string ScreenCode = "VM_LIFECYCLE";
        private const int MaxRows = 10000;

        [DataContract]
        private sealed class Command {
            [DataMember(Name="action")] public string Action { get; set; }
            [DataMember(Name="operationId")] public string OperationId { get; set; }
            [DataMember(Name="targets")] public List<Target> Targets { get; set; }
            [DataMember(Name="draft")] public Draft Draft { get; set; }
        }

        [OperationContract]
        [WebInvoke(Method="POST", RequestFormat=WebMessageFormat.Json,
            ResponseFormat=WebMessageFormat.Json, BodyStyle=WebMessageBodyStyle.Wrapped)]
        public string Execute(string payload) {
            try {
                if (String.IsNullOrWhiteSpace(payload) || payload.Length > 65536)
                    return Reply(false, "Invalid lifecycle command.", null);
                Command cmd;
                using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(payload))) {
                    cmd = (Command)new DataContractJsonSerializer(typeof(Command)).ReadObject(stream);
                }
                if (cmd == null) return Reply(false, "Invalid command.", null);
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
                return Reply(false, "Unsupported lifecycle operation.", null);
            } catch (UnauthorizedAccessException) {
                return Reply(false, "VM Lifecycle access denied. Verify the active screen and user scope.", null);
            } catch (DraftValidationException ex) {
                return Reply(false, ex.Message, null);
            } catch (Exception ex) {
                System.Diagnostics.Trace.TraceError("VM Lifecycle operation failed: {0}", ex);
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
                .Select(e => new RequestRow { RequestId=Txt(e,0), VmId=vmMap[Key(e,1).ToString()].Id, VmName=vmMap[Key(e,1).ToString()].Name,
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
            [DataMember(Name="vmId")] public string VmId {get;set;}
            [DataMember(Name="vmName")] public string VmName {get;set;}
            [DataMember(Name="action")] public string Action {get;set;}
            [DataMember(Name="status")] public string Status {get;set;}
            [DataMember(Name="submittedAt")] public string SubmittedAt {get;set;}
        }
    }
    // Protect V5 staging drafts from the generic Submitted signal while the
    // dedicated lifecycle approval route is absent. Does not touch existing requests.
    [EntityEventListener(SchemaName = "UsrVMRequest")]
    public sealed class UsrVMLifecycleV5DraftGuard : BaseEntityEventListener {
        private const string Marker = "\"origin\":\"VM_LIFECYCLE_V5_DRAFT\"";
        public override void OnUpdating(object sender, EntityBeforeEventArgs e) {
            base.OnUpdating(sender,e);
            var request = (Entity)sender;
            var oldDetails = request.GetTypedOldColumnValue<string>("UsrLifecycleDetails") ?? "";
            var newDetails = request.GetTypedColumnValue<string>("UsrLifecycleDetails") ?? "";
            if (oldDetails.IndexOf(Marker,StringComparison.Ordinal)<0 && newDetails.IndexOf(Marker,StringComparison.Ordinal)<0) return;
            if (newDetails.IndexOf(Marker,StringComparison.Ordinal)<0 ||
                request.GetTypedOldColumnValue<Guid>("UsrStatusId") != request.GetTypedColumnValue<Guid>("UsrStatusId") ||
                request.GetTypedOldColumnValue<DateTime>("UsrSubmittedOn") != request.GetTypedColumnValue<DateTime>("UsrSubmittedOn"))
                throw new InvalidOperationException("Lifecycle V5 drafts require the dedicated approval route; do not use the generic VM submission action.");
        }
    }
}
