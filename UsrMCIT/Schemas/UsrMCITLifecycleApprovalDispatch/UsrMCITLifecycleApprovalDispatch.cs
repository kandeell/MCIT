namespace Terrasoft.Configuration {
    using System;
    using System.Collections.Generic;
    using System.Data;
    using System.Globalization;
    using System.Linq;
    using System.Text;
    using System.Web.Security;
    using Terrasoft.Core;
    using Terrasoft.Core.Configuration;
    using Terrasoft.Core.DB;
    using Terrasoft.Core.Entities;
    using Terrasoft.Core.Entities.Events;
    using Terrasoft.Core.Scheduler;
    using Terrasoft.Web.Common;

    // Block ordinary entity updates to the technical queue. The submission
    // service enqueues only after authenticating the requester and uses its
    // own parameterized insert in the request transaction.
    [EntityEventListener(SchemaName="UsrMCITLifecycleApprovalOutbox")]
    public sealed class UsrMCITLifecycleOutboxWriteGuard : BaseEntityEventListener {
        private static void DemandSystem(object sender) {
            var uc=((Entity)sender).UserConnection;
            Guid systemId;
            if(uc==null || uc.CurrentUser==null ||
               !Guid.TryParse(Convert.ToString(Terrasoft.Core.Configuration.SysSettings.GetValue(uc,"SystemUser")),out systemId) ||
               systemId==Guid.Empty || uc.CurrentUser.Id!=systemId)
                throw new UnauthorizedAccessException("Lifecycle dispatch queue is system managed.");
        }
        public override void OnInserting(object sender,EntityBeforeEventArgs e) {
            base.OnInserting(sender,e);DemandSystem(sender);
        }
        public override void OnUpdating(object sender,EntityBeforeEventArgs e) {
            base.OnUpdating(sender,e);DemandSystem(sender);
        }
        public override void OnDeleting(object sender,EntityBeforeEventArgs e) {
            base.OnDeleting(sender,e);DemandSystem(sender);
        }
    }

    // Only the system scheduler calls Drain. No web-service or public process calls it.
    public static class UsrMCITLifecycleApprovalDispatch {
        private const string ProcessName = "UsrMCITSubmitVMRequest";
        private static readonly Guid Submitted = new Guid("413c2c0c-63c6-49c1-8589-4923ced10b56");
        private static readonly Guid FailedProcess = new Guid("f942c08d-b6e2-df11-971b-001d60e938c6");
        private static readonly global::Common.Logging.ILog Log =
            global::Common.Logging.LogManager.GetLogger("MCITLifecycleApprovalDispatch");

        private static Guid SystemId(UserConnection uc) {
            Guid id;
            if (!Guid.TryParse(Convert.ToString(Terrasoft.Core.Configuration.SysSettings.GetValue(uc,"SystemUser")),out id) ||
                id==Guid.Empty) throw new UnauthorizedAccessException("SystemUser setting unavailable.");
            return id;
        }
        private static void DemandSystem(UserConnection uc) {
            if (uc==null || uc.CurrentUser==null || uc.CurrentUser.Id!=SystemId(uc))
                throw new UnauthorizedAccessException("Lifecycle approval dispatch requires the configured SystemUser.");
        }
        public static bool IsEnabled(UserConnection uc) {
            bool value;
            return Boolean.TryParse(Convert.ToString(Terrasoft.Core.Configuration.SysSettings.GetValue(
                uc,"UsrMCITLifecycleApprovalDispatchEnabled")),out value) && value;
        }
        // Executed by the new manual BPMN entry before the shared request read.
        // A caller-supplied request ID or claim token alone is never authorization.
        private static readonly string[] ProofPurpose = {
            "UsrMCIT", "LifecycleApprovalDispatch", "v1"
        };
        private static string ProtectLaunch(Guid requestId, Guid token) {
            var payload=Encoding.UTF8.GetBytes(requestId.ToString("D")+"|"+token.ToString("D"));
            return Convert.ToBase64String(MachineKey.Protect(payload,ProofPurpose));
        }
        private static void DemandLaunchProof(Guid requestId, Guid token,string proof) {
            if(String.IsNullOrWhiteSpace(proof) || proof.Length>2048)
                throw new UnauthorizedAccessException("Trusted approval dispatch proof is missing.");
            byte[] plaintext;
            try { plaintext=MachineKey.Unprotect(Convert.FromBase64String(proof),ProofPurpose); }
            catch(FormatException) { throw new UnauthorizedAccessException("Trusted approval dispatch proof is invalid."); }
            if(plaintext==null || !String.Equals(Encoding.UTF8.GetString(plaintext),
                requestId.ToString("D")+"|"+token.ToString("D"),StringComparison.Ordinal))
                throw new UnauthorizedAccessException("Trusted approval dispatch proof does not match the claim.");
        }
        // Process logs are buffered (2 seconds on this installation). A freshly
        // launched execution can be absent briefly; never relax its predicates.
        private static int ReadPersistedExecutionCount(Func<int> read) {
            var timer=System.Diagnostics.Stopwatch.StartNew();
            while(true) {
                var count=read();
                if(count!=0 || timer.ElapsedMilliseconds>=10000) return count;
                System.Threading.Thread.Sleep(100);
            }
        }
        public static void VerifyClaim(UserConnection uc, Guid processId,
            Guid requestId, Guid token,string proof) {
            DemandSystem(uc);
            if (!IsEnabled(uc) || processId==Guid.Empty || requestId==Guid.Empty ||
                token==Guid.Empty) throw new UnauthorizedAccessException("Approval dispatch is unavailable.");
            try {
                DemandLaunchProof(requestId,token,proof);
                Guid requester, contract, vm, status, systemId=SystemId(uc);
                string login,action;
                using(var db=uc.EnsureDBConnection()) {
                    // SysProcessLog.CreatedById is a Contact lookup in this
                    // Creatio installation; SystemUser is a SysAdminUnit ID.
                    // The creator is corroborating evidence, while the live,
                    // transaction-owned outbox claim is the authorization fence.
                    var process=ReadPersistedExecutionCount(()=>new CustomQuery(uc,@"
SELECT COUNT(*) FROM dbo.SysProcessLog p
JOIN dbo.SysAdminUnit systemUser ON systemUser.Id=@System
JOIN dbo.UsrMCITLifecycleApprovalOutbox o ON o.UsrRequestId=@Request
WHERE p.Id=@Process AND p.CreatedById=systemUser.ContactId
 AND systemUser.Active=1 AND systemUser.SysAdminUnitTypeValue=4
 AND p.SysSchemaId=(SELECT TOP (1) Id FROM dbo.SysSchema WHERE UId=@ProcessSchema)
 AND o.UsrClaimToken=@Token AND o.UsrState=N'Dispatching'
 AND o.UsrLeaseUntil>SYSUTCDATETIME()
 AND p.StartDate>=DATEADD(minute,-5,o.UsrLeaseUntil)
 AND p.StartDate<=o.UsrLeaseUntil")
                        .WithParameter("Process",processId)
                        .WithParameter("System",systemId)
                        .WithParameter("Request",requestId)
                        .WithParameter("Token",token)
                        .WithParameter("ProcessSchema",new Guid("0c7a91f9-d1d8-4747-a7dc-a21dca6d5625"))
                        .ExecuteScalar<int>(db));
                    if(process!=1) {
                        var diagnostic=new CustomQuery(uc,@"
SELECT CONCAT('LogRows=',(SELECT COUNT(*) FROM dbo.SysProcessLog WHERE Id=@Process),
 ';CreatorRows=',(SELECT COUNT(*) FROM dbo.SysProcessLog p JOIN dbo.SysAdminUnit u ON u.Id=@System WHERE p.Id=@Process AND p.CreatedById=u.ContactId AND u.Active=1 AND u.SysAdminUnitTypeValue=4),
 ';SchemaRows=',(SELECT COUNT(*) FROM dbo.SysProcessLog p JOIN dbo.SysSchema s ON s.Id=p.SysSchemaId WHERE p.Id=@Process AND s.UId=@ProcessSchema),
 ';ClaimRows=',(SELECT COUNT(*) FROM dbo.UsrMCITLifecycleApprovalOutbox WHERE UsrRequestId=@Request AND UsrClaimToken=@Token AND UsrState=N'Dispatching' AND UsrLeaseUntil>SYSUTCDATETIME()),
 ';WindowRows=',(SELECT COUNT(*) FROM dbo.SysProcessLog p JOIN dbo.UsrMCITLifecycleApprovalOutbox o ON o.UsrRequestId=@Request WHERE p.Id=@Process AND p.StartDate>=DATEADD(minute,-5,o.UsrLeaseUntil) AND p.StartDate<=o.UsrLeaseUntil))")
                            .WithParameter("Process",processId).WithParameter("System",systemId)
                            .WithParameter("ProcessSchema",new Guid("0c7a91f9-d1d8-4747-a7dc-a21dca6d5625"))
                            .WithParameter("Request",requestId).WithParameter("Token",token)
                            .ExecuteScalar<string>(db);
                        // Creatio can execute the first script task before its
                        // SysProcessLog row is committed. The launch proof is
                        // authenticated above and the live claim is checked
                        // below; only defer the corroborating log check when
                        // no row exists yet. A persisted mismatching row is
                        // always rejected, including wrong creator or schema.
                        var persisted=new CustomQuery(uc,@"
SELECT COUNT(*) FROM dbo.SysProcessLog WHERE Id=@Process")
                            .WithParameter("Process",processId).ExecuteScalar<int>(db);
                        if(persisted!=0)
                            throw new UnauthorizedAccessException("Trusted approval dispatch process or claim mismatch. "+diagnostic);
                        var liveClaim=new CustomQuery(uc,@"
SELECT COUNT(*) FROM dbo.UsrMCITLifecycleApprovalOutbox
WHERE UsrRequestId=@Request AND UsrClaimToken=@Token
 AND UsrState=N'Dispatching' AND UsrLeaseUntil>SYSUTCDATETIME()")
                            .WithParameter("Request",requestId).WithParameter("Token",token)
                            .ExecuteScalar<int>(db);
                        if(liveClaim!=1)
                            throw new UnauthorizedAccessException("Trusted approval dispatch claim is missing or expired. "+diagnostic);
                        Log.Warn("Approval process log is not committed at the validated launch boundary. Request="+requestId+" Process="+processId);
                    }
                    using(var reader=new CustomQuery(uc,@"
SELECT o.UsrRequesterContactId,r.UsrRequesterId,r.UsrContractId,
 r.UsrTargetVirtualMachineId,r.UsrStatusId,r.UsrLifecycleAction,
 r.UsrSubmittedOn,r.UsrLifecycleDetails,
 (SELECT COUNT(*) FROM dbo.UsrVMRequestItem WHERE UsrRequestId=r.Id),
 (SELECT COUNT(*) FROM dbo.UsrRequestApproval WHERE UsrRequestId=r.Id),
 (SELECT COUNT(*) FROM dbo.UsrFinancialTransaction WHERE UsrRequestId=r.Id)
FROM dbo.UsrMCITLifecycleApprovalOutbox o
JOIN dbo.UsrVMRequest r ON r.Id=o.UsrRequestId
WHERE o.UsrRequestId=@Request AND o.UsrClaimToken=@Token
 AND o.UsrState=N'Dispatching' AND o.UsrLeaseUntil>SYSUTCDATETIME()
AND ISNULL(r.UsrIsArchived,0)=0")
                        .WithParameter("Request",requestId)
                        .WithParameter("Token",token).ExecuteReader(db)) {
                        if(!reader.Read() || reader.IsDBNull(0) || reader.IsDBNull(1) ||
                            reader.IsDBNull(2) || reader.IsDBNull(3) || reader.IsDBNull(4) ||
                            reader.IsDBNull(6) || reader.IsDBNull(7))
                            throw new UnauthorizedAccessException("Committed approval dispatch claim not found.");
                        requester=reader.GetGuid(0); contract=reader.GetGuid(2);
                        vm=reader.GetGuid(3); status=reader.GetGuid(4);
                        action=reader.IsDBNull(5)?"":reader.GetString(5);
                        var details=reader.GetString(7);
                        if(requester==Guid.Empty || requester!=reader.GetGuid(1) ||
                            status!=Submitted || reader.GetDateTime(6)==DateTime.MinValue ||
                            !details.Contains("\"origin\":\"VM_LIFECYCLE_V5_DRAFT\"") ||
                            !(action=="upgrade" || action=="downgrade" || action=="terminate") ||
                            reader.GetInt32(8)!=(action=="terminate"?0:1) ||
                            reader.GetInt32(9)!=0 || reader.GetInt32(10)!=0 || reader.Read())
                            throw new InvalidOperationException("Lifecycle approval state is no longer eligible.");
                    }
                    login=new CustomQuery(uc,@"
SELECT CASE WHEN COUNT(*)=1 THEN MAX(Name) ELSE NULL END
FROM dbo.SysAdminUnit WHERE ContactId=@Contact AND Active=1
 AND SysAdminUnitTypeValue=4")
                        .WithParameter("Contact",requester).ExecuteScalar<string>(db);
                }
                if(String.IsNullOrWhiteSpace(login))
                    throw new UnauthorizedAccessException("Lifecycle requester is not an active unique user.");
                using(var actor=new UserConnection(uc.AppConnection)) {
                    actor.Initialize();
                    actor.Login(login,TimeZoneInfo.Utc,false);
                    if(actor.CurrentUser==null || actor.CurrentUser.ContactId!=requester)
                        throw new UnauthorizedAccessException("Lifecycle requester identity mismatch.");
                    UsrMCITScreenAccess.Demand(actor,"REQUEST_QUEUE","Create");
                    if(!UsrMCITDataScopeRuntime.ReadAuthorizedContractIds(actor).Contains(contract) ||
                       !UsrMCITDataScopeRuntime.ReadAuthorizedOperationalRecordIds(actor,"UsrVMRequest").Contains(requestId) ||
                       !UsrMCITDataScopeRuntime.ReadAuthorizedOperationalRecordIds(actor,"UsrVirtualMachine").Contains(vm))
                        throw new UnauthorizedAccessException("Lifecycle requester lost contract or VM access.");
                    var rights=actor.DBSecurityEngine;
                    var reqOps=rights.GetEntitySchemaOperationsRightLevel(actor.CurrentUser.Id,"UsrVMRequest");
                    var vmOps=rights.GetEntitySchemaOperationsRightLevel(actor.CurrentUser.Id,"UsrVirtualMachine");
                    if((reqOps & SchemaOperationRightLevels.CanRead)==0 ||
                       (reqOps & SchemaOperationRightLevels.CanEdit)==0 ||
                       (vmOps & SchemaOperationRightLevels.CanRead)==0 ||
                       (rights.GetEntitySchemaRecordRightLevel(actor.CurrentUser.Id,"UsrVMRequest",requestId)
                           & SchemaRecordRightLevels.CanRead)==0 ||
                       (rights.GetEntitySchemaRecordRightLevel(actor.CurrentUser.Id,"UsrVirtualMachine",vm)
                           & SchemaRecordRightLevels.CanRead)==0)
                        throw new UnauthorizedAccessException("Lifecycle request or VM record permission denied.");
                }
                // Fence the approval entry before it reaches any approval creation.
                // A crashed process that passed this fence requires reconciliation;
                // its outbox row must never be automatically claimed a second time.
                using(var db=uc.EnsureDBConnection()) {
                    db.StartTransaction(IsolationLevel.Serializable);
                    try {
                        var accepted=new CustomQuery(uc,@"
UPDATE dbo.UsrMCITLifecycleApprovalOutbox
SET UsrState=N'Accepted',ModifiedOn=SYSUTCDATETIME()
WHERE UsrRequestId=@Request AND UsrClaimToken=@Token
 AND UsrState=N'Dispatching' AND UsrLeaseUntil>SYSUTCDATETIME()
 AND EXISTS (
    SELECT 1 FROM dbo.UsrVMRequest r
    WHERE r.Id=@Request AND r.UsrStatusId=@Submitted
      AND r.UsrSubmittedOn IS NOT NULL AND ISNULL(r.UsrIsArchived,0)=0
 );
SELECT @@ROWCOUNT")
                            .WithParameter("Request",requestId)
                            .WithParameter("Token",token)
                            .WithParameter("Submitted",Submitted).ExecuteScalar<int>(db);
                        if(accepted!=1)
                            throw new UnauthorizedAccessException("Approval dispatch claim was already accepted, expired, or the request is no longer eligible.");
                        db.CommitTransaction();
                    } catch {db.RollbackTransaction();throw;}
                }
            } catch(Exception ex) {
                Log.Error("Approval dispatch recovery rejected. Request="+requestId+" Process="+processId,ex);
                throw;
            }
        }

        // A claim transaction ends BEFORE ProcessExecutor starts the BPMN.
        // The lease permits retry after worker failure; existing process and
        // approval checks fence an ambiguous post-launch crash.
       internal static void Drain(UserConnection uc) {
    Log.Warn("MCIT-DIAG: Dispatcher entered. Build=ReconcileV4");

    DemandSystem(uc);

    var enabled = IsEnabled(uc);

    Log.Warn("MCIT-DIAG: Enabled=" + enabled +
        "; UserId=" + uc.CurrentUser.Id +
        "; ContactId=" + uc.CurrentUser.ContactId);

    if(!enabled) return;

    Log.Warn("MCIT-DIAG: Starting reconciliation.");
            // An approval process may wait for reviewers longer than its
            // five-minute claim lease. The process already crossed the
            // Accepted fence, so acknowledge a persisted, uniquely linked
            // approval rather than ever relaunching that claim.
            using(var reconciliationDb=uc.EnsureDBConnection()) {
                reconciliationDb.StartTransaction(IsolationLevel.Serializable);
                try {
                    var reconciled=new CustomQuery(uc,@"
;WITH candidate AS (
 SELECT TOP (1) o.Id,o.UsrRequestId
 FROM dbo.UsrMCITLifecycleApprovalOutbox o WITH(UPDLOCK,HOLDLOCK)
 WHERE (o.UsrState=N'Accepted' OR
       (o.UsrState=N'NeedsReview' AND
        o.UsrError=N'Approval entry was accepted; reconcile process and approval before retry'))
   AND o.UsrClaimToken IS NOT NULL AND o.UsrLeaseUntil IS NOT NULL
   AND (SELECT COUNT(DISTINCT p.Id)
        FROM dbo.SysProcessEntity link
        JOIN dbo.SysProcessLog p ON p.Id=link.SysProcessId
        JOIN dbo.SysSchema s ON s.Id=p.SysSchemaId
        WHERE link.EntityId=o.UsrRequestId AND s.UId=@ProcessSchema
          AND p.CreatedById=@SystemContact
          AND p.StartDate>=DATEADD(minute,-5,o.UsrLeaseUntil)
          AND p.StartDate<=o.UsrLeaseUntil
          AND EXISTS (SELECT 1 FROM dbo.UsrRequestApproval a
                      WHERE a.UsrRequestId=o.UsrRequestId
                        AND a.CreatedOn>=p.StartDate))=1
   AND o.UsrRequesterContactId=(SELECT r.UsrRequesterId FROM dbo.UsrVMRequest r
                                 WHERE r.Id=o.UsrRequestId)
 ORDER BY o.ModifiedOn,o.Id
)
UPDATE o SET UsrState=N'Dispatched',UsrDispatchedOn=SYSUTCDATETIME(),
 UsrLeaseUntil=NULL,UsrError=N'',ModifiedOn=SYSUTCDATETIME()
OUTPUT inserted.UsrRequestId
FROM dbo.UsrMCITLifecycleApprovalOutbox o JOIN candidate c ON c.Id=o.Id")
                        .WithParameter("ProcessSchema",new Guid("0c7a91f9-d1d8-4747-a7dc-a21dca6d5625"))
                        .WithParameter("SystemContact",uc.CurrentUser.ContactId)
                        .ExecuteScalar<Guid>(reconciliationDb);
                    reconciliationDb.CommitTransaction();

Log.Warn("MCIT-DIAG: Reconciliation result=" +
    reconciled.ToString());

if(reconciled!=Guid.Empty) {
                        Log.Info("Accepted approval dispatch reconciled without relaunch. Request="+reconciled);
                        return;
                    }
} catch(Exception ex) {
    reconciliationDb.RollbackTransaction();
    Log.Error("MCIT-DIAG: Reconciliation failed.", ex);
    throw;
}            }
            Guid outboxId=Guid.Empty,requestId=Guid.Empty,token=Guid.NewGuid();
            try {
                using(var db=uc.EnsureDBConnection()) {
                    db.StartTransaction(IsolationLevel.Serializable);
                    try {
                        using(var row=new CustomQuery(uc,@"
SELECT TOP (1) o.Id,o.UsrRequestId
FROM dbo.UsrMCITLifecycleApprovalOutbox o WITH(UPDLOCK,HOLDLOCK)
WHERE (o.UsrState=N'Pending' AND o.UsrNextAttempt<=SYSUTCDATETIME())
 OR (o.UsrState=N'Dispatching' AND o.UsrLeaseUntil<=SYSUTCDATETIME())
 OR (o.UsrState=N'Accepted' AND o.UsrLeaseUntil<=SYSUTCDATETIME())
ORDER BY o.UsrNextAttempt,o.Id").ExecuteReader(db)) {
                            if(!row.Read()) {db.CommitTransaction();return;}
                            outboxId=row.GetGuid(0);requestId=row.GetGuid(1);
                        }
                        // Accepted means the process passed its privileged entry
                        // fence. Never launch another process, even if its log/link
                        // was lost before the dispatcher acknowledged the start.
                        var acceptedClaim=new CustomQuery(uc,@"
UPDATE dbo.UsrMCITLifecycleApprovalOutbox
SET UsrState=N'NeedsReview',UsrError=N'Approval entry was accepted; reconcile process and approval before retry',
 ModifiedOn=SYSUTCDATETIME()
WHERE Id=@Id AND UsrState=N'Accepted';
SELECT @@ROWCOUNT")
                            .WithParameter("Id",outboxId).ExecuteScalar<int>(db);
                        if(acceptedClaim==1) {
                            db.CommitTransaction();
                            Log.Warn("Accepted approval dispatch requires reconciliation. Request="+requestId);
                            return;
                        }
                        var active=new CustomQuery(uc,@"
SELECT COUNT(*) FROM dbo.SysProcessEntity l
JOIN dbo.SysProcessLog p ON p.Id=l.SysProcessId
WHERE l.EntityId=@Request AND p.Id<>@Current
 AND p.CompleteDate IS NULL AND p.StatusId<>@Failed")
                            .WithParameter("Request",requestId)
                            .WithParameter("Current",Guid.Empty)
                            .WithParameter("Failed",FailedProcess).ExecuteScalar<int>(db);
                        var approval=new CustomQuery(uc,@"
SELECT COUNT(*) FROM dbo.UsrRequestApproval WHERE UsrRequestId=@Request")
                            .WithParameter("Request",requestId).ExecuteScalar<int>(db);
                        if(active!=0 || approval!=0) {
                            new CustomQuery(uc,@"
UPDATE dbo.UsrMCITLifecycleApprovalOutbox
SET UsrState=N'NeedsReview',UsrError=N'Existing execution or approval requires reconciliation',
 ModifiedOn=SYSUTCDATETIME() WHERE Id=@Id")
                                .WithParameter("Id",outboxId).Execute(db);
                            db.CommitTransaction();
                            Log.Warn("Duplicate approval dispatch prevented. Request="+requestId);
                            return;
                        }
                        var current=new CustomQuery(uc,@"
SELECT COUNT(*) FROM dbo.UsrVMRequest
WHERE Id=@Request AND UsrStatusId=@Submitted AND UsrSubmittedOn IS NOT NULL
AND ISNULL(UsrIsArchived,0)=0")
                            .WithParameter("Request",requestId)
                            .WithParameter("Submitted",Submitted).ExecuteScalar<int>(db);
                        if(current!=1) {
                            new CustomQuery(uc,@"
UPDATE dbo.UsrMCITLifecycleApprovalOutbox
SET UsrState=N'NeedsReview',UsrError=N'Request no longer Submitted or is archived',
 ModifiedOn=SYSUTCDATETIME() WHERE Id=@Id")
                                .WithParameter("Id",outboxId).Execute(db);
                            db.CommitTransaction();
                            Log.Warn("Approval dispatch rejected: request status changed or request is archived. Request="+requestId);
                            return;
                        }
                        new CustomQuery(uc,@"
UPDATE dbo.UsrMCITLifecycleApprovalOutbox
SET UsrState=N'Dispatching',UsrClaimToken=@Token,
 UsrLeaseUntil=DATEADD(minute,5,SYSUTCDATETIME()),
 UsrAttempts=ISNULL(UsrAttempts,0)+1,ModifiedOn=SYSUTCDATETIME()
WHERE Id=@Id")
                            .WithParameter("Id",outboxId).WithParameter("Token",token).Execute(db);
                        db.CommitTransaction();
                    } catch {db.RollbackTransaction();throw;}
                }
                uc.ProcessEngine.ProcessExecutor.Execute(ProcessName,
                    new Dictionary<string,string> {
                        {"DispatchRequestId",requestId.ToString("D")},
                        {"DispatchClaimToken",token.ToString("D")},
                        {"DispatchProof",ProtectLaunch(requestId,token)}
                    });
                using(var db=uc.EnsureDBConnection()) {
                    db.StartTransaction(IsolationLevel.Serializable);
                    try {
                        // A prior process link for this request is not enough.
                        // Acknowledge only this claim's process, or its review task.
                        var started=ReadPersistedExecutionCount(()=>new CustomQuery(uc,@"
SELECT COUNT(*) FROM dbo.SysProcessEntity link
JOIN dbo.SysProcessLog p ON p.Id=link.SysProcessId
JOIN dbo.UsrMCITLifecycleApprovalOutbox o ON o.Id=@Outbox
WHERE link.EntityId=@Request AND p.SysSchemaId=
 (SELECT TOP (1) Id FROM dbo.SysSchema WHERE UId=@ProcessSchema)
 AND p.CreatedById=(SELECT ContactId FROM dbo.SysAdminUnit
                    WHERE Id=@System AND Active=1 AND SysAdminUnitTypeValue=4)
 AND p.StatusId<>@Failed
 AND p.StartDate>=DATEADD(minute,-5,o.UsrLeaseUntil)")
                            .WithParameter("Request",requestId)
                            .WithParameter("Outbox",outboxId)
                            .WithParameter("ProcessSchema",new Guid("0c7a91f9-d1d8-4747-a7dc-a21dca6d5625"))
                            .WithParameter("System",SystemId(uc))
                            .WithParameter("Failed",FailedProcess).ExecuteScalar<int>(db));
                        if(started<1) {
                            // The process can fail before Link Submission to VM
                            // Request. Preserve its actual element exception in
                            // the outbox diagnostic instead of hiding it behind
                            // the expected absence of a process-to-record link.
                            var validationError=new CustomQuery(uc,@"
SELECT TOP (1) e.ErrorDescription
FROM dbo.SysProcessLog p
JOIN dbo.SysProcessElementLog e ON e.SysProcessId=p.Id
JOIN dbo.UsrMCITLifecycleApprovalOutbox o ON o.Id=@Outbox
WHERE p.SysSchemaId=(SELECT TOP (1) Id FROM dbo.SysSchema WHERE UId=@ProcessSchema)
 AND p.CreatedById=(SELECT ContactId FROM dbo.SysAdminUnit
                    WHERE Id=@System AND Active=1 AND SysAdminUnitTypeValue=4)
 AND p.StartDate>=DATEADD(minute,-5,o.UsrLeaseUntil)
 AND p.StartDate<=o.UsrLeaseUntil
 AND e.SchemaElementUId=@ValidationElement AND e.ErrorDescription IS NOT NULL
ORDER BY p.StartDate DESC")
                                .WithParameter("Outbox",outboxId)
                                .WithParameter("ProcessSchema",new Guid("0c7a91f9-d1d8-4747-a7dc-a21dca6d5625"))
                                .WithParameter("System",SystemId(uc))
                                .WithParameter("ValidationElement",new Guid("9c52d514-155d-45a7-8045-e3dc779816ae"))
                                .ExecuteScalar<string>(db);
                            if(!String.IsNullOrWhiteSpace(validationError))
                                throw new InvalidOperationException("Approval validation failed: "+validationError);
                            throw new InvalidOperationException("Approval process did not persist a request link; inspect the process log for this claim.");
                        }
                        var count=new CustomQuery(uc,@"
UPDATE dbo.UsrMCITLifecycleApprovalOutbox
SET UsrState=N'Dispatched',UsrDispatchedOn=SYSUTCDATETIME(),
 UsrLeaseUntil=NULL,UsrError=N'',ModifiedOn=SYSUTCDATETIME()
WHERE Id=@Id AND UsrClaimToken=@Token AND UsrState=N'Accepted';
SELECT @@ROWCOUNT")
                            .WithParameter("Id",outboxId).WithParameter("Token",token)
                            .ExecuteScalar<int>(db);
                        if(count!=1) throw new InvalidOperationException("Dispatch claim changed before acknowledgment.");
                        db.CommitTransaction();
                        Log.Info("Approval dispatch persisted. Request="+requestId);
                    } catch {db.RollbackTransaction();throw;}
                }
            } catch(Exception ex) {
                Log.Error("Approval dispatch failed. Request="+requestId+" Outbox="+outboxId,ex);
                if(outboxId==Guid.Empty) throw;
                try {
                    using(var db=uc.EnsureDBConnection()) {
                        db.StartTransaction(IsolationLevel.Serializable);
                        try {
                            var updated=new CustomQuery(uc,@"
UPDATE dbo.UsrMCITLifecycleApprovalOutbox
SET UsrState=CASE WHEN UsrAttempts>=12 THEN N'NeedsReview' ELSE N'Pending' END,
 UsrNextAttempt=DATEADD(minute,
  CASE WHEN UsrAttempts>=6 THEN 60 ELSE POWER(2,UsrAttempts) END,SYSUTCDATETIME()),
 UsrLeaseUntil=NULL,UsrError=@Error,ModifiedOn=SYSUTCDATETIME()
WHERE Id=@Id AND UsrClaimToken=@Token AND UsrState=N'Dispatching';
SELECT @@ROWCOUNT")
                                .WithParameter("Id",outboxId).WithParameter("Token",token)
                                .WithParameter("Error",ex.ToString().Substring(0,Math.Min(1900,ex.ToString().Length)))
                                .ExecuteScalar<int>(db);
                            db.CommitTransaction();
                            if(updated!=1) Log.Warn("Dispatch retry state was not updated. Request="+requestId);
                        } catch {db.RollbackTransaction();throw;}
                    }
                } catch(Exception retryError) {
                    Log.Error("Failed recording dispatch retry. Request="+requestId,retryError);
                }
                throw;
            }
        }
    }

    public sealed class UsrMCITLifecycleApprovalDispatchJob : IJobExecutor {
        public void Execute(UserConnection userConnection,IDictionary<string,object> parameters) {
            UsrMCITLifecycleApprovalDispatch.Drain(userConnection);
        }
    }

    public sealed class UsrMCITLifecycleApprovalDispatchRegistration : AppEventListenerBase {
        public override void OnAppStart(AppEventContext context) {
            base.OnAppStart(context);
            var log=global::Common.Logging.LogManager.GetLogger("MCITLifecycleApprovalDispatch");
            try {
                var app=context.Application["AppConnection"] as AppConnection;
                var uc=app==null?null:app.SystemUserConnection;
                bool enabled;
                if(uc==null || !Boolean.TryParse(Convert.ToString(Terrasoft.Core.Configuration.SysSettings.GetValue(
                    uc,"UsrMCITLifecycleApprovalDispatchEnabled")),out enabled) || !enabled)
                    return;
                var scheduler=new AppSchedulerWraper();
                scheduler.ScheduleMinutelyJob<UsrMCITLifecycleApprovalDispatchJob>(
                    "MCITLifecycleApprovalOutbox",uc.Workspace.Name,uc.CurrentUser.Name,1,null,true);
                log.Info("Lifecycle approval outbox scheduler registered.");
            } catch(Exception ex) {log.Error("Lifecycle approval scheduler registration failed.",ex);}
        }
    }
}
