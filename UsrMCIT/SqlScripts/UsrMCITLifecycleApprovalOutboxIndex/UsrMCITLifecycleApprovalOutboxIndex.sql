 -- The lifecycle request can have only one durable approval dispatch instruction.
IF OBJECT_ID(N'dbo.UsrMCITLifecycleApprovalOutbox',N'U') IS NOT NULL
AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.UsrMCITLifecycleApprovalOutbox')
  AND name=N'UX_UsrMCITLifecycleApprovalOutbox_Request')
BEGIN
    IF EXISTS (SELECT UsrRequestId FROM dbo.UsrMCITLifecycleApprovalOutbox
        GROUP BY UsrRequestId HAVING COUNT(*)>1)
        THROW 51452,'Duplicate lifecycle approval dispatch instructions must be reconciled before package installation.',1;
    CREATE UNIQUE NONCLUSTERED INDEX UX_UsrMCITLifecycleApprovalOutbox_Request
      ON dbo.UsrMCITLifecycleApprovalOutbox(UsrRequestId);
END;
