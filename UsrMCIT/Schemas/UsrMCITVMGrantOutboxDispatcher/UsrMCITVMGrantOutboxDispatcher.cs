// SQL AFTER triggers on the originating tables insert queue rows in the SAME
// database transaction. The only privileged entry is a persisted scheduler job;
// no process or web service calls Drain.
namespace Terrasoft.Configuration
{
    using System;
    using System.Collections.Generic;
    using System.Data;
    using System.Linq;
    using Terrasoft.Core;
    using Terrasoft.Core.Configuration;
    using Terrasoft.Core.DB;
    using Terrasoft.Core.Entities;
    using Terrasoft.Core.Entities.Events;
    using Terrasoft.Core.Scheduler;
    using Terrasoft.Web.Common;

    internal static class UsrMCITVMGrantQueue
    {
        private const string Table = "UsrMCITVMGrantOutbox";
        internal static bool Enabled(UserConnection uc)
        {
            bool value;
            return bool.TryParse(Convert.ToString(Terrasoft.Core.Configuration.SysSettings.GetValue(uc,
                "UsrMCITVMGrantSyncEnabled")), out value) && value;
        }

        internal static void EnqueueBootstrap(UserConnection uc)
        {
            if (!Enabled(uc)) return;
            var eventId = Guid.NewGuid();
            new Insert(uc).Into(Table)
                .Set("Id", Column.Parameter(eventId))
                .Set("UsrEventKey", Column.Parameter(eventId.ToString("N")))
                .Set("UsrObjectName", Column.Parameter("UsrVirtualMachine"))
                .Set("UsrRecordId", Column.Parameter(Guid.Empty))
                .Set("UsrEventType", Column.Parameter("Bootstrap"))
                .Set("UsrState", Column.Parameter("Pending"))
                .Set("UsrAttempts", Column.Parameter(0))
                .Set("UsrNextAttempt", Column.Parameter(DateTime.UtcNow))
                .Set("CreatedOn", Column.Parameter(DateTime.UtcNow))
                .Set("ModifiedOn", Column.Parameter(DateTime.UtcNow))
                .Execute();
        }

