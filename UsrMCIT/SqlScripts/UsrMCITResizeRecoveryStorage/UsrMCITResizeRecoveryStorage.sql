
/*
    MCIT Step 50 - Resize Recovery Storage
    Package: UsrMCIT
    Script: UsrMCITResizeRecoveryStorage
    UID: e938c4b6-fb07-4f1a-ba8d-be3a7baf4fe3
*/

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET ARITHABORT ON;
SET NUMERIC_ROUNDABORT OFF;

DECLARE @OwnTransaction bit = 0;

BEGIN TRY

    IF @@TRANCOUNT = 0
    BEGIN
        BEGIN TRANSACTION;
        SET @OwnTransaction = 1;
    END;

    -- Validate required parent tables.

    IF OBJECT_ID(N'dbo.UsrVMRequest', N'U') IS NULL
        THROW 51500, 'VM Request table missing.', 1;

    IF OBJECT_ID(N'dbo.UsrVirtualMachine', N'U') IS NULL
        THROW 51501, 'Virtual Machine table missing.', 1;

    IF OBJECT_ID(N'dbo.UsrMCITContract', N'U') IS NULL
        THROW 51502, 'Contract table missing.', 1;

    IF OBJECT_ID(N'dbo.Activity', N'U') IS NULL
        THROW 51503, 'Activity table missing.', 1;

    IF OBJECT_ID(N'dbo.Contact', N'U') IS NULL
        THROW 51504, 'Contact table missing.', 1;

    -- Prevent installation over an incomplete schema.

    IF (
        OBJECT_ID(N'dbo.UsrMCITResizeRecovery', N'U')
            IS NULL
        AND
        OBJECT_ID(N'dbo.UsrMCITResizeRecoveryEvidence', N'U')
            IS NOT NULL
    )
    OR (
        OBJECT_ID(N'dbo.UsrMCITResizeRecovery', N'U')
            IS NOT NULL
        AND
        OBJECT_ID(N'dbo.UsrMCITResizeRecoveryEvidence', N'U')
            IS NULL
    )
        THROW 51505, 'Incomplete recovery schema.', 1;

    /* =========================================
       TABLE 1: Resize recovery reservation
       ========================================= */

    IF OBJECT_ID(N'dbo.UsrMCITResizeRecovery', N'U')
        IS NULL
    BEGIN

        CREATE TABLE dbo.UsrMCITResizeRecovery
        (
            Id uniqueidentifier NOT NULL
                DEFAULT NEWID(),

            CreatedOn datetime2(7) NOT NULL
                DEFAULT SYSUTCDATETIME(),

            ModifiedOn datetime2(7) NOT NULL
                DEFAULT SYSUTCDATETIME(),

            UsrRequestId uniqueidentifier NOT NULL,

            UsrVirtualMachineId uniqueidentifier NOT NULL,

            UsrContractId uniqueidentifier NOT NULL,

            UsrOriginalActivityId uniqueidentifier NULL,

            UsrVerificationActivityId uniqueidentifier NULL,

            UsrInitiatorContactId uniqueidentifier NOT NULL,

            -- Mode:
            -- 1 = Normal execution
            -- 2 = Execution recovery

            UsrMode tinyint NOT NULL,

            -- Action:
            -- 1 = Upgrade
            -- 2 = Downgrade

            UsrAction tinyint NOT NULL,

            UsrPreviousCPU int NOT NULL,

            UsrPreviousRAMGB decimal(18,1) NOT NULL,

            UsrPreviousStorageGB decimal(18,1) NOT NULL,

            UsrApprovedCPU int NOT NULL,

            UsrApprovedRAMGB decimal(18,1) NOT NULL,

            UsrApprovedStorageGB decimal(18,1) NOT NULL,

            -- State:
            -- 0 = Reserved
            -- 1 = Awaiting verification
            -- 2 = Execution verified
            -- 3 = Posting
            -- 4 = Needs reconciliation
            -- 5 = Processed
            -- 6 = Failed
            -- 7 = Canceled

            UsrState tinyint NOT NULL DEFAULT 0,

            UsrIsOpen bit NOT NULL DEFAULT 1,

            UsrProcessInstanceId uniqueidentifier NULL,

            UsrProcessedOn datetime2(7) NULL,

            UsrLastError nvarchar(2000) NULL,

            UsrRowVersion rowversion NOT NULL,

            CONSTRAINT PK_McitResizeRecovery
                PRIMARY KEY (Id),

            CONSTRAINT FK_McitResizeRecovery_Request
                FOREIGN KEY (UsrRequestId)
                REFERENCES dbo.UsrVMRequest(Id),

            CONSTRAINT FK_McitResizeRecovery_VM
                FOREIGN KEY (UsrVirtualMachineId)
                REFERENCES dbo.UsrVirtualMachine(Id),

            CONSTRAINT FK_McitResizeRecovery_Contract
                FOREIGN KEY (UsrContractId)
                REFERENCES dbo.UsrMCITContract(Id),

            CONSTRAINT FK_McitResizeRecovery_OriginalActivity
                FOREIGN KEY (UsrOriginalActivityId)
                REFERENCES dbo.Activity(Id),

            CONSTRAINT FK_McitResizeRecovery_VerificationActivity
                FOREIGN KEY (UsrVerificationActivityId)
                REFERENCES dbo.Activity(Id),

            CONSTRAINT FK_McitResizeRecovery_Initiator
                FOREIGN KEY (UsrInitiatorContactId)
                REFERENCES dbo.Contact(Id),

            CONSTRAINT CK_McitResizeRecovery_Mode
                CHECK (UsrMode IN (1, 2)),

            CONSTRAINT CK_McitResizeRecovery_Action
                CHECK (UsrAction IN (1, 2)),

            CONSTRAINT CK_McitResizeRecovery_State
                CHECK (UsrState BETWEEN 0 AND 7),

            CONSTRAINT CK_McitResizeRecovery_OpenState
                CHECK
                (
                    (UsrIsOpen = 1
                        AND UsrState IN (0,1,2,3,4))
                    OR
                    (UsrIsOpen = 0
                        AND UsrState IN (5,6,7))
                ),

            CONSTRAINT CK_McitResizeRecovery_OriginalActivity
                CHECK
                (
                    UsrMode = 1
                    OR UsrOriginalActivityId IS NOT NULL
                ),

            CONSTRAINT CK_McitResizeRecovery_Resources
                CHECK
                (
                    UsrPreviousCPU > 0
                    AND UsrPreviousRAMGB > 0
                    AND UsrPreviousStorageGB > 0
                    AND UsrApprovedCPU > 0
                    AND UsrApprovedRAMGB > 0
                    AND UsrApprovedStorageGB > 0
                ),

            CONSTRAINT CK_McitResizeRecovery_Direction
                CHECK
                (
                    (
                        UsrAction = 1
                        AND UsrApprovedCPU >= UsrPreviousCPU
                        AND UsrApprovedRAMGB >= UsrPreviousRAMGB
                        AND UsrApprovedStorageGB >= UsrPreviousStorageGB
                        AND
                        (
                            UsrApprovedCPU > UsrPreviousCPU
                            OR UsrApprovedRAMGB > UsrPreviousRAMGB
                            OR UsrApprovedStorageGB > UsrPreviousStorageGB
                        )
                    )
                    OR
                    (
                        UsrAction = 2
                        AND UsrApprovedCPU <= UsrPreviousCPU
                        AND UsrApprovedRAMGB <= UsrPreviousRAMGB
                        AND UsrApprovedStorageGB <= UsrPreviousStorageGB
                        AND
                        (
                            UsrApprovedCPU < UsrPreviousCPU
                            OR UsrApprovedRAMGB < UsrPreviousRAMGB
                            OR UsrApprovedStorageGB < UsrPreviousStorageGB
                        )
                    )
                )
        );

        -- One open resize reservation per request.

        CREATE UNIQUE INDEX UX_McitResizeRecovery_OpenRequest
        ON dbo.UsrMCITResizeRecovery(UsrRequestId)
        WHERE UsrIsOpen = 1;

        -- One open resize reservation per VM.

        CREATE UNIQUE INDEX UX_McitResizeRecovery_OpenVM
        ON dbo.UsrMCITResizeRecovery(UsrVirtualMachineId)
        WHERE UsrIsOpen = 1;

        -- Prevent reuse of a verification Activity.

        CREATE UNIQUE INDEX UX_McitResizeRecovery_Activity
        ON dbo.UsrMCITResizeRecovery(UsrVerificationActivityId)
        WHERE UsrVerificationActivityId IS NOT NULL;

        CREATE INDEX IX_McitResizeRecovery_RequestHistory
        ON dbo.UsrMCITResizeRecovery
        (
            UsrRequestId,
            CreatedOn
        );

        CREATE INDEX IX_McitResizeRecovery_VMHistory
        ON dbo.UsrMCITResizeRecovery
        (
            UsrVirtualMachineId,
            CreatedOn
        );

    END;

    /* =========================================
       TABLE 2: Resize execution evidence
       ========================================= */

    IF OBJECT_ID(N'dbo.UsrMCITResizeRecoveryEvidence', N'U')
        IS NULL
    BEGIN

        CREATE TABLE dbo.UsrMCITResizeRecoveryEvidence
        (
            Id uniqueidentifier NOT NULL
                DEFAULT NEWID(),

            CreatedOn datetime2(7) NOT NULL
                DEFAULT SYSUTCDATETIME(),

            UsrRecoveryId uniqueidentifier NOT NULL,

            UsrActivityId uniqueidentifier NOT NULL,

            UsrConfirmedById uniqueidentifier NOT NULL,

            UsrConfirmedOn datetime2(7) NOT NULL
                DEFAULT SYSUTCDATETIME(),

            UsrObservedCPU int NULL,

            UsrObservedRAMGB decimal(18,1) NULL,

            UsrObservedStorageGB decimal(18,1) NULL,

            -- Outcome:
            -- 1 = Already applied and verified
            -- 2 = Applied and verified
            -- 3 = Unexpected or partial state
            -- 4 = Infrastructure unverifiable
            -- 5 = Execution failed

            UsrOutcome tinyint NOT NULL,

            UsrInfrastructureReference nvarchar(500) NULL,

            UsrVerificationNotes nvarchar(2000) NOT NULL,

            CONSTRAINT PK_McitResizeRecoveryEvidence
                PRIMARY KEY (Id),

            CONSTRAINT FK_McitResizeEvidence_Recovery
                FOREIGN KEY (UsrRecoveryId)
                REFERENCES dbo.UsrMCITResizeRecovery(Id),

            CONSTRAINT FK_McitResizeEvidence_Activity
                FOREIGN KEY (UsrActivityId)
                REFERENCES dbo.Activity(Id),

            CONSTRAINT FK_McitResizeEvidence_Operator
                FOREIGN KEY (UsrConfirmedById)
                REFERENCES dbo.Contact(Id),

            CONSTRAINT UQ_McitResizeEvidence_Recovery
                UNIQUE (UsrRecoveryId),

            CONSTRAINT UQ_McitResizeEvidence_Activity
                UNIQUE (UsrActivityId),

            CONSTRAINT CK_McitResizeEvidence_Outcome
                CHECK (UsrOutcome BETWEEN 1 AND 5),

            CONSTRAINT CK_McitResizeEvidence_Notes
                CHECK
                (
                    LEN(LTRIM(RTRIM(UsrVerificationNotes))) > 0
                ),

            CONSTRAINT CK_McitResizeEvidence_ObservedResources
                CHECK
                (
                    (
                        UsrOutcome IN (1,2)
                        AND UsrObservedCPU IS NOT NULL
                        AND UsrObservedRAMGB IS NOT NULL
                        AND UsrObservedStorageGB IS NOT NULL
                        AND UsrObservedCPU > 0
                        AND UsrObservedRAMGB > 0
                        AND UsrObservedStorageGB > 0
                    )
                    OR UsrOutcome IN (3,4,5)
                )
        );

    END;

    /* =========================================
       Installation verification
       ========================================= */

    IF COL_LENGTH(
        'dbo.UsrMCITResizeRecovery',
        'UsrRowVersion') IS NULL
        THROW 51506, 'Recovery row version missing.', 1;

    IF COL_LENGTH(
        'dbo.UsrMCITResizeRecoveryEvidence',
        'UsrConfirmedById') IS NULL
        THROW 51507, 'Authenticated evidence column missing.', 1;

    IF NOT EXISTS
    (
        SELECT 1
        FROM sys.indexes
        WHERE object_id =
            OBJECT_ID(N'dbo.UsrMCITResizeRecovery')
          AND name =
            N'UX_McitResizeRecovery_OpenRequest'
          AND is_unique = 1
          AND has_filter = 1
          AND is_disabled = 0
    )
        THROW 51508, 'Request concurrency index missing.', 1;

    IF NOT EXISTS
    (
        SELECT 1
        FROM sys.indexes
        WHERE object_id =
            OBJECT_ID(N'dbo.UsrMCITResizeRecovery')
          AND name =
            N'UX_McitResizeRecovery_OpenVM'
          AND is_unique = 1
          AND has_filter = 1
          AND is_disabled = 0
    )
        THROW 51509, 'VM concurrency index missing.', 1;

    IF @OwnTransaction = 1
        COMMIT TRANSACTION;

END TRY
BEGIN CATCH

    IF @OwnTransaction = 1
       AND XACT_STATE() <> 0
        ROLLBACK TRANSACTION;

    THROW;

END CATCH;
