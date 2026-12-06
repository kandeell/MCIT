 -- Install only at the controlled VM security cutover. Never execute during
-- source preparation. SQL AFTER triggers are part of the writer transaction:
-- a rollback rolls back the queued row, even if the writer is raw SQL.

-- Require explicit cutover authorization.
IF ISNULL(CONVERT(nvarchar(100),
    SESSION_CONTEXT(N'MCIT_VM_GRANT_TRIGGER_CUTOVER')),
    N'') <> N'Approved'
    RETURN;
IF OBJECT_ID(N'dbo.UsrMCITVMGrantOutbox', N'U') IS NULL
    THROW 51010, 'VM grant outbox object must be published first.', 1;

SET XACT_ABORT ON;
BEGIN TRANSACTION;
BEGIN TRY

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id =
    OBJECT_ID(N'dbo.UsrMCITVMGrantOutbox') AND name = N'IX_UsrMCITVMGrantOutbox_Due')
    CREATE INDEX IX_UsrMCITVMGrantOutbox_Due
      ON dbo.UsrMCITVMGrantOutbox(UsrState, UsrNextAttempt, Id);

DECLARE @table sysname, @trigger sysname, @ddl nvarchar(max), @vm bit;
DECLARE vm_events CURSOR LOCAL FAST_FORWARD FOR
    SELECT TableName, TriggerName, IsVm FROM (VALUES
      (N'UsrVirtualMachine', N'trg_UsrMCITVMGrant_VM', 1),
      (N'UsrProject', N'trg_UsrMCITVMGrant_Project', 0),
      (N'UsrMCITUserContractAccess', N'trg_UsrMCITVMGrant_ContractScope', 0),
      (N'UsrMCITUserAuthorityAccess', N'trg_UsrMCITVMGrant_AuthorityScope', 0),
      (N'UsrMCITRoleAssignment', N'trg_UsrMCITVMGrant_RoleScope', 0),
      (N'UsrMCITRole', N'trg_UsrMCITVMGrant_Role', 0),
      (N'UsrMCITRoleDataScopeRule', N'trg_UsrMCITVMGrant_RoleRule', 0),
      (N'UsrMCITRoleScreenPermission', N'trg_UsrMCITVMGrant_RoleScreen', 0),
      (N'UsrMCITPermissionScreen', N'trg_UsrMCITVMGrant_Screen', 0),
      (N'UsrAuthority', N'trg_UsrMCITVMGrant_Authority', 0),
      (N'SysUserInRole', N'trg_UsrMCITVMGrant_NativeRole', 0),
      (N'SysAdminUnit', N'trg_UsrMCITVMGrant_Unit', 0)
    ) items(TableName, TriggerName, IsVm);
OPEN vm_events;
FETCH NEXT FROM vm_events INTO @table, @trigger, @vm;
WHILE @@FETCH_STATUS = 0
BEGIN
    IF OBJECT_ID(N'dbo.' + @table, N'U') IS NULL
        THROW 51011, 'Required MCIT scope table is missing.', 1;

    SET @ddl = N'CREATE OR ALTER TRIGGER dbo.' + QUOTENAME(@trigger) + N'
ON dbo.' + QUOTENAME(@table) + N' AFTER INSERT, UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF NOT EXISTS (
      SELECT 1 FROM dbo.SysSettings s
      JOIN dbo.SysSettingsValue v ON v.SysSettingsId = s.Id
      WHERE s.Code = N''UsrMCITVMGrantSyncEnabled''
        AND v.BooleanValue = 1) RETURN;
    ' + CASE WHEN @vm = 1 THEN N'
    IF EXISTS (SELECT 1 FROM inserted) AND EXISTS (SELECT 1 FROM deleted)
       AND NOT (UPDATE(UsrContractId) OR UPDATE(UsrProjectId)) RETURN;
    ' ELSE N'' END + N'
    INSERT dbo.UsrMCITVMGrantOutbox
      (Id, CreatedOn, ModifiedOn, UsrEventKey, UsrObjectName,
       UsrRecordId, UsrEventType, UsrState, UsrAttempts, UsrNextAttempt)
    SELECT NEWID(), SYSUTCDATETIME(), SYSUTCDATETIME(),
           CONVERT(nvarchar(36), NEWID()), N''' + @table + N''',
           COALESCE(i.Id, d.Id),
           CASE WHEN i.Id IS NULL THEN N''Deleted''
                WHEN d.Id IS NULL THEN N''Added'' ELSE N''Modified'' END,
           N''Pending'', 0, SYSUTCDATETIME()
    FROM inserted i FULL OUTER JOIN deleted d ON i.Id = d.Id;
END';
    EXEC sys.sp_executesql @ddl;
    FETCH NEXT FROM vm_events INTO @table, @trigger, @vm;
END;
CLOSE vm_events;
DEALLOCATE vm_events;
COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF CURSOR_STATUS('local', 'vm_events') >= 0 CLOSE vm_events;
    IF CURSOR_STATUS('local', 'vm_events') > -3 DEALLOCATE vm_events;
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