        internal static void Drain(UserConnection uc)
        {
var log = global::Common.Logging.LogManager
    .GetLogger("MCITVMGrantDispatcher");

log.Info("MCIT dispatcher: Drain entered.");

if (!Enabled(uc))
{
    log.Warn("MCIT dispatcher: runtime setting disabled.");
    return;
}

log.Info("MCIT dispatcher: runtime setting enabled.");
			Guid systemId;
            if (!Guid.TryParse(Convert.ToString(Terrasoft.Core.Configuration.SysSettings.GetValue(uc,
                    "SystemUser")), out systemId) ||
                uc.CurrentUser == null || uc.CurrentUser.Id != systemId)
                throw new UnauthorizedAccessException("VM grant dispatcher requires SystemUser.");

            Guid[] attempted = new Guid[0];
            try
            {
                using (var db = uc.EnsureDBConnection())
                {
                    db.StartTransaction(IsolationLevel.Serializable);
                    try
                    {
                        var lockResult = new CustomQuery(uc, @"
DECLARE @result int;
EXEC @result = sys.sp_getapplock
 @Resource = N'UsrMCITRoleFormService.v1',
 @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 15000;
SELECT @result;").ExecuteScalar<int>(db);
                        if (lockResult < 0)
                            throw new InvalidOperationException("VM grant reconciliation is busy.");

                       var engine = new UsrMCITRoleFormEngine(uc);
var now = DateTime.UtcNow;

var ids = new List<Guid>();

using (var reader = new CustomQuery(uc, @"
    SELECT TOP (100) Id
    FROM dbo.UsrMCITVMGrantOutbox
    WHERE UsrState = N'Pending'
      AND UsrNextAttempt <= SYSUTCDATETIME()
    ORDER BY UsrNextAttempt, Id
").ExecuteReader(db))
{
    while (reader.Read())
        ids.Add(reader.GetGuid(0));
}

attempted = ids.ToArray();

log.Info("MCIT dispatcher: due events = " + ids.Count);

var due = new List<Entity>();

foreach (Guid id in ids)
{
    var row = engine.Read(Table, id);

    if (row == null)
        throw new InvalidOperationException(
            "Unable to read outbox event: " + id);

    due.Add(row);
}
                        if (due.Count != 0)
                        {
                            // All grants, managed markers and acknowledgments share
                            // this transaction. Any exception rolls them all back.
                            UsrMCITDataScopeRuntime.ReconcileAllVmUsers(uc);
                            foreach (var row in due)
                            {
                                engine.Set(row, "UsrState", "Done");
                                engine.Set(row, "UsrProcessedOn", now);
                                engine.Save(row);
                            }
                        }
                        db.CommitTransaction();
						log.Info("MCIT dispatcher: committed successfully.");
                    }
                    catch
                    {
                        db.RollbackTransaction();
                        throw;
                    }
                }
            }
            catch (Exception failure)
            {
				log.Error("MCIT dispatcher: reconciliation failed.", failure);
                // A fresh transaction records retry state AFTER the grants roll back.
                // If recording also fails, Pending remains eligible for the next run.
                try
                {
                    using (var db = uc.EnsureDBConnection())
                    {
                        db.StartTransaction(IsolationLevel.Serializable);
                        try
                        {
                            var engine = new UsrMCITRoleFormEngine(uc);
                            foreach (var id in attempted)
                            {
                                var row = engine.Read(Table, id);
                                if (row == null || engine.Text(row, "UsrState") != "Pending") continue;
                                int count = row.GetTypedColumnValue<int>("UsrAttempts") + 1;
                                engine.Set(row, "UsrAttempts", count);
                                engine.Set(row, "UsrState", count >= 12 ? "Failed" : "Pending");
                                engine.Set(row, "UsrNextAttempt", DateTime.UtcNow.AddMinutes(
                                    Math.Min(60, 1 << Math.Min(count, 6))));
                                engine.Set(row, "UsrError", failure.GetType().Name);
                                engine.Save(row);
                            }
                            db.CommitTransaction();
                        }
                        catch { db.RollbackTransaction(); throw; }
                    }
                }
                catch { /* Keep the original failure and its pending outbox rows. */ }
                throw;
            }
        }
    }

    // A persistent scheduler job. Register only after compilation and cutover,
    // with isSystemUser=true; no activation occurs from saving this source.
    public sealed class UsrMCITVMGrantDispatcherJob : IJobExecutor
    {
        public void Execute(UserConnection userConnection,
            IDictionary<string, object> parameters)
        {
            try { UsrMCITVMGrantQueue.Drain(userConnection); }
            catch (Exception ex)
            {
                // Do not acknowledge a failed event. Scheduler logs this exception;
                // the repeating job retries, and a crash also leaves it pending.
                throw new InvalidOperationException("VM grant dispatch failed.", ex);
            }
        }
    }

    // Registration is inactive while UsrMCITVMGrantSyncEnabled is false.
    // A controlled application restart AFTER the cutover flag is enabled
    // registers one persistent, idempotently keyed minutely scheduler job.
 public sealed class UsrMCITVMGrantDispatcherRegistration : AppEventListenerBase
{
    public override void OnAppStart(AppEventContext context)
    {
        base.OnAppStart(context);

        var log = global::Common.Logging.LogManager
            .GetLogger("MCITVMGrantDispatcher");

        log.Info("MCIT VM grant dispatcher startup entered.");

        try
        {
            var app = context.Application["AppConnection"] as AppConnection;

            if (app == null)
            {
                log.Error("MCIT dispatcher: AppConnection unavailable.");
                return;
            }

            var uc = app.SystemUserConnection;

            if (uc == null || uc.CurrentUser == null)
            {
                log.Error("MCIT dispatcher: SystemUser unavailable.");
                return;
            }

            if (!UsrMCITVMGrantQueue.Enabled(uc))
            {
                log.Info("MCIT dispatcher: synchronization disabled.");
                return;
            }

            IAppSchedulerWraper scheduler = new AppSchedulerWraper();

            scheduler.ScheduleMinutelyJob<UsrMCITVMGrantDispatcherJob>(
                "MCITVMGrantOutbox",
                uc.Workspace.Name,
                uc.CurrentUser.Name,
                1,
                null,
                true);

            log.Info("MCIT dispatcher: scheduler registered.");

            UsrMCITVMGrantQueue.EnqueueBootstrap(uc);

            log.Info("MCIT dispatcher: Bootstrap queued.");
        }
        catch (Exception ex)
        {
            log.Error("MCIT dispatcher: registration failed.", ex);
        }
    }
}}